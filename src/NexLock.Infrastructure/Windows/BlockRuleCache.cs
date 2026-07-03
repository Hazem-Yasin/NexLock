using System.Collections.Immutable;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Windows;

/// <summary>
/// Lock-free, thread-safe block rule cache using a volatile reference swap.
///
/// Thread safety model:
/// - _snapshot holds a reference to a RuleSnapshot class (a boxed immutable array).
/// - volatile on a reference type is valid and ensures cross-thread visibility.
/// - Refresh() constructs a new RuleSnapshot and does a volatile write.
///   In-flight Evaluate() calls hold the old reference until they complete — always consistent.
///
/// Performance:
/// - Evaluate() is O(n) where n = active block rules (typically < 500).
/// - Allow rules are sorted first by Refresh() — whitelist short-circuits early.
/// - String comparisons are ordinal (fast).
/// </summary>
public sealed class BlockRuleCache : IBlockRuleCache
{
    // Boxed immutable array so volatile is valid on a reference type
    private sealed class RuleSnapshot(ImmutableArray<CachedBlockRule> rules)
    {
        public ImmutableArray<CachedBlockRule> Rules { get; } = rules;
    }

    private volatile RuleSnapshot _snapshot = new(ImmutableArray<CachedBlockRule>.Empty);

    public int Count => _snapshot.Rules.Length;

    public void Refresh(IReadOnlyList<CachedBlockRule> rules)
    {
        var sorted = rules
            .OrderByDescending(r => r.IsAllow ? 1 : 0)
            .ThenByDescending(r => r.Priority)
            .ToImmutableArray();

        // Volatile write — any subsequent read on any thread sees this snapshot
        _snapshot = new RuleSnapshot(sorted);
    }

    public BlockDecision Evaluate(string processName, string? executablePath)
    {
        // Volatile read — capture a local reference; consistent for the life of this call
        var snapshot = _snapshot.Rules;

        var lowerName = processName.ToLowerInvariant();
        var lowerPath = executablePath?.ToLowerInvariant();

        // Pass 1: allow rules (whitelist) — sorted first by Refresh(), fast exit
        foreach (var rule in snapshot)
        {
            if (!rule.IsAllow) continue;
            if (Matches(rule, lowerName, lowerPath))
                return new BlockDecision(ShouldBlock: false);
        }

        // Pass 2: block rules
        foreach (var rule in snapshot)
        {
            if (rule.IsAllow) continue;
            if (Matches(rule, lowerName, lowerPath))
                return new BlockDecision(
                    ShouldBlock: true,
                    MatchedRuleId: rule.Id,
                    MatchedRuleName: rule.Name);
        }

        return new BlockDecision(ShouldBlock: false);
    }

    private static bool Matches(CachedBlockRule rule, string lowerProcessName, string? lowerPath)
    {
        // Path rule: exact full-path match takes priority over name-only match
        if (rule.ExecutablePath != null)
        {
            return lowerPath != null &&
                   lowerPath.Equals(rule.ExecutablePath.ToLowerInvariant(),
                       StringComparison.OrdinalIgnoreCase);
        }

        // Name rule
        if (rule.ProcessName != null)
        {
            return lowerProcessName.Equals(rule.ProcessName, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
