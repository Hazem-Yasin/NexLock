namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// Abstraction for writing enforcement audit events.
/// Implemented by Infrastructure; called by enforcement workers and monitors.
///
/// Design: fire-and-forget async writes — enforcement never waits for DB I/O.
/// </summary>
public interface IBlockEventWriter
{
    Task WriteApplicationBlockedAsync(
        string processName,
        string executablePath,
        Guid? ruleId,
        int pid,
        CancellationToken ct = default);

    Task WriteWebsiteBlockedAsync(
        string url,
        string matchedPattern,
        Guid? ruleId,
        CancellationToken ct = default);
}
