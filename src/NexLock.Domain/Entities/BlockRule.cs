using NexLock.Domain.Common;
using NexLock.Domain.Enums;
using NexLock.Domain.Exceptions;

namespace NexLock.Domain.Entities;

/// <summary>
/// A rule that blocks either an application or website/domain.
///
/// Design decisions:
/// - One entity covers both app and website rules to keep the data model simple.
///   The Type discriminator and nullable fields make intent explicit.
/// - ProcessName (for apps) and Pattern (for websites) are separate concerns.
/// - Priority allows ordering when multiple rules overlap (higher = evaluated first).
/// - IsTemporary + ExpiresAt supports timed blocks (focus session overrides, etc.)
/// </summary>
public sealed class BlockRule : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public BlockRuleType Type { get; private set; }
    public RuleStatus Status { get; private set; }
    public int Priority { get; private set; }

    // ---- Application blocking fields ----
    // Executable name (e.g. "chrome.exe") — for application rules
    public string? ProcessName { get; private set; }
    // Full path if the rule is path-specific (overrides ProcessName matching)
    public string? ExecutablePath { get; private set; }
    // Package family name for Microsoft Store apps (e.g. "Microsoft.XboxApp_8wekyb3d8bbwe")
    public string? PackageFamilyName { get; private set; }

    // ---- Website blocking fields ----
    // The pattern for website/domain/keyword/regex/wildcard rules
    public string? Pattern { get; private set; }
    // Whether the pattern matching is case-sensitive
    public bool IsCaseSensitive { get; private set; }

    // ---- Category ----
    public Guid? CategoryId { get; private set; }

    // ---- Temporary block support ----
    public bool IsTemporary { get; private set; }
    public DateTime? ExpiresAt { get; private set; }

    // ---- Whitelist flag ----
    // If true, this rule explicitly ALLOWS (whitelist) rather than blocks
    public bool IsAllowRule { get; private set; }

    private BlockRule() { }

    public static BlockRule CreateApplicationRule(
        string name,
        string processName,
        string? executablePath = null,
        string? packageFamilyName = null,
        string description = "",
        int priority = 0)
    {
        ValidateName(name);
        if (string.IsNullOrWhiteSpace(processName))
            throw new DomainException("Process name is required for application rules.");

        return new BlockRule
        {
            Name = name,
            Description = description,
            Type = BlockRuleType.Application,
            Status = RuleStatus.Active,
            Priority = priority,
            ProcessName = processName.ToLowerInvariant(),
            ExecutablePath = executablePath,
            PackageFamilyName = packageFamilyName,
            IsAllowRule = false
        };
    }

    public static BlockRule CreateWebsiteRule(
        string name,
        BlockRuleType ruleType,
        string pattern,
        bool isCaseSensitive = false,
        Guid? categoryId = null,
        string description = "",
        int priority = 0)
    {
        ValidateName(name);
        ValidateWebsiteRuleType(ruleType);
        if (string.IsNullOrWhiteSpace(pattern))
            throw new DomainException("Pattern is required for website rules.");

        return new BlockRule
        {
            Name = name,
            Description = description,
            Type = ruleType,
            Status = RuleStatus.Active,
            Priority = priority,
            Pattern = pattern,
            IsCaseSensitive = isCaseSensitive,
            CategoryId = categoryId,
            IsAllowRule = false
        };
    }

    public static BlockRule CreateAllowRule(
        string name,
        BlockRuleType ruleType,
        string pattern,
        string description = "",
        int priority = 100)
    {
        ValidateName(name);
        if (string.IsNullOrWhiteSpace(pattern))
            throw new DomainException("Pattern is required for allow rules.");

        return new BlockRule
        {
            Name = name,
            Description = description,
            Type = ruleType,
            Status = RuleStatus.Active,
            Priority = priority,
            Pattern = pattern,
            IsAllowRule = true
        };
    }

    public void Activate()
    {
        Status = RuleStatus.Active;
        MarkUpdated();
    }

    public void Deactivate()
    {
        Status = RuleStatus.Inactive;
        MarkUpdated();
    }

    public void SetTemporary(DateTime expiresAt)
    {
        if (expiresAt <= DateTime.UtcNow)
            throw new DomainException("Expiry must be in the future.");
        IsTemporary = true;
        ExpiresAt = expiresAt;
        MarkUpdated();
    }

    public void ClearTemporary()
    {
        IsTemporary = false;
        ExpiresAt = null;
        MarkUpdated();
    }

    public bool IsExpired() =>
        IsTemporary && ExpiresAt.HasValue && DateTime.UtcNow >= ExpiresAt.Value;

    public bool IsActiveNow() =>
        Status == RuleStatus.Active && !IsExpired();

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Rule name cannot be empty.");
        if (name.Length > 200)
            throw new DomainException("Rule name cannot exceed 200 characters.");
    }

    private static void ValidateWebsiteRuleType(BlockRuleType ruleType)
    {
        var websiteTypes = new[]
        {
            BlockRuleType.Website, BlockRuleType.Domain,
            BlockRuleType.Keyword, BlockRuleType.Wildcard,
            BlockRuleType.Regex, BlockRuleType.Category
        };

        if (!websiteTypes.Contains(ruleType))
            throw new DomainException($"Rule type '{ruleType}' is not valid for website rules.");
    }
}
