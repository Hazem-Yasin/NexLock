using NexLock.Domain.Enums;
using NexLock.Domain.Interfaces;

namespace NexLock.Application.Dashboard;

// ── DTOs ──────────────────────────────────────────────────────────────────────

public sealed record DashboardStatsDto(
    int BlockedAppsToday,
    int BlockedWebsitesToday,
    int BlockedAppsThisWeek,
    int BlockedWebsitesThisWeek,
    int BlockedAppsThisMonth,
    int BlockedWebsitesThisMonth,
    int FocusSessionsToday,
    int TotalFocusMinutesToday,
    int TotalFocusMinutesThisWeek,
    bool IsFocusModeActive,
    bool IsAnyScheduleActive,
    DateTime GeneratedAt);

public sealed record RecentEventDto(
    Guid Id,
    int EventType,              // maps to BlockEventType
    DateTime OccurredAt,
    string? ProcessName,
    string? ExecutablePath,
    string? Url,
    string? MatchedPattern,
    Guid? TriggeringRuleId);

// ── Service ───────────────────────────────────────────────────────────────────

/// <summary>
/// Aggregates statistics for the dashboard view.
///
/// Design:
/// - All queries are read-only against the BlockEvent and FocusSession tables.
/// - Called on demand via IPC; not cached (SQLite COUNT queries are O(n) but fast
///   over tens of thousands of rows, well within the 500ms IPC timeout budget).
/// - We compute "today", "this week", and "this month" in LOCAL time to match
///   what users expect ("blocked today" = since midnight local time).
/// - Three separate concerns (events, focus, schedules) are kept in one service
///   to minimise IPC round trips — the UI gets everything in one call.
/// </summary>
public sealed class DashboardService(
    IBlockEventRepository eventRepo,
    IFocusSessionRepository focusRepo,
    IScheduleRepository scheduleRepo)
{
    public async Task<DashboardStatsDto> GetStatsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        // Boundaries in LOCAL time → converted back to UTC for DB queries
        var localNow   = TimeZoneInfo.ConvertTimeFromUtc(now, TimeZoneInfo.Local);
        var todayStart = TimeZoneInfo.ConvertTimeToUtc(
            localNow.Date, TimeZoneInfo.Local);
        var weekStart  = TimeZoneInfo.ConvertTimeToUtc(
            localNow.Date.AddDays(-(int)localNow.DayOfWeek), TimeZoneInfo.Local);
        var monthStart = TimeZoneInfo.ConvertTimeToUtc(
            new DateTime(localNow.Year, localNow.Month, 1), TimeZoneInfo.Local);

        var blockedAppsToday    = await eventRepo.GetCountByTypeAsync(
            BlockEventType.ApplicationBlocked, todayStart, now, ct);
        var blockedWebsToday    = await eventRepo.GetCountByTypeAsync(
            BlockEventType.WebsiteBlocked,     todayStart, now, ct);
        var blockedAppsWeek     = await eventRepo.GetCountByTypeAsync(
            BlockEventType.ApplicationBlocked, weekStart,  now, ct);
        var blockedWebsWeek     = await eventRepo.GetCountByTypeAsync(
            BlockEventType.WebsiteBlocked,     weekStart,  now, ct);
        var blockedAppsMonth    = await eventRepo.GetCountByTypeAsync(
            BlockEventType.ApplicationBlocked, monthStart, now, ct);
        var blockedWebsMonth    = await eventRepo.GetCountByTypeAsync(
            BlockEventType.WebsiteBlocked,     monthStart, now, ct);

        // Focus sessions today
        var todaySessions = await focusRepo.GetByDateRangeAsync(todayStart, now, ct);
        var focusMins = todaySessions
            .Where(s => s.State == FocusModeState.Completed || s.State == FocusModeState.Cancelled)
            .Sum(s => (int)(
                (s.ActualEndTime ?? s.PlannedEndTime) - s.PlannedStartTime
            ).TotalMinutes);

        var weekSessions  = await focusRepo.GetByDateRangeAsync(weekStart, now, ct);
        var focusMinsWeek = weekSessions
            .Where(s => s.State == FocusModeState.Completed || s.State == FocusModeState.Cancelled)
            .Sum(s => (int)(
                (s.ActualEndTime ?? s.PlannedEndTime) - s.PlannedStartTime
            ).TotalMinutes);

        var activeFocus    = await focusRepo.GetActiveSessionAsync(ct);
        var enabledScheds  = await scheduleRepo.GetActiveSchedulesAsync(ct);
        var anySchedActive = enabledScheds.Any(s => s.IsActiveAt(now));

        return new DashboardStatsDto(
            BlockedAppsToday:       blockedAppsToday,
            BlockedWebsitesToday:   blockedWebsToday,
            BlockedAppsThisWeek:    blockedAppsWeek,
            BlockedWebsitesThisWeek:blockedWebsWeek,
            BlockedAppsThisMonth:   blockedAppsMonth,
            BlockedWebsitesThisMonth:blockedWebsMonth,
            FocusSessionsToday:     todaySessions.Count,
            TotalFocusMinutesToday: focusMins,
            TotalFocusMinutesThisWeek: focusMinsWeek,
            IsFocusModeActive:      activeFocus != null,
            IsAnyScheduleActive:    anySchedActive,
            GeneratedAt:            now);
    }

    public async Task<IReadOnlyList<RecentEventDto>> GetRecentEventsAsync(
        int count = 50,
        CancellationToken ct = default)
    {
        var events = await eventRepo.GetRecentAsync(count, ct);
        return events.Select(e => new RecentEventDto(
            e.Id, (int)e.EventType, e.OccurredAt,
            e.ProcessName, e.ExecutablePath,
            e.Url, e.MatchedPattern,
            e.TriggeringRuleId)).ToList();
    }
}
