using NexLock.Domain.Entities;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;

namespace NexLock.Domain.Tests;

// ── Schedule.IsActiveAt() Tests ───────────────────────────────────────────────

public sealed class ScheduleActiveAtTests
{
    // Helper: convert a local time description to UTC for testing
    // We test at a fixed local "now" by injecting a UTC value that,
    // when converted to local time, gives us the desired local clock.
    private static DateTime LocalToUtc(
        System.DayOfWeek day, int hour, int minute = 0)
    {
        var today = DateTime.Today;
        // Advance to the target DayOfWeek from today's week base
        var daysUntil = ((int)day - (int)today.DayOfWeek + 7) % 7;
        var localDt = today.AddDays(daysUntil)
                           .AddHours(hour)
                           .AddMinutes(minute);
        return TimeZoneInfo.ConvertTimeToUtc(localDt, TimeZoneInfo.Local);
    }

    // ── Daily schedules ───────────────────────────────────────────────────────

    [Fact]
    public void Daily_WithinWindow_AllDays_ShouldBeActive()
    {
        var schedule = Schedule.CreateDaily(
            "Work", new TimeOnly(9, 0), new TimeOnly(17, 0));

        // 10:00 on any weekday should be active
        var utcNow = LocalToUtc(System.DayOfWeek.Wednesday, 10);
        Assert.True(schedule.IsActiveAt(utcNow));
    }

    [Fact]
    public void Daily_BeforeWindow_ShouldNotBeActive()
    {
        var schedule = Schedule.CreateDaily(
            "Work", new TimeOnly(9, 0), new TimeOnly(17, 0));

        var utcNow = LocalToUtc(System.DayOfWeek.Wednesday, 8, 30);
        Assert.False(schedule.IsActiveAt(utcNow));
    }

    [Fact]
    public void Daily_AfterWindow_ShouldNotBeActive()
    {
        var schedule = Schedule.CreateDaily(
            "Work", new TimeOnly(9, 0), new TimeOnly(17, 0));

        var utcNow = LocalToUtc(System.DayOfWeek.Wednesday, 17, 30);
        Assert.False(schedule.IsActiveAt(utcNow));
    }

    [Fact]
    public void Daily_AtEndTime_ShouldNotBeActive()
    {
        // EndTime is exclusive (time < EndTime)
        var schedule = Schedule.CreateDaily(
            "Work", new TimeOnly(9, 0), new TimeOnly(17, 0));

        var utcNow = LocalToUtc(System.DayOfWeek.Wednesday, 17, 0);
        Assert.False(schedule.IsActiveAt(utcNow));
    }

    // ── Weekly schedules ──────────────────────────────────────────────────────

    [Fact]
    public void Weekly_Weekdays_ShouldNotActivateOnWeekend()
    {
        var schedule = Schedule.CreateWeekly(
            "Weekdays", new TimeOnly(9, 0), new TimeOnly(17, 0),
            DayOfWeekFlags.Weekdays);

        var saturdayUtc = LocalToUtc(System.DayOfWeek.Saturday, 12);
        Assert.False(schedule.IsActiveAt(saturdayUtc));
    }

    [Fact]
    public void Weekly_Weekdays_ShouldActivateOnMonday()
    {
        var schedule = Schedule.CreateWeekly(
            "Weekdays", new TimeOnly(9, 0), new TimeOnly(17, 0),
            DayOfWeekFlags.Weekdays);

        var mondayUtc = LocalToUtc(System.DayOfWeek.Monday, 10);
        Assert.True(schedule.IsActiveAt(mondayUtc));
    }

    [Fact]
    public void Weekly_Weekend_ShouldNotActivateOnWeekday()
    {
        var schedule = Schedule.CreateWeekly(
            "Weekend", new TimeOnly(10, 0), new TimeOnly(22, 0),
            DayOfWeekFlags.Weekend);

        var tuesdayUtc = LocalToUtc(System.DayOfWeek.Tuesday, 14);
        Assert.False(schedule.IsActiveAt(tuesdayUtc));
    }

    [Fact]
    public void Weekly_Weekend_ShouldActivateOnSaturday()
    {
        var schedule = Schedule.CreateWeekly(
            "Weekend", new TimeOnly(10, 0), new TimeOnly(22, 0),
            DayOfWeekFlags.Weekend);

        var saturdayUtc = LocalToUtc(System.DayOfWeek.Saturday, 12);
        Assert.True(schedule.IsActiveAt(saturdayUtc));
    }

    // ── Disabled schedule ──────────────────────────────────────────────────────

    [Fact]
    public void Disabled_ShouldNeverBeActive()
    {
        var schedule = Schedule.CreateDaily(
            "Paused", new TimeOnly(9, 0), new TimeOnly(17, 0));
        schedule.Disable();

        var utcNow = LocalToUtc(System.DayOfWeek.Wednesday, 12);
        Assert.False(schedule.IsActiveAt(utcNow));
    }

