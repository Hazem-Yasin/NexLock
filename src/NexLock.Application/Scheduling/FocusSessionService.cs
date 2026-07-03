using NexLock.Domain.Entities;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;
using NexLock.Domain.Interfaces;

namespace NexLock.Application.Scheduling;

// ── DTOs ──────────────────────────────────────────────────────────────────────

public sealed record StartFocusSessionRequest(
    string Name,
    int DurationMinutes);

public sealed record FocusSessionDto(
    Guid Id,
    string Name,
    int State,                  // maps to FocusModeState enum
    DateTime PlannedStartTime,
    DateTime PlannedEndTime,
    int PlannedDurationMinutes,
    TimeSpan RemainingTime,
    bool IsExpired,
    DateTime? ActualEndTime,
    bool OverrideUsed,
    DateTime CreatedAt);

// ── Service ───────────────────────────────────────────────────────────────────

/// <summary>
/// Manages focus sessions — timed blocks where only approved apps/sites are allowed.
///
/// Design decisions:
/// - Only one focus session can be active at a time. Starting a new one while
///   one is active raises a DomainException.
/// - "Emergency override" means the user cancelled early by supplying the master
///   password. We record the timestamp so it shows up in the dashboard.
/// - The enforcement worker reads GetActiveSessionAsync() to know whether
///   focus mode is currently active. When active, the BlockRuleCache switches
///   to allow-list-only mode (all apps not explicitly allowed are blocked).
/// - Session expiry is checked by the EnforcementWorker heartbeat. When
///   PlannedEndTime is reached the session is auto-completed.
/// </summary>
public sealed class FocusSessionService(IFocusSessionRepository sessionRepo)
{
    public async Task<FocusSessionDto> StartSessionAsync(
        StartFocusSessionRequest request,
        CancellationToken ct = default)
    {
        // Enforce single active session constraint
        var existing = await sessionRepo.GetActiveSessionAsync(ct);
        if (existing != null)
            throw new DomainException(
                "A focus session is already active. Stop it before starting a new one.");

        var session = FocusSession.Create(request.Name, request.DurationMinutes);
        await sessionRepo.AddAsync(session, ct);
        await sessionRepo.SaveChangesAsync(ct);
        return ToDto(session);
    }

    /// <summary>
    /// Returns the currently active session, or null if none is running.
    /// </summary>
    public async Task<FocusSessionDto?> GetActiveSessionAsync(CancellationToken ct = default)
    {
        var session = await sessionRepo.GetActiveSessionAsync(ct);
        return session == null ? null : ToDto(session);
    }

    /// <summary>
    /// Cancels the active focus session.
    /// overrideUsed should be true when the user provided the master password to break focus.
    /// </summary>
    public async Task StopSessionAsync(bool overrideUsed = false, CancellationToken ct = default)
    {
        var session = await sessionRepo.GetActiveSessionAsync(ct)
            ?? throw new DomainException("No active focus session to stop.");

        session.Cancel(overrideUsed);
        await sessionRepo.UpdateAsync(session, ct);
        await sessionRepo.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Called by the EnforcementWorker heartbeat to auto-complete expired sessions.
    /// Returns true if a session was completed.
    /// </summary>
    public async Task<bool> CompleteExpiredSessionAsync(CancellationToken ct = default)
    {
        var session = await sessionRepo.GetActiveSessionAsync(ct);
        if (session == null || !session.IsExpired()) return false;

        session.Complete();
        await sessionRepo.UpdateAsync(session, ct);
        await sessionRepo.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<FocusSessionDto>> GetRecentAsync(
        int count = 10,
        CancellationToken ct = default)
    {
        // GetByDateRange for last 30 days as a proxy for "recent"
        var from = DateTime.UtcNow.AddDays(-30);
        var sessions = await sessionRepo.GetByDateRangeAsync(from, DateTime.UtcNow, ct);
        return sessions
            .OrderByDescending(s => s.CreatedAt)
            .Take(count)
            .Select(ToDto)
            .ToList();
    }

    // ── Focus mode enforcement state ─────────────────────────────────────────

    /// <summary>
    /// True if a focus session is currently active.
    /// The EnforcementWorker polls this to decide whether to engage focus mode.
    /// </summary>
    public async Task<bool> IsFocusModeActiveAsync(CancellationToken ct = default)
    {
        var session = await sessionRepo.GetActiveSessionAsync(ct);
        return session is { State: FocusModeState.Active } && !session.IsExpired();
    }

    private static FocusSessionDto ToDto(FocusSession s) => new(
        s.Id, s.Name, (int)s.State,
        s.PlannedStartTime, s.PlannedEndTime,
        s.PlannedDurationMinutes,
        RemainingTime: s.RemainingTime(),
        IsExpired: s.IsExpired(),
        s.ActualEndTime,
        OverrideUsed: s.OverrideUsedAt.HasValue,
        s.CreatedAt);
}
