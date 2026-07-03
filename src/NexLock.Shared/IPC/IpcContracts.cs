using MessagePack;

namespace NexLock.Shared.IPC;

/// <summary>
/// Named pipe name — secured with a Windows ACL in the Service.
/// Must match exactly between client and server.
/// </summary>
public static class IpcConstants
{
    public const string PipeName = "NexLock.Service.IPC";
    public const int MaxConnections = 4;
    public const int ConnectionTimeoutMs = 5000;
}

/// <summary>
/// Discriminated union of all IPC message types.
/// MessagePack serialisation is used for efficient, typed, versioned transport.
/// </summary>
[MessagePackObject]
public sealed class IpcMessage
{
    [Key(0)] public IpcMessageType Type { get; set; }
    [Key(1)] public byte[]? Payload { get; set; }
    [Key(2)] public Guid RequestId { get; set; } = Guid.NewGuid();
    [Key(3)] public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

[MessagePackObject]
public sealed class IpcResponse
{
    [Key(0)] public bool Success { get; set; }
    [Key(1)] public string? ErrorMessage { get; set; }
    [Key(2)] public byte[]? Payload { get; set; }
    [Key(3)] public Guid RequestId { get; set; }
}

public enum IpcMessageType
{
    // Auth
    Ping = 0,
    GetServiceStatus = 1,

    // Application block rules
    GetBlockRules   = 10,
    AddBlockRule    = 11,
    UpdateBlockRule = 12,
    DeleteBlockRule = 13,
    ToggleBlockRule = 14,

    // Focus Mode
    StartFocusSession     = 20,
    StopFocusSession      = 21,
    GetActiveFocusSession = 22,

    // Events (legacy stub — superseded by GetRecentEvents = 71)
    GetRecentEventsLegacy = 30,

    // Schedules
    GetSchedules            = 40,
    AddDailySchedule        = 41,
    AddWeeklySchedule       = 42,
    AddSpecificDateSchedule = 43,
    DeleteSchedule          = 44,
    ToggleSchedule          = 45,

    // Settings
    GetSettings   = 50,
    UpdateSettings = 51,

    // Website blocking
    GetWebsiteRules   = 60,
    AddWebsiteRule    = 61,
    DeleteWebsiteRule = 62,
    ToggleWebsiteRule = 63,
    EvaluateUrl       = 64,

    // Dashboard & Logging
    GetDashboardStats = 70,
    GetRecentEvents   = 71,  // replaces GetRecentEventsLegacy (30)
    GetFilteredEvents = 72,
    ExportEventsCsv   = 73,
}