    [Fact]
    public void EnableDisable_CyclesCorrectly()
    {
        var schedule = Schedule.CreateDaily(
            "Toggle", new TimeOnly(9, 0), new TimeOnly(17, 0));

        var utcNow = LocalToUtc(System.DayOfWeek.Wednesday, 12);
        Assert.True(schedule.IsActiveAt(utcNow));

        schedule.Disable();
        Assert.False(schedule.IsActiveAt(utcNow));

        schedule.Enable();
        Assert.True(schedule.IsActiveAt(utcNow));
    }

    // ── SpecificDate schedule ──────────────────────────────────────────────────

    [Fact]
    public void SpecificDate_OnTheCorrectDate_ShouldBeActive()
    {
        var targetDate = DateOnly.FromDateTime(DateTime.Today);
        var schedule = Schedule.CreateSpecificDate(
            "Today Only", targetDate, new TimeOnly(0, 0), new TimeOnly(23, 59));

        var utcNow = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.Today.AddHours(12), TimeZoneInfo.Local);
        Assert.True(schedule.IsActiveAt(utcNow));
    }

    [Fact]
    public void SpecificDate_OnDifferentDate_ShouldNotBeActive()
    {
        var pastDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-1));
        var schedule = Schedule.CreateSpecificDate(
            "Yesterday", pastDate, new TimeOnly(0, 0), new TimeOnly(23, 59));

        var utcNow = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.Today.AddHours(12), TimeZoneInfo.Local);
        Assert.False(schedule.IsActiveAt(utcNow));
    }

    // ── Validation ────────────────────────────────────────────────────────────

    [Fact]
    public void CreateDaily_StartAfterEnd_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            Schedule.CreateDaily("Bad", new TimeOnly(17, 0), new TimeOnly(9, 0)));
    }

    [Fact]
    public void CreateWeekly_NoDays_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            Schedule.CreateWeekly("Bad", new TimeOnly(9, 0), new TimeOnly(17, 0),
                DayOfWeekFlags.None));
    }

    [Fact]
    public void CreateDaily_EmptyName_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() =>
            Schedule.CreateDaily("", new TimeOnly(9, 0), new TimeOnly(17, 0)));
    }
}

// ── FocusSession Lifecycle Tests ─────────────────────────────────────────────

public sealed class FocusSessionLifecycleTests
{
    [Fact]
    public void Create_ValidInput_ReturnActiveSession()
    {
        var session = FocusSession.Create("Deep Work", 25);

        Assert.Equal("Deep Work", session.Name);
        Assert.Equal(FocusModeState.Active, session.State);
        Assert.Equal(25, session.PlannedDurationMinutes);
        Assert.NotNull(session.ActualStartTime);
        Assert.True(session.PlannedEndTime > session.PlannedStartTime);
    }

    [Fact]
    public void Create_EmptyName_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => FocusSession.Create("", 25));
    }

    [Fact]
    public void Create_DurationZero_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => FocusSession.Create("Test", 0));
    }

    [Fact]
    public void Create_DurationOverMax_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => FocusSession.Create("Test", 1441));
    }

    [Fact]
    public void Complete_FromActive_SetsCompletedState()
    {
        var session = FocusSession.Create("Work", 25);
        session.Complete();

        Assert.Equal(FocusModeState.Completed, session.State);
        Assert.NotNull(session.ActualEndTime);
    }

    [Fact]
    public void Cancel_FromActive_SetsCancelledState()
    {
        var session = FocusSession.Create("Work", 25);
        session.Cancel();

        Assert.Equal(FocusModeState.Cancelled, session.State);
        Assert.NotNull(session.ActualEndTime);
        Assert.Null(session.OverrideUsedAt);
    }

    [Fact]
    public void Cancel_WithOverride_RecordsOverrideTime()
    {
        var session = FocusSession.Create("Work", 25);
        session.Cancel(overrideUsed: true);

        Assert.Equal(FocusModeState.Cancelled, session.State);
        Assert.NotNull(session.OverrideUsedAt);
    }

    [Fact]
    public void Cancel_AlreadyCancelled_ThrowsDomainException()
    {
        var session = FocusSession.Create("Work", 25);
        session.Cancel();
        Assert.Throws<DomainException>(() => session.Cancel());
    }

    [Fact]
    public void RemainingTime_ActiveSession_ReturnsPositiveTimeSpan()
    {
        var session = FocusSession.Create("Work", 60);
        var remaining = session.RemainingTime();

        Assert.True(remaining > TimeSpan.Zero);
        Assert.True(remaining <= TimeSpan.FromMinutes(60));
    }

    [Fact]
    public void RemainingTime_CompletedSession_ReturnsZero()
    {
        var session = FocusSession.Create("Work", 25);
        session.Complete();
        Assert.Equal(TimeSpan.Zero, session.RemainingTime());
    }

    [Fact]
    public void IsExpired_NotExpired_ReturnsFalse()
    {
        var session = FocusSession.Create("Work", 60);
        Assert.False(session.IsExpired());
    }
}
