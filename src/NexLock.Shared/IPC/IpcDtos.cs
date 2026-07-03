using MessagePack;

namespace NexLock.Shared.IPC;

/// <summary>
/// IPC request/response DTOs — shared between Service and UI.
/// All types must be annotated with [MessagePackObject] for serialisation.
/// </summary>

[MessagePackObject]
public sealed class AddAppBlockRuleIpcRequest
{
    [Key(0)] public string Name { get; set; } = string.Empty;
    [Key(1)] public string ProcessName { get; set; } = string.Empty;
    [Key(2)] public string? ExecutablePath { get; set; }
    [Key(3)] public string? PackageFamilyName { get; set; }
    [Key(4)] public string? Description { get; set; }
    [Key(5)] public int Priority { get; set; }
}

[MessagePackObject]
public sealed class ToggleRuleIpcRequest
{
    [Key(0)] public Guid RuleId { get; set; }
    [Key(1)] public bool Enable { get; set; }
}

[MessagePackObject]
public sealed class BlockRuleIpcDto
{
    [Key(0)]  public Guid Id { get; set; }
    [Key(1)]  public string Name { get; set; } = string.Empty;
    [Key(2)]  public string Description { get; set; } = string.Empty;
    [Key(3)]  public int Type { get; set; }     // maps to BlockRuleType enum
    [Key(4)]  public int Status { get; set; }   // maps to RuleStatus enum
    [Key(5)]  public string? ProcessName { get; set; }
    [Key(6)]  public string? ExecutablePath { get; set; }
    [Key(7)]  public string? Pattern { get; set; }
    [Key(8)]  public bool IsAllowRule { get; set; }
    [Key(9)]  public int Priority { get; set; }
    [Key(10)] public bool IsTemporary { get; set; }
    [Key(11)] public DateTime? ExpiresAt { get; set; }
    [Key(12)] public DateTime CreatedAt { get; set; }
    [Key(13)] public DateTime UpdatedAt { get; set; }
}
