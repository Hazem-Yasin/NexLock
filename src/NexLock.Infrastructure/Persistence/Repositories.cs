using Microsoft.EntityFrameworkCore;
using NexLock.Domain.Entities;
using NexLock.Domain.Enums;
using NexLock.Domain.Interfaces;

namespace NexLock.Infrastructure.Persistence;

/// <summary>
/// Generic EF Core repository base. Implements all common CRUD operations.
/// Each domain-specific repository extends this with its own queries.
/// </summary>
public abstract class EfRepository<T>(NexLockDbContext context) : IRepository<T>
    where T : class
{
    protected readonly NexLockDbContext Context = context;

    public async Task<T?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        await Context.Set<T>().FindAsync([id], ct);

    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default) =>
        await Context.Set<T>().ToListAsync(ct);

    public async Task AddAsync(T entity, CancellationToken ct = default) =>
        await Context.Set<T>().AddAsync(entity, ct);

    public Task UpdateAsync(T entity, CancellationToken ct = default)
    {
        Context.Set<T>().Update(entity);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(T entity, CancellationToken ct = default)
    {
        Context.Set<T>().Remove(entity);
        return Task.CompletedTask;
    }

    public async Task<int> SaveChangesAsync(CancellationToken ct = default) =>
        await Context.SaveChangesAsync(ct);
}

public sealed class BlockRuleRepository(NexLockDbContext context)
    : EfRepository<BlockRule>(context), IBlockRuleRepository
{
    public async Task<IReadOnlyList<BlockRule>> GetActiveRulesAsync(CancellationToken ct = default) =>
        await Context.BlockRules
            .Where(r => r.Status == RuleStatus.Active)
            .OrderByDescending(r => r.Priority)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<BlockRule>> GetByTypeAsync(BlockRuleType type, CancellationToken ct = default) =>
        await Context.BlockRules
            .Where(r => r.Type == type && r.Status == RuleStatus.Active)
            .OrderByDescending(r => r.Priority)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<BlockRule>> GetByCategoryAsync(Guid categoryId, CancellationToken ct = default) =>
        await Context.BlockRules
            .Where(r => r.CategoryId == categoryId && r.Status == RuleStatus.Active)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<BlockRule>> GetAllowRulesAsync(CancellationToken ct = default) =>
        await Context.BlockRules
            .Where(r => r.IsAllowRule && r.Status == RuleStatus.Active)
            .OrderByDescending(r => r.Priority)
            .ToListAsync(ct);

    public async Task<BlockRule?> GetByProcessNameAsync(string processName, CancellationToken ct = default) =>
        await Context.BlockRules
            .Where(r => r.ProcessName == processName.ToLowerInvariant() && r.Status == RuleStatus.Active)
            .FirstOrDefaultAsync(ct);
}

public sealed class MasterPasswordRepository(NexLockDbContext context)
    : EfRepository<MasterPassword>(context), IMasterPasswordRepository
{
    public async Task<MasterPassword?> GetCurrentAsync(CancellationToken ct = default) =>
        await Context.MasterPasswords
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
}

public sealed class BlockEventRepository(NexLockDbContext context)
    : EfRepository<BlockEvent>(context), IBlockEventRepository
{
    public async Task<IReadOnlyList<BlockEvent>> GetRecentAsync(int count, CancellationToken ct = default) =>
        await Context.BlockEvents
            .OrderByDescending(e => e.OccurredAt)
            .Take(count)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<BlockEvent>> GetByDateRangeAsync(
        DateTime from, DateTime to, CancellationToken ct = default) =>
        await Context.BlockEvents
            .Where(e => e.OccurredAt >= from && e.OccurredAt <= to)
            .OrderByDescending(e => e.OccurredAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<BlockEvent>> GetByTypeAsync(
        BlockEventType type, CancellationToken ct = default) =>
        await Context.BlockEvents
            .Where(e => e.EventType == type)
            .OrderByDescending(e => e.OccurredAt)
            .ToListAsync(ct);

    public async Task<int> GetCountByTypeAsync(
        BlockEventType type, DateTime from, DateTime to, CancellationToken ct = default) =>
        await Context.BlockEvents
            .CountAsync(e => e.EventType == type && e.OccurredAt >= from && e.OccurredAt <= to, ct);
}

public sealed class ScheduleRepository(NexLockDbContext context)
    : EfRepository<Schedule>(context), IScheduleRepository
{
    public async Task<IReadOnlyList<Schedule>> GetActiveSchedulesAsync(CancellationToken ct = default) =>
        await Context.Schedules
            .Where(s => s.IsEnabled)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Schedule>> GetSchedulesForRuleAsync(
        Guid ruleId, CancellationToken ct = default)
    {
        // Load all enabled schedules and filter in memory (RuleIds stored as JSON)
        var all = await Context.Schedules.Where(s => s.IsEnabled).ToListAsync(ct);
        return all.Where(s => s.RuleIds.Contains(ruleId)).ToList();
    }
}

public sealed class FocusSessionRepository(NexLockDbContext context)
    : EfRepository<FocusSession>(context), IFocusSessionRepository
{
    public async Task<FocusSession?> GetActiveSessionAsync(CancellationToken ct = default) =>
        await Context.FocusSessions
            .Where(s => s.State == FocusModeState.Active)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FocusSession>> GetByDateRangeAsync(
        DateTime from, DateTime to, CancellationToken ct = default) =>
        await Context.FocusSessions
            .Where(s => s.PlannedStartTime >= from && s.PlannedStartTime <= to)
            .OrderByDescending(s => s.PlannedStartTime)
            .ToListAsync(ct);
}

public sealed class RuleCategoryRepository(NexLockDbContext context)
    : EfRepository<RuleCategory>(context), IRuleCategoryRepository
{
    public async Task<RuleCategory?> GetByNameAsync(string name, CancellationToken ct = default) =>
        await Context.RuleCategories
            .FirstOrDefaultAsync(c => c.Name == name, ct);

    public async Task<IReadOnlyList<RuleCategory>> GetSystemCategoriesAsync(CancellationToken ct = default) =>
        await Context.RuleCategories
            .Where(c => c.IsSystem)
            .ToListAsync(ct);
}
