namespace NexLock.Domain.Common;

/// <summary>
/// Base class for all domain entities.
/// Provides identity and domain event infrastructure.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; protected set; } = DateTime.UtcNow;

    protected void MarkUpdated() => UpdatedAt = DateTime.UtcNow;
}
