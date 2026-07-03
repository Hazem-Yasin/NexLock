using MessagePack;

namespace NexLock.Shared.IPC;

/// <summary>
/// IPC request/response DTOs — shared between Service and UI.
/// All types must be annotated with [MessagePackObject] for serialisation.
/// </summary>

[MessagePackObject]
public sealed class AddAppBlockRuleIpcRequest
{
    [Key(0)] public string Name { get; set; } = string.Empty;
    [Key(1)] public string ProcessName { get; set; } = string.Empty;
    [Key(2)] public string? ExecutablePath { get; set; }
    [Key(3)] public string? PackageFamilyName { get; set; }
    [Key(4)] public string? Description { get; set; }
    [Key(5)] public int Priority { get; set; }
}

[MessagePackObject]
public sealed class ToggleRuleIpcRequest
{
    [Key(0)] public Guid RuleId { get; set; }
    [Key(1)] public bool Enable { get; set; }
}

[MessagePackObject]
public sealed class BlockRuleIpcDto
{
    [Key(0)]  public Guid Id { get; set; }
    [Key(1)]  public string Name { get; set; } = string.Empty;
    [Key(2)]  public string Description { get; set; } = string.Empty;
    [Key(3)]  public int Type { get; set; }     // maps to BlockRuleType enum
    [Key(4)]  public int Status { get; set; }   // maps to RuleStatus enum
    [Key(5)]  public string? ProcessName { get; set; }
    [Key(6)]  public string? ExecutablePath { get; set; }
    [Key(7)]  public string? Pattern { get; set; }
    [Key(8)]  public bool IsAllowRule { get; set; }
    [Key(9)]  public int Priority { get; set; }
    [Key(10)] public bool IsTemporary { get; set; }
    [Key(11)] public DateTime? ExpiresAt { get; set; }
    [Key(12)] public DateTime CreatedAt { get; set; }
    [Key(13)] public DateTime UpdatedAt { get; set; }
}

[MessagePackObject]
public sealed class AddWebsiteRuleIpcRequest
{
    [Key(0)] public string Name { get; set; } = string.Empty;
    [Key(1)] public int RuleType { get; set; }  // maps to BlockRuleType
    [Key(2)] public string Pattern { get; set; } = string.Empty;
    [Key(3)] public bool IsCaseSensitive { get; set; }
    [Key(4)] public Guid? CategoryId { get; set; }
    [Key(5)] public string? Description { get; set; }
    [Key(6)] public int Priority { get; set; }
    [Key(7)] public bool IsAllowRule { get; set; }
}

[MessagePackObject]
public sealed class WebsiteRuleIpcDto
{
    [Key(0)] public Guid Id { get; set; }
    [Key(1)] public string Name { get; set; } = string.Empty;
    [Key(2)] public string Description { get; set; } = string.Empty;
    [Key(3)] public int Type { get; set; }      // maps to BlockRuleType
    [Key(4)] public int Status { get; set; }    // maps to RuleStatus
    [Key(5)] public string Pattern { get; set; } = string.Empty;
    [Key(6)] public bool IsAllowRule { get; set; }
    [Key(7)] public int Priority { get; set; }
    [Key(8)] public DateTime CreatedAt { get; set; }
}

// ── Schedule DTOs ─────────────────────────────────────────────────────────────

[MessagePackObject]
public sealed class AddDailyScheduleIpcRequest
{
    [Key(0)] public string Name { get; set; } = string.Empty;
    [Key(1)] public TimeOnly StartTime { get; set; }
    [Key(2)] public TimeOnly EndTime { get; set; }
    [Key(3)] public int ActiveDays { get; set; }    // maps to DayOfWeekFlags bitmask
    [Key(4)] public string Description { get; set; } = string.Empty;
}

[MessagePackObject]
public sealed class AddWeeklyScheduleIpcRequest
{
    [Key(0)] public string Name { get; set; } = string.Empty;
    [Key(1)] public TimeOnly StartTime { get; set; }
    [Key(2)] public TimeOnly EndTime { get; set; }
    [Key(3)] public int ActiveDays { get; set; }    // maps to DayOfWeekFlags bitmask
    [Key(4)] public string Description { get; set; } = string.Empty;
}

[MessagePackObject]
public sealed class AddSpecificDateScheduleIpcRequest
{
    [Key(0)] public string Name { get; set; } = string.Empty;
    [Key(1)] public DateOnly Date { get; set; }
    [Key(2)] public TimeOnly StartTime { get; set; }
    [Key(3)] public TimeOnly EndTime { get; set; }
    [Key(4)] public string Description { get; set; } = string.Empty;
}

