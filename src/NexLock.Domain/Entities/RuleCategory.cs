using NexLock.Domain.Common;
using NexLock.Domain.Exceptions;

namespace NexLock.Domain.Entities;

/// <summary>
/// Groups related block rules under a named category (e.g. "Social Media", "Gaming").
///
/// Design decisions:
/// - Built-in categories are seeded by Infrastructure on first run.
/// - IsSystem = true means user cannot delete it (but can disable it).
/// - Color is stored as a hex string for UI theming (optional).
/// </summary>
public sealed class RuleCategory : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string? IconName { get; private set; }
    public string? ColorHex { get; private set; }

    // System categories (Social Media, Gaming, etc.) cannot be deleted
    public bool IsSystem { get; private set; }
    public bool IsEnabled { get; private set; }

    private RuleCategory() { }

    public static RuleCategory Create(
        string name,
        string description = "",
        string? iconName = null,
        string? colorHex = null,
        bool isSystem = false)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Category name cannot be empty.");
        if (name.Length > 100)
            throw new DomainException("Category name cannot exceed 100 characters.");

        return new RuleCategory
        {
            Name = name,
            Description = description,
            IconName = iconName,
            ColorHex = colorHex,
            IsSystem = isSystem,
            IsEnabled = true
        };
    }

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

    public void UpdateDetails(string name, string description, string? iconName, string? colorHex)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Category name cannot be empty.");

        Name = name;
        Description = description;
        IconName = iconName;
        ColorHex = colorHex;
        MarkUpdated();
    }
}
