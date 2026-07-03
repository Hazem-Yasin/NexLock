using NexLock.Application.Common.Interfaces;
using NexLock.Domain.Entities;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;
using NexLock.Domain.Interfaces;

namespace NexLock.Application.Website;

// ── DTOs ─────────────────────────────────────────────────────────────────────

/// <summary>
/// Request to add a website block rule via IPC.
/// </summary>
public sealed record AddWebsiteRuleRequest(
    string Name,
    BlockRuleType RuleType,
    string Pattern,
    bool IsCaseSensitive = false,
    Guid? CategoryId = null,
    string Description = "",
    int Priority = 0,
    bool IsAllowRule = false);

/// <summary>
/// Lightweight read model for website rule display in UI.
/// </summary>
public sealed record WebsiteRuleDto(
    Guid Id,
    string Name,
    string Description,
    BlockRuleType Type,
    RuleStatus Status,
    string Pattern,
    bool IsAllowRule,
    int Priority,
    DateTime CreatedAt);

// ── Service ────────────────────────────────────────────────────────────────

/// <summary>
/// Orchestrates website blocking across the three enforcement layers:
///   1. WebsiteRuleEngine (in-memory evaluation for DNS sinkhole)
///   2. HostsFileManager (OS-level domain blocking)
///   3. DnsSinkhole (blocked domain set)
///
/// Design:
/// - After any rule change, all three layers are refreshed atomically.
/// - The DB is the source of truth; in-memory caches are derived state.
/// - Category-based blocking is expanded to domain lists at refresh time.
/// </summary>
public sealed class WebsiteBlockingService
{
    private readonly IBlockRuleRepository _ruleRepo;
    private readonly IWebsiteRuleEngine _ruleEngine;
    private readonly IHostsFileManager _hostsManager;
    private readonly IDnsSinkhole _dnsSinkhole;

    public WebsiteBlockingService(
        IBlockRuleRepository ruleRepo,
        IWebsiteRuleEngine ruleEngine,
        IHostsFileManager hostsManager,
        IDnsSinkhole dnsSinkhole)
    {
        _ruleRepo     = ruleRepo;
        _ruleEngine   = ruleEngine;
        _hostsManager = hostsManager;
        _dnsSinkhole  = dnsSinkhole;
    }

    // ── Queries ────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<WebsiteRuleDto>> GetAllRulesAsync(
        CancellationToken ct = default)
    {
        var rules = await _ruleRepo.GetByTypeAsync(BlockRuleType.Domain, ct);
        var websiteRules = await _ruleRepo.GetByTypeAsync(BlockRuleType.Website, ct);
        var keywordRules = await _ruleRepo.GetByTypeAsync(BlockRuleType.Keyword, ct);
        var wildcardRules = await _ruleRepo.GetByTypeAsync(BlockRuleType.Wildcard, ct);
        var regexRules = await _ruleRepo.GetByTypeAsync(BlockRuleType.Regex, ct);

        return rules
            .Concat(websiteRules)
            .Concat(keywordRules)
            .Concat(wildcardRules)
            .Concat(regexRules)
            .Select(ToDto)
            .OrderByDescending(r => r.Priority)
            .ToList();
    }

    public async Task<WebsiteBlockDecision> EvaluateAsync(
        string urlOrHost,
        CancellationToken ct = default)
    {
        _ = ct;  // Engine is synchronous — CT kept for interface consistency
        return await Task.FromResult(_ruleEngine.Evaluate(urlOrHost));
    }

    // ── Commands ───────────────────────────────────────────────────────────

    public async Task<WebsiteRuleDto> AddRuleAsync(
        AddWebsiteRuleRequest request,
        CancellationToken ct = default)
    {
        BlockRule rule = request.IsAllowRule
            ? BlockRule.CreateAllowRule(
                request.Name, request.RuleType, request.Pattern,
                request.Description, request.Priority)
            : BlockRule.CreateWebsiteRule(
                request.Name, request.RuleType, request.Pattern,
                request.IsCaseSensitive, request.CategoryId,
                request.Description, request.Priority);

        await _ruleRepo.AddAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        await RefreshAllLayersAsync(ct);

        return ToDto(rule);
    }

    public async Task ToggleRuleAsync(Guid ruleId, bool enable, CancellationToken ct = default)
    {
        var rule = await _ruleRepo.GetByIdAsync(ruleId, ct)
            ?? throw new DomainException($"Website rule {ruleId} not found.");

        if (enable) rule.Activate();
        else rule.Deactivate();

        await _ruleRepo.UpdateAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        await RefreshAllLayersAsync(ct);
    }

    public async Task DeleteRuleAsync(Guid ruleId, CancellationToken ct = default)
    {
        var rule = await _ruleRepo.GetByIdAsync(ruleId, ct)
            ?? throw new DomainException($"Website rule {ruleId} not found.");

        await _ruleRepo.DeleteAsync(rule, ct);
        await _ruleRepo.SaveChangesAsync(ct);
        await RefreshAllLayersAsync(ct);
    }

    /// <summary>
    /// Refreshes all three enforcement layers from the DB.
    /// Called on startup and after every rule change.
    /// </summary>
    public async Task RefreshAllLayersAsync(CancellationToken ct = default)
    {
        // Load all active website-type rules
        var websiteTypes = new[]
        {
            BlockRuleType.Domain, BlockRuleType.Website, BlockRuleType.Keyword,
            BlockRuleType.Wildcard, BlockRuleType.Regex, BlockRuleType.Category
        };

        var allRules = new List<BlockRule>();
        foreach (var type in websiteTypes)
            allRules.AddRange(await _ruleRepo.GetByTypeAsync(type, ct));

        // 1. Refresh the in-memory rule engine
        var cached = allRules.Select(r => new CachedWebsiteRule(
            r.Id, r.Name, r.Type, r.Pattern ?? string.Empty,
            r.IsCaseSensitive, r.IsAllowRule, r.Priority, r.CategoryId)).ToList();
        _ruleEngine.Refresh(cached);

        // 2. Extract domain-type rules for hosts file and DNS sinkhole
        var domainRules = allRules
            .Where(r => r.Type == BlockRuleType.Domain && !r.IsAllowRule && r.IsActiveNow())
            .ToList();

        var hostsEntries = domainRules
            .Where(r => !string.IsNullOrWhiteSpace(r.Pattern))
            .SelectMany(r =>
            {
                var domain = r.Pattern!.ToLowerInvariant().Trim();
                return new[]
                {
                    new HostsEntry("0.0.0.0", domain, $"NexLock: {r.Name}"),
                    new HostsEntry("0.0.0.0", $"www.{domain}", $"NexLock: {r.Name}")
                };
            })
            .DistinctBy(e => e.Hostname)
            .ToList();

        // 3. Update hosts file (best-effort — may fail if running without admin)
        try
        {
            await _hostsManager.RebuildFromRulesAsync(hostsEntries, ct);
        }
        catch (Exception)
        {
            // Non-fatal — DNS sinkhole and rule engine remain active
        }

        // 4. Update DNS sinkhole blocked domain set
        var blockedDomains = domainRules
            .Where(r => !string.IsNullOrWhiteSpace(r.Pattern))
            .Select(r => r.Pattern!.ToLowerInvariant().Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _dnsSinkhole.UpdateBlockedDomains(blockedDomains);
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private static WebsiteRuleDto ToDto(BlockRule r) => new(
        r.Id, r.Name, r.Description, r.Type, r.Status,
        r.Pattern ?? string.Empty, r.IsAllowRule, r.Priority, r.CreatedAt);
}
