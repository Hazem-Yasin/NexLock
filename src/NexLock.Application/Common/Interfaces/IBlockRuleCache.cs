namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// The in-memory block rule cache used by the enforcement engine.
///
/// Design:
/// - Loaded from DB on service start and refreshed when rules change via IPC.
/// - Read path is lock-free (immutable snapshot + Interlocked.Exchange on update).
/// - The enforcement engine calls IsBlocked() on every process creation event.
/// </summary>
public interface IBlockRuleCache
{
    /// <summary>
    /// Checks if a process should be blocked.
    /// Returns the matching rule ID if blocked, null if allowed.
    /// </summary>
    BlockDecision Evaluate(string processName, string? executablePath);

    /// <summary>
    /// Replaces the entire rule cache with a fresh snapshot from the DB.
    /// Called on startup and when rules are modified via IPC.
    /// </summary>
    void Refresh(IReadOnlyList<CachedBlockRule> rules);

    /// <summary>
    /// Returns the count of active rules in the cache.
    /// </summary>
    int Count { get; }
}

/// <summary>
/// A lightweight rule record held in memory.
/// No EF Core tracked entities here — pure data.
/// </summary>
public sealed record CachedBlockRule(
    Guid Id,
    string Name,
    string? ProcessName,        // lowercase — compared case-insensitively
    string? ExecutablePath,     // if set, must match full path
    string? PackageFamilyName,
    bool IsAllow,               // true = whitelist rule (higher priority)
    int Priority);

/// <summary>
/// Result of a block evaluation.
/// </summary>
public sealed record BlockDecision(
    bool ShouldBlock,
    Guid? MatchedRuleId = null,
    string? MatchedRuleName = null);
