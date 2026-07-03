using NexLock.Domain.Entities;
using NexLock.Domain.Enums;

namespace NexLock.Domain.Interfaces;

public interface IBlockRuleRepository : IRepository<BlockRule>
{
    Task<IReadOnlyList<BlockRule>> GetActiveRulesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<BlockRule>> GetByTypeAsync(BlockRuleType type, CancellationToken ct = default);
    Task<IReadOnlyList<BlockRule>> GetByCategoryAsync(Guid categoryId, CancellationToken ct = default);
    Task<IReadOnlyList<BlockRule>> GetAllowRulesAsync(CancellationToken ct = default);
    Task<BlockRule?> GetByProcessNameAsync(string processName, CancellationToken ct = default);
}

public interface IMasterPasswordRepository : IRepository<MasterPassword>
{
    /// <summary>
    /// Gets the single master password record (there is always exactly one).
    /// </summary>
    Task<MasterPassword?> GetCurrentAsync(CancellationToken ct = default);
}

public interface IBlockEventRepository : IRepository<BlockEvent>
{
    Task<IReadOnlyList<BlockEvent>> GetRecentAsync(int count, CancellationToken ct = default);
    Task<IReadOnlyList<BlockEvent>> GetByDateRangeAsync(DateTime from, DateTime to, CancellationToken ct = default);
    Task<IReadOnlyList<BlockEvent>> GetByTypeAsync(BlockEventType type, CancellationToken ct = default);
    Task<int> GetCountByTypeAsync(BlockEventType type, DateTime from, DateTime to, CancellationToken ct = default);
}

public interface IScheduleRepository : IRepository<Schedule>
{
    Task<IReadOnlyList<Schedule>> GetActiveSchedulesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Schedule>> GetSchedulesForRuleAsync(Guid ruleId, CancellationToken ct = default);
}

public interface IFocusSessionRepository : IRepository<FocusSession>
{
    Task<FocusSession?> GetActiveSessionAsync(CancellationToken ct = default);
    Task<IReadOnlyList<FocusSession>> GetByDateRangeAsync(DateTime from, DateTime to, CancellationToken ct = default);
}

public interface IRuleCategoryRepository : IRepository<RuleCategory>
{
    Task<RuleCategory?> GetByNameAsync(string name, CancellationToken ct = default);
    Task<IReadOnlyList<RuleCategory>> GetSystemCategoriesAsync(CancellationToken ct = default);
}
