using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using MessagePack;
using NexLock.Application.Blocking;
using NexLock.Application.Dashboard;
using NexLock.Application.Scheduling;
using NexLock.Application.Website;
using NexLock.Domain.Enums;
using NexLock.Shared.IPC;

namespace NexLock.Service.IPC;

/// <summary>
/// Named Pipe IPC server — receives commands from the UI process.
///
/// Security:
/// - Pipe ACL: only current user + SYSTEM may connect.
/// - All payloads are deserialized with MessagePack (typed, not arbitrary JSON).
/// - Handler registry dispatches by IpcMessageType — no reflection-based dispatch.
///
/// Each client connection is handled on its own Task.
/// The server creates a new pipe instance after each connection (NamedPipeServerStreamAcl).
/// </summary>
public sealed class IpcServer(
    ILogger<IpcServer> logger,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("IPC server starting on pipe: {PipeName}", IpcConstants.PipeName);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pipe = CreateSecurePipeServer();
                await pipe.WaitForConnectionAsync(stoppingToken);
                _ = HandleClientAsync(pipe, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
#pragma warning disable CA1031
            catch (Exception ex)
#pragma warning restore CA1031
            {
                logger.LogError(ex, "IPC server error. Restarting listener.");
                await Task.Delay(1000, stoppingToken);
            }
        }

        logger.LogInformation("IPC server stopped.");
    }

    private static NamedPipeServerStream CreateSecurePipeServer()
    {
        var security = new PipeSecurity();

        var currentUser = WindowsIdentity.GetCurrent().User;
        if (currentUser != null)
        {
            security.AddAccessRule(new PipeAccessRule(
                currentUser, PipeAccessRights.FullControl, AccessControlType.Allow));
        }

        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            pipeName: IpcConstants.PipeName,
            direction: PipeDirection.InOut,
            maxNumberOfServerInstances: IpcConstants.MaxConnections,
            transmissionMode: PipeTransmissionMode.Message,
            options: PipeOptions.Asynchronous,
            inBufferSize: 65536,
            outBufferSize: 65536,
            pipeSecurity: security);
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using (pipe)
        {
            try
            {
                var message = await ReadMessageAsync(pipe, ct);
                if (message == null) return;

                logger.LogDebug(
                    "IPC received: {Type} (RequestId={Id})", message.Type, message.RequestId);

                var response = await DispatchAsync(message, ct);
                await WriteResponseAsync(pipe, response, ct);
            }
#pragma warning disable CA1031
            catch (Exception ex)
#pragma warning restore CA1031
            {
                logger.LogWarning(ex, "Error handling IPC client.");
            }
        }
    }

    private async Task<IpcResponse> DispatchAsync(IpcMessage message, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();

        return message.Type switch
        {
            IpcMessageType.Ping => Ok(message.RequestId,
                MessagePackSerializer.Serialize("Pong")),

            IpcMessageType.GetServiceStatus => Ok(message.RequestId,
                MessagePackSerializer.Serialize("Running")),

            IpcMessageType.GetBlockRules => await HandleGetBlockRulesAsync(
                scope, message, ct),

            IpcMessageType.AddBlockRule => await HandleAddBlockRuleAsync(
                scope, message, ct),

            IpcMessageType.DeleteBlockRule => await HandleDeleteBlockRuleAsync(
                scope, message, ct),

            IpcMessageType.ToggleBlockRule => await HandleToggleBlockRuleAsync(
                scope, message, ct),

            IpcMessageType.GetWebsiteRules => await HandleGetWebsiteRulesAsync(
                scope, message, ct),

            IpcMessageType.AddWebsiteRule => await HandleAddWebsiteRuleAsync(
                scope, message, ct),

            IpcMessageType.DeleteWebsiteRule => await HandleDeleteWebsiteRuleAsync(
                scope, message, ct),

            IpcMessageType.ToggleWebsiteRule => await HandleToggleWebsiteRuleAsync(
                scope, message, ct),

            IpcMessageType.GetSchedules => await HandleGetSchedulesAsync(
                scope, message, ct),

            IpcMessageType.AddDailySchedule => await HandleAddDailyScheduleAsync(
                scope, message, ct),

            IpcMessageType.AddWeeklySchedule => await HandleAddWeeklyScheduleAsync(
                scope, message, ct),

            IpcMessageType.AddSpecificDateSchedule => await HandleAddSpecificDateScheduleAsync(
                scope, message, ct),

            IpcMessageType.DeleteSchedule => await HandleDeleteScheduleAsync(
                scope, message, ct),

            IpcMessageType.ToggleSchedule => await HandleToggleScheduleAsync(
                scope, message, ct),

            IpcMessageType.StartFocusSession => await HandleStartFocusSessionAsync(
                scope, message, ct),

            IpcMessageType.StopFocusSession => await HandleStopFocusSessionAsync(
                scope, message, ct),

            IpcMessageType.GetActiveFocusSession => await HandleGetActiveFocusSessionAsync(
                scope, message, ct),

            IpcMessageType.GetDashboardStats => await HandleGetDashboardStatsAsync(
                scope, message, ct),

            IpcMessageType.GetRecentEvents => await HandleGetRecentEventsAsync(
                scope, message, ct),

            IpcMessageType.GetFilteredEvents => await HandleGetFilteredEventsAsync(
                scope, message, ct),

            IpcMessageType.ExportEventsCsv => await HandleExportEventsCsvAsync(
                scope, message, ct),

            _ => Error(message.RequestId, $"Unhandled message type: {message.Type}")
        };
    }

    // ── Handlers ──────────────────────────────────────────────────────────────

    private static async Task<IpcResponse> HandleGetBlockRulesAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        var svc = scope.ServiceProvider.GetRequiredService<BlockingService>();
        var rules = await svc.GetAllRulesAsync(ct);
        return Ok(msg.RequestId, MessagePackSerializer.Serialize(rules));
    }

    private static async Task<IpcResponse> HandleAddBlockRuleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null)
            return Error(msg.RequestId, "Missing payload");

        try
        {
            var request = MessagePackSerializer.Deserialize<AddAppBlockRuleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<BlockingService>();

            var dto = await svc.AddApplicationRuleAsync(new AddAppBlockRuleRequest(
                request.Name, request.ProcessName, request.ExecutablePath,
                request.PackageFamilyName, request.Description ?? "", request.Priority), ct);

            return Ok(msg.RequestId, MessagePackSerializer.Serialize(dto.Id));
        }
        catch (Exception ex)
        {
            return Error(msg.RequestId, ex.Message);
        }
    }

    private static async Task<IpcResponse> HandleDeleteBlockRuleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null)
            return Error(msg.RequestId, "Missing payload");

        try
        {
            var ruleId = MessagePackSerializer.Deserialize<Guid>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<BlockingService>();
            await svc.DeleteRuleAsync(ruleId, ct);
            return Ok(msg.RequestId, null);
        }
        catch (Exception ex)
        {
            return Error(msg.RequestId, ex.Message);
        }
    }

    private static async Task<IpcResponse> HandleToggleBlockRuleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null)
            return Error(msg.RequestId, "Missing payload");

        try
        {
            var req = MessagePackSerializer.Deserialize<ToggleRuleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<BlockingService>();
            await svc.ToggleRuleAsync(req.RuleId, req.Enable, ct);
            return Ok(msg.RequestId, null);
        }
        catch (Exception ex)
        {
            return Error(msg.RequestId, ex.Message);
        }
    }

    // ── Wire protocol ────────────────────────────────────────────────────────

    private static async Task<IpcMessage?> ReadMessageAsync(
        NamedPipeServerStream pipe, CancellationToken ct)
    {
        var lengthBuffer = new byte[4];
        var bytesRead = await pipe.ReadAsync(lengthBuffer.AsMemory(), ct);
        if (bytesRead != 4) return null;

        var length = BitConverter.ToInt32(lengthBuffer, 0);
        if (length <= 0 || length > 1_048_576) return null;

        var payload = new byte[length];
        bytesRead = 0;
        while (bytesRead < length)
        {
            var chunk = await pipe.ReadAsync(payload.AsMemory(bytesRead), ct);
            if (chunk == 0) return null;
            bytesRead += chunk;
        }

        return MessagePackSerializer.Deserialize<IpcMessage>(payload);
    }

    private static async Task WriteResponseAsync(
        NamedPipeServerStream pipe, IpcResponse response, CancellationToken ct)
    {
        var payload = MessagePackSerializer.Serialize(response);
        var lengthPrefix = BitConverter.GetBytes(payload.Length);
        await pipe.WriteAsync(lengthPrefix.AsMemory(), ct);
        await pipe.WriteAsync(payload.AsMemory(), ct);
        await pipe.FlushAsync(ct);
    }

    // ── Website handlers ─────────────────────────────────────────────────────

    private static async Task<IpcResponse> HandleGetWebsiteRulesAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        var svc = scope.ServiceProvider.GetRequiredService<WebsiteBlockingService>();
        var rules = await svc.GetAllRulesAsync(ct);
        var dtos = rules.Select(r => new WebsiteRuleIpcDto
        {
            Id = r.Id, Name = r.Name, Description = r.Description,
            Type = (int)r.Type, Status = (int)r.Status,
            Pattern = r.Pattern, IsAllowRule = r.IsAllowRule,
            Priority = r.Priority, CreatedAt = r.CreatedAt
        }).ToList();
        return Ok(msg.RequestId, MessagePackSerializer.Serialize(dtos));
    }

    private static async Task<IpcResponse> HandleAddWebsiteRuleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<AddWebsiteRuleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<WebsiteBlockingService>();
            var dto = await svc.AddRuleAsync(new AddWebsiteRuleRequest(
                req.Name, (BlockRuleType)req.RuleType, req.Pattern,
                req.IsCaseSensitive, req.CategoryId,
                req.Description ?? string.Empty, req.Priority, req.IsAllowRule), ct);
            return Ok(msg.RequestId, MessagePackSerializer.Serialize(dto.Id));
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleDeleteWebsiteRuleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var ruleId = MessagePackSerializer.Deserialize<Guid>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<WebsiteBlockingService>();
            await svc.DeleteRuleAsync(ruleId, ct);
            return Ok(msg.RequestId, null);
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleToggleWebsiteRuleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<ToggleRuleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<WebsiteBlockingService>();
            await svc.ToggleRuleAsync(req.RuleId, req.Enable, ct);
            return Ok(msg.RequestId, null);
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    // ── Schedule handlers ─────────────────────────────────────────────────────

    private static async Task<IpcResponse> HandleGetSchedulesAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        var svc = scope.ServiceProvider.GetRequiredService<ScheduleService>();
        var schedules = await svc.GetAllAsync(ct);
        var dtos = schedules.Select(s => new ScheduleIpcDto
        {
            Id = s.Id, Name = s.Name, Description = s.Description,
            Type = s.Type, IsEnabled = s.IsEnabled,
            StartTime = s.StartTime, EndTime = s.EndTime,
            ActiveDays = s.ActiveDays,
            SpecificDate = s.SpecificDate,
            AbsoluteStart = s.AbsoluteStart, AbsoluteEnd = s.AbsoluteEnd,
            DurationMinutes = s.DurationMinutes,
            IsCurrentlyActive = s.IsCurrentlyActive,
            CreatedAt = s.CreatedAt, UpdatedAt = s.UpdatedAt
        }).ToList();
        return Ok(msg.RequestId, MessagePackSerializer.Serialize(dtos));
    }

    private static async Task<IpcResponse> HandleAddDailyScheduleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<AddDailyScheduleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<ScheduleService>();
            var dto = await svc.CreateDailyAsync(new CreateDailyScheduleRequest(
                req.Name, req.StartTime, req.EndTime,
                (DayOfWeekFlags)req.ActiveDays, req.Description), ct);
            return Ok(msg.RequestId, MessagePackSerializer.Serialize(dto.Id));
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleAddWeeklyScheduleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<AddWeeklyScheduleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<ScheduleService>();
            var dto = await svc.CreateWeeklyAsync(new CreateWeeklyScheduleRequest(
                req.Name, req.StartTime, req.EndTime,
                (DayOfWeekFlags)req.ActiveDays, req.Description), ct);
            return Ok(msg.RequestId, MessagePackSerializer.Serialize(dto.Id));
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleAddSpecificDateScheduleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<AddSpecificDateScheduleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<ScheduleService>();
            var dto = await svc.CreateSpecificDateAsync(new CreateSpecificDateScheduleRequest(
                req.Name, req.Date, req.StartTime, req.EndTime, req.Description), ct);
            return Ok(msg.RequestId, MessagePackSerializer.Serialize(dto.Id));
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleDeleteScheduleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var id = MessagePackSerializer.Deserialize<Guid>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<ScheduleService>();
            await svc.DeleteAsync(id, ct);
            return Ok(msg.RequestId, null);
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleToggleScheduleAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<ToggleRuleIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<ScheduleService>();
            await svc.ToggleAsync(req.RuleId, req.Enable, ct);
            return Ok(msg.RequestId, null);
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    // ── Focus session handlers ────────────────────────────────────────────────

    private static async Task<IpcResponse> HandleStartFocusSessionAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<StartFocusSessionIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<FocusSessionService>();
            var dto = await svc.StartSessionAsync(
                new StartFocusSessionRequest(req.Name, req.DurationMinutes), ct);
            return Ok(msg.RequestId, MessagePackSerializer.Serialize(ToFocusDto(dto)));
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleStopFocusSessionAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<StopFocusSessionIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<FocusSessionService>();
            await svc.StopSessionAsync(req.OverrideUsed, ct);
            return Ok(msg.RequestId, null);
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleGetActiveFocusSessionAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        var svc = scope.ServiceProvider.GetRequiredService<FocusSessionService>();
        var dto = await svc.GetActiveSessionAsync(ct);
        if (dto == null) return Ok(msg.RequestId, null);
        return Ok(msg.RequestId, MessagePackSerializer.Serialize(ToFocusDto(dto)));
    }

    private static FocusSessionIpcDto ToFocusDto(FocusSessionDto s) => new()
    {
        Id = s.Id, Name = s.Name, State = s.State,
        PlannedStartTime = s.PlannedStartTime, PlannedEndTime = s.PlannedEndTime,
        PlannedDurationMinutes = s.PlannedDurationMinutes,
        RemainingSeconds = (long)s.RemainingTime.TotalSeconds,
        IsExpired = s.IsExpired, ActualEndTime = s.ActualEndTime,
        OverrideUsed = s.OverrideUsed, CreatedAt = s.CreatedAt
    };

    // ── Dashboard + Event Log handlers ───────────────────────────────────────

    private static async Task<IpcResponse> HandleGetDashboardStatsAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        var svc = scope.ServiceProvider.GetRequiredService<DashboardService>();
        var stats = await svc.GetStatsAsync(ct);
        var dto = new DashboardStatsIpcDto
        {
            BlockedAppsToday          = stats.BlockedAppsToday,
            BlockedWebsitesToday      = stats.BlockedWebsitesToday,
            BlockedAppsThisWeek       = stats.BlockedAppsThisWeek,
            BlockedWebsitesThisWeek   = stats.BlockedWebsitesThisWeek,
            BlockedAppsThisMonth      = stats.BlockedAppsThisMonth,
            BlockedWebsitesThisMonth  = stats.BlockedWebsitesThisMonth,
            FocusSessionsToday        = stats.FocusSessionsToday,
            TotalFocusMinutesToday    = stats.TotalFocusMinutesToday,
            TotalFocusMinutesThisWeek = stats.TotalFocusMinutesThisWeek,
            IsFocusModeActive         = stats.IsFocusModeActive,
            IsAnyScheduleActive       = stats.IsAnyScheduleActive,
            GeneratedAt               = stats.GeneratedAt
        };
        return Ok(msg.RequestId, MessagePackSerializer.Serialize(dto));
    }

    private static async Task<IpcResponse> HandleGetRecentEventsAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        var svc = scope.ServiceProvider.GetRequiredService<DashboardService>();
        var events = await svc.GetRecentEventsAsync(50, ct);
        var dtos = events.Select(ToEventDto).ToList();
        return Ok(msg.RequestId, MessagePackSerializer.Serialize(dtos));
    }

    private static async Task<IpcResponse> HandleGetFilteredEventsAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        if (msg.Payload == null) return Error(msg.RequestId, "Missing payload");
        try
        {
            var req = MessagePackSerializer.Deserialize<GetFilteredEventsIpcRequest>(msg.Payload);
            var svc = scope.ServiceProvider.GetRequiredService<EventLogService>();
            var filter = new EventLogFilterRequest(
                req.From, req.To,
                req.EventType.HasValue ? (BlockEventType)req.EventType.Value : null,
                req.MaxResults);
            var events = await svc.GetFilteredAsync(filter, ct);
            var dtos = events.Select(ToEventDto).ToList();
            return Ok(msg.RequestId, MessagePackSerializer.Serialize(dtos));
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static async Task<IpcResponse> HandleExportEventsCsvAsync(
        IServiceScope scope, IpcMessage msg, CancellationToken ct)
    {
        try
        {
            var svc = scope.ServiceProvider.GetRequiredService<EventLogService>();
            var filter = new EventLogFilterRequest(MaxResults: 5000);
            var csv = await svc.ExportCsvAsync(filter, ct);
            return Ok(msg.RequestId, MessagePackSerializer.Serialize(csv));
        }
        catch (Exception ex) { return Error(msg.RequestId, ex.Message); }
    }

    private static RecentEventIpcDto ToEventDto(RecentEventDto e) => new()
    {
        Id = e.Id, EventType = e.EventType, OccurredAt = e.OccurredAt,
        ProcessName = e.ProcessName, ExecutablePath = e.ExecutablePath,
        Url = e.Url, MatchedPattern = e.MatchedPattern,
        TriggeringRuleId = e.TriggeringRuleId
    };

    private static IpcResponse Ok(Guid requestId, byte[]? payload) =>
        new() { Success = true, RequestId = requestId, Payload = payload };

    private static IpcResponse Error(Guid requestId, string message) =>
        new() { Success = false, ErrorMessage = message, RequestId = requestId };
}
