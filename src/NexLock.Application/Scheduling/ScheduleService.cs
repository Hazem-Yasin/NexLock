using NexLock.Domain.Entities;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;
using NexLock.Domain.Interfaces;

namespace NexLock.Application.Scheduling;

// ── Request DTOs ──────────────────────────────────────────────────────────────

public sealed record CreateDailyScheduleRequest(
    string Name,
    TimeOnly StartTime,
    TimeOnly EndTime,
    DayOfWeekFlags ActiveDays,
    string Description = "");

public sealed record CreateWeeklyScheduleRequest(
    string Name,
    TimeOnly StartTime,
    TimeOnly EndTime,
    DayOfWeekFlags ActiveDays,
    string Description = "");

public sealed record CreateSpecificDateScheduleRequest(
    string Name,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Description = "");

// ── Response DTO ──────────────────────────────────────────────────────────────

public sealed record ScheduleDto(
    Guid Id,
    string Name,
    string Description,
    int Type,                   // maps to ScheduleType enum
    bool IsEnabled,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    int ActiveDays,             // maps to DayOfWeekFlags bitmask
    DateOnly? SpecificDate,
    DateTime? AbsoluteStart,
    DateTime? AbsoluteEnd,
    int? DurationMinutes,
    bool IsCurrentlyActive,
    DateTime CreatedAt,
    DateTime UpdatedAt);

// ── Service ───────────────────────────────────────────────────────────────────

/// <summary>
/// Manages time-based enforcement schedules.
///
/// Schedules define WHEN block rules are active. The enforcement worker
/// reads the active schedule list every minute and activates/deactivates
/// the block rule cache accordingly.
///
/// Design decisions:
/// - ScheduleService manages the lifecycle of Schedule domain entities.
/// - IsActiveAt() evaluation lives on the domain entity itself (pure, testable).
/// - The service exposes GetActiveNowAsync() so the EnforcementWorker can
///   query "what is active right now?" without knowing the evaluation logic.
/// - Schedule-to-rule bindings are stored in the DB as a list of RuleIds
///   on the Schedule entity. No join table — keeps queries simple.
/// </summary>
public sealed class ScheduleService(IScheduleRepository scheduleRepo)
{
    public async Task<ScheduleDto> CreateDailyAsync(
        CreateDailyScheduleRequest request,
        CancellationToken ct = default)
    {
        var schedule = Schedule.CreateDaily(
            request.Name, request.StartTime, request.EndTime,
            request.ActiveDays, request.Description);

        await scheduleRepo.AddAsync(schedule, ct);
        await scheduleRepo.SaveChangesAsync(ct);
        return ToDto(schedule);
    }

    public async Task<ScheduleDto> CreateWeeklyAsync(
        CreateWeeklyScheduleRequest request,
        CancellationToken ct = default)
    {
        var schedule = Schedule.CreateWeekly(
            request.Name, request.StartTime, request.EndTime,
            request.ActiveDays, request.Description);

        await scheduleRepo.AddAsync(schedule, ct);
        await scheduleRepo.SaveChangesAsync(ct);
        return ToDto(schedule);
    }

    public async Task<ScheduleDto> CreateSpecificDateAsync(
        CreateSpecificDateScheduleRequest request,
        CancellationToken ct = default)
    {
        var schedule = Schedule.CreateSpecificDate(
            request.Name, request.Date,
            request.StartTime, request.EndTime,
            request.Description);

        await scheduleRepo.AddAsync(schedule, ct);
        await scheduleRepo.SaveChangesAsync(ct);
        return ToDto(schedule);
    }

    public async Task<IReadOnlyList<ScheduleDto>> GetAllAsync(CancellationToken ct = default)
    {
        var schedules = await scheduleRepo.GetAllAsync(ct);
        return schedules.Select(ToDto).ToList();
    }

    /// <summary>
    /// Returns all schedules that are currently active based on the real clock.
    /// Used by the EnforcementWorker on each evaluation tick.
    /// </summary>
    public async Task<IReadOnlyList<Schedule>> GetActiveNowAsync(CancellationToken ct = default)
    {
        var enabled = await scheduleRepo.GetActiveSchedulesAsync(ct);
        var now = DateTime.UtcNow;
        return enabled.Where(s => s.IsActiveAt(now)).ToList();
    }

    public async Task ToggleAsync(Guid scheduleId, bool enable, CancellationToken ct = default)
    {
        var schedule = await scheduleRepo.GetByIdAsync(scheduleId, ct)
            ?? throw new DomainException($"Schedule {scheduleId} not found.");

        if (enable) schedule.Enable();
        else schedule.Disable();

        await scheduleRepo.UpdateAsync(schedule, ct);
        await scheduleRepo.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid scheduleId, CancellationToken ct = default)
    {
        var schedule = await scheduleRepo.GetByIdAsync(scheduleId, ct)
            ?? throw new DomainException($"Schedule {scheduleId} not found.");

        await scheduleRepo.DeleteAsync(schedule, ct);
        await scheduleRepo.SaveChangesAsync(ct);
    }

    private static ScheduleDto ToDto(Schedule s) => new(
        s.Id, s.Name, s.Description,
        (int)s.Type, s.IsEnabled,
        s.StartTime, s.EndTime,
        (int)s.ActiveDays, s.SpecificDate,
        s.AbsoluteStart, s.AbsoluteEnd,
        s.DurationMinutes,
        IsCurrentlyActive: s.IsActiveAt(DateTime.UtcNow),
        s.CreatedAt, s.UpdatedAt);
}
