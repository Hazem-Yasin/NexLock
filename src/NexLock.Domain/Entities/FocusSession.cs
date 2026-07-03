using NexLock.Domain.Common;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;

namespace NexLock.Domain.Entities;

/// <summary>
/// Tracks an active or completed focus session.
///
/// Design decisions:
/// - FocusSession is a lifecycle entity (Idle → Active → Paused → Completed/Cancelled).
/// - OverrideUsedAt records if the user broke the session with the master password.
/// - ActualEndTime may differ from PlannedEndTime (cancelled early, or extended).
/// </summary>
public sealed class FocusSession : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public FocusModeState State { get; private set; }
    public DateTime PlannedStartTime { get; private set; }
    public DateTime PlannedEndTime { get; private set; }
    public DateTime? ActualStartTime { get; private set; }
    public DateTime? ActualEndTime { get; private set; }
    public DateTime? OverrideUsedAt { get; private set; }
    public int PlannedDurationMinutes { get; private set; }

    // Which schedule/profile this session uses
    public Guid? ScheduleId { get; private set; }

    private FocusSession() { }

    public static FocusSession Create(string name, int durationMinutes, Guid? scheduleId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Focus session name cannot be empty.");
        if (durationMinutes < 1 || durationMinutes > 1440)
            throw new DomainException("Duration must be between 1 and 1440 minutes.");

        var now = DateTime.UtcNow;
        return new FocusSession
        {
            Name = name,
            State = FocusModeState.Active,
            PlannedDurationMinutes = durationMinutes,
            PlannedStartTime = now,
            PlannedEndTime = now.AddMinutes(durationMinutes),
            ActualStartTime = now,
            ScheduleId = scheduleId
        };
    }

    public void Complete()
    {
        if (State != FocusModeState.Active && State != FocusModeState.Paused)
            throw new DomainException("Session is not in an active state.");

        State = FocusModeState.Completed;
        ActualEndTime = DateTime.UtcNow;
        MarkUpdated();
    }

    public void Cancel(bool overrideUsed = false)
    {
        if (State == FocusModeState.Completed || State == FocusModeState.Cancelled)
            throw new DomainException("Session is already finished.");

        State = FocusModeState.Cancelled;
        ActualEndTime = DateTime.UtcNow;

        if (overrideUsed)
            OverrideUsedAt = DateTime.UtcNow;

        MarkUpdated();
    }

    public TimeSpan RemainingTime()
    {
        if (State != FocusModeState.Active) return TimeSpan.Zero;
        var remaining = PlannedEndTime - DateTime.UtcNow;
        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }

    public bool IsExpired() =>
        State == FocusModeState.Active && DateTime.UtcNow >= PlannedEndTime;
}
