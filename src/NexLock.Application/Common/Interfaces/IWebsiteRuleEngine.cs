namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// Evaluates a URL or domain against the active website block rules.
///
/// Design:
/// - Single method hot path — called on every DNS query and HTTP request.
/// - The implementation holds an in-memory cache refreshed from DB on rule changes.
/// - Evaluation is O(n) over active rules, ordered by priority (allow-wins).
///
/// Separate from IBlockRuleCache (which handles application rules) to keep
/// each evaluator's logic focused and independently testable.
/// </summary>
public interface IWebsiteRuleEngine
{
    /// <summary>
    /// Evaluates a full URL (e.g. "https://www.facebook.com/feed") against all active rules.
    /// Also accepts bare hostnames ("www.facebook.com") for DNS-level evaluation.
    /// </summary>
    WebsiteBlockDecision Evaluate(string urlOrHost);

    /// <summary>
    /// Replaces the active rule set with a fresh snapshot.
    /// Called after any rule modification via IPC.
    /// </summary>
    void Refresh(IReadOnlyList<CachedWebsiteRule> rules);

    int Count { get; }
}

/// <summary>
/// A lightweight, evaluated rule record held in memory.
/// Derived from BlockRule domain entities by the WebsiteBlockingService.
/// </summary>
public sealed record CachedWebsiteRule(
    Guid Id,
    string Name,
    NexLock.Domain.Enums.BlockRuleType RuleType,
    string Pattern,             // The raw pattern (domain, keyword, wildcard, regex)
    bool IsCaseSensitive,
    bool IsAllow,               // true = whitelist (takes precedence)
    int Priority,
    Guid? CategoryId);

/// <summary>
/// Result of a website block evaluation.
/// </summary>
public sealed record WebsiteBlockDecision(
    bool ShouldBlock,
    Guid? MatchedRuleId = null,
    string? MatchedRuleName = null,
    string? MatchedPattern = null);
