using NexLock.Domain.Common;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;

namespace NexLock.Domain.Entities;

/// <summary>
/// Defines a time-based enforcement window.
///
/// Design decisions:
/// - A schedule binds a collection of BlockRules to a time window.
/// - DayOfWeekFlags (bitmask) avoids a join table for simple weekly schedules.
/// - SpecificDate schedules use StartDate; the time window still applies on that date.
/// - The Service evaluates active schedules every minute to apply/remove rules.
/// - IsEnabled lets users pause without deleting.
/// </summary>
public sealed class Schedule : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public ScheduleType Type { get; private set; }
    public bool IsEnabled { get; private set; }

    // Daily/weekly schedules: time-of-day window
    public TimeOnly? StartTime { get; private set; }
    public TimeOnly? EndTime { get; private set; }

    // Weekly schedule: bitmask of active days
    public DayOfWeekFlags ActiveDays { get; private set; }

    // SpecificDate schedule
    public DateOnly? SpecificDate { get; private set; }

    // Temporary / focus session: absolute start/end
    public DateTime? AbsoluteStart { get; private set; }
    public DateTime? AbsoluteEnd { get; private set; }

    // Focus session duration in minutes (alternative to AbsoluteEnd)
    public int? DurationMinutes { get; private set; }

    // Block rules associated with this schedule (navigation property)
    private readonly List<Guid> _ruleIds = [];
    public IReadOnlyList<Guid> RuleIds => _ruleIds.AsReadOnly();

    private Schedule() { }

    public static Schedule CreateDaily(
        string name,
        TimeOnly startTime,
        TimeOnly endTime,
        DayOfWeekFlags activeDays = DayOfWeekFlags.AllDays,
        string description = "")
    {
        ValidateName(name);
        if (startTime >= endTime)
            throw new DomainException("Start time must be before end time.");

        return new Schedule
        {
            Name = name,
            Description = description,
            Type = ScheduleType.Daily,
            StartTime = startTime,
            EndTime = endTime,
            ActiveDays = activeDays,
            IsEnabled = true
        };
    }

    public static Schedule CreateWeekly(
        string name,
        TimeOnly startTime,
        TimeOnly endTime,
        DayOfWeekFlags activeDays,
        string description = "")
    {
        ValidateName(name);
        if (activeDays == DayOfWeekFlags.None)
            throw new DomainException("At least one day must be selected for a weekly schedule.");
        if (startTime >= endTime)
            throw new DomainException("Start time must be before end time.");

        return new Schedule
        {
            Name = name,
            Description = description,
            Type = ScheduleType.Weekly,
            StartTime = startTime,
            EndTime = endTime,
            ActiveDays = activeDays,
            IsEnabled = true
        };
    }

    public static Schedule CreateFocusSession(
        string name,
        int durationMinutes,
        string description = "")
    {
        ValidateName(name);
        if (durationMinutes < 1 || durationMinutes > 1440)
            throw new DomainException("Focus session duration must be between 1 and 1440 minutes.");

        return new Schedule
        {
            Name = name,
            Description = description,
            Type = ScheduleType.FocusSession,
            DurationMinutes = durationMinutes,
            IsEnabled = true
        };
    }

    public static Schedule CreateSpecificDate(
        string name,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        string description = "")
    {
        ValidateName(name);
        if (startTime >= endTime)
            throw new DomainException("Start time must be before end time.");

        return new Schedule
        {
            Name = name,
            Description = description,
            Type = ScheduleType.SpecificDate,
            SpecificDate = date,
            StartTime = startTime,
            EndTime = endTime,
            IsEnabled = true
        };
    }

    /// <summary>
    /// Starts a focus session by setting absolute start/end times.
    /// Returns the calculated end time.
    /// </summary>
    public DateTime StartFocusSession()
    {
        if (Type != ScheduleType.FocusSession)
            throw new DomainException("StartFocusSession is only valid for FocusSession schedules.");
        if (!DurationMinutes.HasValue)
            throw new DomainException("Duration must be set before starting a focus session.");

        AbsoluteStart = DateTime.UtcNow;
        AbsoluteEnd = DateTime.UtcNow.AddMinutes(DurationMinutes.Value);
        MarkUpdated();
        return AbsoluteEnd.Value;
    }

    /// <summary>
    /// Determines if this schedule is currently active based on the current UTC time.
    /// </summary>
    public bool IsActiveAt(DateTime utcNow)
    {
        if (!IsEnabled) return false;

        return Type switch
        {
            ScheduleType.Daily or ScheduleType.Weekly => IsTimeWindowActive(utcNow),
            ScheduleType.SpecificDate => IsSpecificDateActive(utcNow),
            ScheduleType.FocusSession => IsAbsoluteWindowActive(utcNow),
            _ => IsAbsoluteWindowActive(utcNow)
        };
    }

    public void AddRule(Guid ruleId)
    {
        if (!_ruleIds.Contains(ruleId))
            _ruleIds.Add(ruleId);
    }

    public void RemoveRule(Guid ruleId) =>
        _ruleIds.Remove(ruleId);

    public void Enable()
    {
        IsEnabled = true;
        MarkUpdated();
    }

    public void Disable()
    {
        IsEnabled = false;
        MarkUpdated();
    }

    private bool IsTimeWindowActive(DateTime utcNow)
    {
        if (!StartTime.HasValue || !EndTime.HasValue) return false;

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, TimeZoneInfo.Local);
        var localDay = localNow.DayOfWeek;
        var localTime = TimeOnly.FromDateTime(localNow);

        // Check day of week
        var dayFlag = localDay switch
        {
            System.DayOfWeek.Monday => DayOfWeekFlags.Monday,
            System.DayOfWeek.Tuesday => DayOfWeekFlags.Tuesday,
            System.DayOfWeek.Wednesday => DayOfWeekFlags.Wednesday,
            System.DayOfWeek.Thursday => DayOfWeekFlags.Thursday,
            System.DayOfWeek.Friday => DayOfWeekFlags.Friday,
            System.DayOfWeek.Saturday => DayOfWeekFlags.Saturday,
            System.DayOfWeek.Sunday => DayOfWeekFlags.Sunday,
            _ => DayOfWeekFlags.None
        };

        if ((ActiveDays & dayFlag) == DayOfWeekFlags.None) return false;

        return localTime >= StartTime.Value && localTime < EndTime.Value;
    }

    private bool IsSpecificDateActive(DateTime utcNow)
    {
        if (!SpecificDate.HasValue || !StartTime.HasValue || !EndTime.HasValue)
            return false;

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, TimeZoneInfo.Local);
        var localDate = DateOnly.FromDateTime(localNow);
        var localTime = TimeOnly.FromDateTime(localNow);

        return localDate == SpecificDate.Value &&
               localTime >= StartTime.Value &&
               localTime < EndTime.Value;
    }

    private bool IsAbsoluteWindowActive(DateTime utcNow) =>
        AbsoluteStart.HasValue &&
        AbsoluteEnd.HasValue &&
        utcNow >= AbsoluteStart.Value &&
        utcNow < AbsoluteEnd.Value;

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Schedule name cannot be empty.");
        if (name.Length > 200)
            throw new DomainException("Schedule name cannot exceed 200 characters.");
    }
}