[MessagePackObject]
public sealed class ScheduleIpcDto
{
    [Key(0)]  public Guid Id { get; set; }
    [Key(1)]  public string Name { get; set; } = string.Empty;
    [Key(2)]  public string Description { get; set; } = string.Empty;
    [Key(3)]  public int Type { get; set; }         // maps to ScheduleType
    [Key(4)]  public bool IsEnabled { get; set; }
    [Key(5)]  public TimeOnly? StartTime { get; set; }
    [Key(6)]  public TimeOnly? EndTime { get; set; }
    [Key(7)]  public int ActiveDays { get; set; }   // maps to DayOfWeekFlags bitmask
    [Key(8)]  public DateOnly? SpecificDate { get; set; }
    [Key(9)]  public DateTime? AbsoluteStart { get; set; }
    [Key(10)] public DateTime? AbsoluteEnd { get; set; }
    [Key(11)] public int? DurationMinutes { get; set; }
    [Key(12)] public bool IsCurrentlyActive { get; set; }
    [Key(13)] public DateTime CreatedAt { get; set; }
    [Key(14)] public DateTime UpdatedAt { get; set; }
}

// ── Focus Session DTOs ────────────────────────────────────────────────────────

[MessagePackObject]
public sealed class StartFocusSessionIpcRequest
{
    [Key(0)] public string Name { get; set; } = string.Empty;
    [Key(1)] public int DurationMinutes { get; set; }
}

[MessagePackObject]
public sealed class FocusSessionIpcDto
{
    [Key(0)] public Guid Id { get; set; }
    [Key(1)] public string Name { get; set; } = string.Empty;
    [Key(2)] public int State { get; set; }             // maps to FocusModeState
    [Key(3)] public DateTime PlannedStartTime { get; set; }
    [Key(4)] public DateTime PlannedEndTime { get; set; }
    [Key(5)] public int PlannedDurationMinutes { get; set; }
    [Key(6)] public long RemainingSeconds { get; set; } // TimeSpan serialised as seconds
    [Key(7)] public bool IsExpired { get; set; }
    [Key(8)] public DateTime? ActualEndTime { get; set; }
    [Key(9)] public bool OverrideUsed { get; set; }
    [Key(10)] public DateTime CreatedAt { get; set; }
}

[MessagePackObject]
public sealed class StopFocusSessionIpcRequest
{
    [Key(0)] public bool OverrideUsed { get; set; }
}

// ── Dashboard / Event Log DTOs ────────────────────────────────────────────────

[MessagePackObject]
public sealed class DashboardStatsIpcDto
{
    [Key(0)]  public int BlockedAppsToday { get; set; }
    [Key(1)]  public int BlockedWebsitesToday { get; set; }
    [Key(2)]  public int BlockedAppsThisWeek { get; set; }
    [Key(3)]  public int BlockedWebsitesThisWeek { get; set; }
    [Key(4)]  public int BlockedAppsThisMonth { get; set; }
    [Key(5)]  public int BlockedWebsitesThisMonth { get; set; }
    [Key(6)]  public int FocusSessionsToday { get; set; }
    [Key(7)]  public int TotalFocusMinutesToday { get; set; }
    [Key(8)]  public int TotalFocusMinutesThisWeek { get; set; }
    [Key(9)]  public bool IsFocusModeActive { get; set; }
    [Key(10)] public bool IsAnyScheduleActive { get; set; }
    [Key(11)] public DateTime GeneratedAt { get; set; }
}

[MessagePackObject]
public sealed class RecentEventIpcDto
{
    [Key(0)] public Guid Id { get; set; }
    [Key(1)] public int EventType { get; set; }     // maps to BlockEventType
    [Key(2)] public DateTime OccurredAt { get; set; }
    [Key(3)] public string? ProcessName { get; set; }
    [Key(4)] public string? ExecutablePath { get; set; }
    [Key(5)] public string? Url { get; set; }
    [Key(6)] public string? MatchedPattern { get; set; }
    [Key(7)] public Guid? TriggeringRuleId { get; set; }
}

[MessagePackObject]
public sealed class GetFilteredEventsIpcRequest
{
    [Key(0)] public DateTime? From { get; set; }
    [Key(1)] public DateTime? To { get; set; }
    [Key(2)] public int? EventType { get; set; }    // null = all types
    [Key(3)] public int MaxResults { get; set; } = 200;
}
