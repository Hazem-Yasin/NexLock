using NexLock.Application.Common.Interfaces;
using NexLock.Domain.Entities;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;
using NexLock.Domain.Interfaces;

namespace NexLock.Application.Blocking;

// ── DTOs ─────────────────────────────────────────────────────────────────────

public sealed record AddAppBlockRuleRequest(
    string Name,
    string ProcessName,
    string? ExecutablePath = null,
    string? PackageFamilyName = null,
    string Description = "",
    int Priority = 0);

public sealed record AddWebsiteBlockRuleRequest(
    string Name,
    BlockRuleType RuleType,
    string Pattern,
    bool IsCaseSensitive = false,
    Guid? CategoryId = null,
    string Description = "",
    int Priority = 0,
    bool IsAllowRule = false);

public sealed record BlockRuleDto(
    Guid Id,
    string Name,
    string Description,
    BlockRuleType Type,
    RuleStatus Status,
    string? ProcessName,
    string? ExecutablePath,
    string? Pattern,
    bool IsAllowRule,
    int Priority,
    bool IsTemporary,
    DateTime? ExpiresAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);

// ── Service ───────────────────────────────────────────────────────────────────

/// <summary>
/// Application service for all block rule management operations.
///
/// Design:
/// - All writes also refresh the IBlockRuleCache so enforcement is immediately updated.
/// - Caller authentication (via IPC) is handled at the IPC layer; by the time
///   we reach this service, the request has already been authenticated.
/// </summary>
public sealed class BlockingService
{
    private readonly IBlockRuleRepository _ruleRepo;
    private readonly IBlockRuleCache _cache;

    public BlockingService(IBlockRuleRepository ruleRepo, IBlockRuleCache cache)
    {
        _ruleRepo = ruleRepo;
        _cache = cache;
    }

    public async Task<BlockRuleDto> AddApplicationRuleAsync(
        AddAppBlockRuleRequest request,
        CancellationToken ct = default)
    {
        var rule = BlockRule.CreateApplicationRule(
            request.Name,
            request.ProcessName,
            request.ExecutablePath,
            request.PackageFamilyName,
            request.Description,
            request.Priority);

        await _ruleRepo.AddAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        await RefreshCacheAsync(ct);

        return ToDto(rule);
    }

    public async Task<BlockRuleDto> AddWebsiteRuleAsync(
        AddWebsiteBlockRuleRequest request,
        CancellationToken ct = default)
    {
        BlockRule rule = request.IsAllowRule
            ? BlockRule.CreateAllowRule(request.Name, request.RuleType, request.Pattern,
                request.Description, request.Priority)
            : BlockRule.CreateWebsiteRule(request.Name, request.RuleType, request.Pattern,
                request.IsCaseSensitive, request.CategoryId, request.Description, request.Priority);

        await _ruleRepo.AddAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        // Website rules don't affect the process cache
        return ToDto(rule);
    }

    public async Task<IReadOnlyList<BlockRuleDto>> GetAllRulesAsync(CancellationToken ct = default)
    {
        var rules = await _ruleRepo.GetAllAsync(ct);
        return rules.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<BlockRuleDto>> GetActiveRulesAsync(CancellationToken ct = default)
    {
        var rules = await _ruleRepo.GetActiveRulesAsync(ct);
        return rules.Select(ToDto).ToList();
    }

    public async Task ToggleRuleAsync(Guid ruleId, bool enable, CancellationToken ct = default)
    {
        var rule = await _ruleRepo.GetByIdAsync(ruleId, ct)
            ?? throw new DomainException($"Block rule {ruleId} not found.");

        if (enable) rule.Activate();
        else rule.Deactivate();

        await _ruleRepo.UpdateAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        await RefreshCacheAsync(ct);
    }

    public async Task DeleteRuleAsync(Guid ruleId, CancellationToken ct = default)
    {
        var rule = await _ruleRepo.GetByIdAsync(ruleId, ct)
            ?? throw new DomainException($"Block rule {ruleId} not found.");

        await _ruleRepo.DeleteAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        await RefreshCacheAsync(ct);
    }

    public async Task SetTemporaryBlockAsync(
        Guid ruleId,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        var rule = await _ruleRepo.GetByIdAsync(ruleId, ct)
            ?? throw new DomainException($"Block rule {ruleId} not found.");

        rule.SetTemporary(expiresAt);
        await _ruleRepo.UpdateAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        await RefreshCacheAsync(ct);
    }

    /// <summary>
    /// Refreshes the in-memory cache from the DB.
    /// Called after every write operation so enforcement is immediately consistent.
    /// </summary>
    public async Task RefreshCacheAsync(CancellationToken ct = default)
    {
        var rules = await _ruleRepo.GetActiveRulesAsync(ct);
        var cached = rules
            .Where(r => r.Type == BlockRuleType.Application || r.Type == BlockRuleType.ExecutablePath)
            .Select(r => new CachedBlockRule(
                r.Id, r.Name, r.ProcessName, r.ExecutablePath,
                r.PackageFamilyName, r.IsAllowRule, r.Priority))
            .ToList();

        _cache.Refresh(cached);
    }

    private static BlockRuleDto ToDto(BlockRule r) => new(
        r.Id, r.Name, r.Description, r.Type, r.Status,
        r.ProcessName, r.ExecutablePath, r.Pattern,
        r.IsAllowRule, r.Priority, r.IsTemporary, r.ExpiresAt,
        r.CreatedAt, r.UpdatedAt);
}
