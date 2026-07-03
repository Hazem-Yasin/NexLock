using NexLock.Domain.Common;
using NexLock.Domain.Enums;

namespace NexLock.Domain.Entities;

/// <summary>
/// An immutable audit log entry for a blocking event.
///
/// Design decisions:
/// - Once created, a log entry is never modified (append-only).
/// - ProcessName and Url are nullable depending on event type.
/// - Storing metadata as JSON string avoids schema changes as event types evolve.
/// </summary>
public sealed class BlockEvent : BaseEntity
{
    public BlockEventType EventType { get; private set; }
    public DateTime OccurredAt { get; private set; }

    // Application blocking fields
    public string? ProcessName { get; private set; }
    public string? ExecutablePath { get; private set; }

    // Website blocking fields
    public string? Url { get; private set; }
    public string? MatchedPattern { get; private set; }

    // The rule that triggered this event (null for system events)
    public Guid? TriggeringRuleId { get; private set; }

    // Optional structured metadata (JSON)
    public string? Metadata { get; private set; }

    private BlockEvent() { }

    public static BlockEvent ForApplicationBlock(
        string processName,
        string? executablePath,
        Guid? ruleId)
    {
        return new BlockEvent
        {
            EventType = BlockEventType.ApplicationBlocked,
            OccurredAt = DateTime.UtcNow,
            ProcessName = processName,
            ExecutablePath = executablePath,
            TriggeringRuleId = ruleId
        };
    }

    public static BlockEvent ForWebsiteBlock(
        string url,
        string matchedPattern,
        Guid? ruleId)
    {
        return new BlockEvent
        {
            EventType = BlockEventType.WebsiteBlocked,
            OccurredAt = DateTime.UtcNow,
            Url = url,
            MatchedPattern = matchedPattern,
            TriggeringRuleId = ruleId
        };
    }

    public static BlockEvent ForSystemEvent(
        BlockEventType eventType,
        string? metadata = null)
    {
        return new BlockEvent
        {
            EventType = eventType,
            OccurredAt = DateTime.UtcNow,
            Metadata = metadata
        };
    }
}
