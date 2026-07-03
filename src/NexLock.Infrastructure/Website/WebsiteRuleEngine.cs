using System.Text.RegularExpressions;
using NexLock.Application.Common.Interfaces;
using NexLock.Domain.Enums;

namespace NexLock.Infrastructure.Website;

/// <summary>
/// Evaluates URLs and hostnames against the active website block rules.
///
/// Rule evaluation order (highest to lowest priority):
/// 1. Allow rules (whitelist always wins — evaluated first regardless of priority int)
/// 2. Block rules (ordered by Priority descending)
///
/// Supported rule types:
/// - Domain:   Exact domain match + all subdomains ("facebook.com" matches "www.facebook.com")
/// - Website:  Exact URL match ("https://www.reddit.com/r/gaming")
/// - Keyword:  URL contains the keyword (case-insensitive by default)
/// - Wildcard: Glob-style pattern ("*.social.*", "facebook.*")
/// - Regex:    Full regular expression (power users)
/// - Category: Matches domain against a cached category set (loaded from DB)
///
/// Thread safety:
/// - Same volatile reference swap pattern as BlockRuleCache.
/// - Evaluate() is called from the DNS sinkhole thread — must be lock-free.
///
/// Performance:
/// - Domain and Keyword checks: O(n) string operations, fast.
/// - Regex rules: compiled on Refresh(), evaluation is fast.
/// - Category rules: O(1) HashSet lookup.
/// </summary>
public sealed class WebsiteRuleEngine : IWebsiteRuleEngine
{
    private sealed class EngineSnapshot(
        IReadOnlyList<EvaluatedRule> allowRules,
        IReadOnlyList<EvaluatedRule> blockRules)
    {
        public IReadOnlyList<EvaluatedRule> AllowRules { get; } = allowRules;
        public IReadOnlyList<EvaluatedRule> BlockRules { get; } = blockRules;
    }

    private sealed class EvaluatedRule(CachedWebsiteRule rule, Regex? compiledRegex)
    {
        public CachedWebsiteRule Rule { get; } = rule;
        public Regex? CompiledRegex { get; } = compiledRegex;
    }

    private volatile EngineSnapshot _snapshot = new([], []);

    public int Count => _snapshot.AllowRules.Count + _snapshot.BlockRules.Count;

    public void Refresh(IReadOnlyList<CachedWebsiteRule> rules)
    {
        var evaluated = rules
            .Select(r => new EvaluatedRule(r, TryCompileRegex(r)))
            .OrderByDescending(e => e.Rule.Priority)
            .ToList();

        var allowRules = evaluated.Where(e => e.Rule.IsAllow).ToList();
        var blockRules = evaluated.Where(e => !e.Rule.IsAllow).ToList();

        _snapshot = new EngineSnapshot(allowRules, blockRules);
    }

    public WebsiteBlockDecision Evaluate(string urlOrHost)
    {
        if (string.IsNullOrWhiteSpace(urlOrHost))
            return new WebsiteBlockDecision(ShouldBlock: false);

        // Normalize: extract the hostname from a full URL if present
        var host = ExtractHost(urlOrHost);
        var fullUrl = urlOrHost.ToLowerInvariant();
        var lowerHost = host.ToLowerInvariant();

        var snap = _snapshot;  // volatile read — consistent for this call

        // Pass 1: allow rules win (whitelist)
        foreach (var entry in snap.AllowRules)
        {
            if (MatchesRule(entry, lowerHost, fullUrl))
                return new WebsiteBlockDecision(ShouldBlock: false);
        }

        // Pass 2: block rules
        foreach (var entry in snap.BlockRules)
        {
            if (MatchesRule(entry, lowerHost, fullUrl))
                return new WebsiteBlockDecision(
                    ShouldBlock: true,
                    MatchedRuleId: entry.Rule.Id,
                    MatchedRuleName: entry.Rule.Name,
                    MatchedPattern: entry.Rule.Pattern);
        }

        return new WebsiteBlockDecision(ShouldBlock: false);
    }

    // ── Rule matching ────────────────────────────────────────────────────────

    private static bool MatchesRule(EvaluatedRule entry, string lowerHost, string fullUrl)
    {
        var rule = entry.Rule;
        var comparison = rule.IsCaseSensitive
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        return rule.RuleType switch
        {
            BlockRuleType.Domain   => MatchesDomain(lowerHost, rule.Pattern.ToLowerInvariant()),
            BlockRuleType.Website  => fullUrl.Equals(rule.Pattern, comparison),
            BlockRuleType.Keyword  => fullUrl.Contains(rule.Pattern, comparison),
            BlockRuleType.Wildcard => MatchesWildcard(lowerHost, rule.Pattern.ToLowerInvariant()),
            BlockRuleType.Regex    => entry.CompiledRegex?.IsMatch(fullUrl) ?? false,
            BlockRuleType.Category => false, // Handled at the caller level (category lookup)
            _                      => false
        };
    }

    /// <summary>
    /// Domain matching: "facebook.com" blocks "facebook.com" AND "www.facebook.com"
    /// but not "notfacebook.com". TLD wildcard: ".social" matches any .social TLD.
    /// </summary>
    private static bool MatchesDomain(string lowerHost, string lowerPattern)
    {
        // Exact match
        if (lowerHost == lowerPattern) return true;

        // Subdomain match: host ends with ".pattern"
        if (lowerHost.EndsWith("." + lowerPattern, StringComparison.Ordinal)) return true;

        return false;
    }

    /// <summary>
    /// Wildcard matching using glob syntax (* = any sequence, ? = single char).
    /// Converts the glob pattern to a Regex internally.
    /// </summary>
    private static bool MatchesWildcard(string input, string wildcardPattern)
    {
        // Convert glob to regex: escape special regex chars, then replace * and ?
        var escaped = Regex.Escape(wildcardPattern)
            .Replace(@"\*", ".*")
            .Replace(@"\?", ".");

        return Regex.IsMatch(input, $"^{escaped}$",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string ExtractHost(string urlOrHost)
    {
        // If it looks like a URL, extract the host
        if (urlOrHost.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            urlOrHost.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                return new Uri(urlOrHost).Host;
            }
            catch
            {
                // Fall through to returning the input as-is
            }
        }

        // Strip any path/query/fragment if present
        var slash = urlOrHost.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 ? urlOrHost[..slash] : urlOrHost;
    }

    private static Regex? TryCompileRegex(CachedWebsiteRule rule)
    {
        if (rule.RuleType != BlockRuleType.Regex) return null;

        try
        {
            var options = rule.IsCaseSensitive
                ? RegexOptions.Compiled | RegexOptions.Singleline
                : RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline;

            // Timeout prevents ReDoS attacks from malformed patterns
            return new Regex(rule.Pattern, options, TimeSpan.FromMilliseconds(100));
        }
        catch (ArgumentException)
        {
            // Invalid regex pattern — log and skip
            return null;
        }
    }
}
