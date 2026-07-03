using System.IO.Pipes;
using MessagePack;
using NexLock.Shared.IPC;

namespace NexLock.UI.Infrastructure;

/// <summary>
/// Named pipe client — used by the UI to send commands to the Service.
///
/// Each method opens a fresh connection, sends one request, waits for response, closes.
/// This is correct for a low-frequency UI pattern (user clicks a button ~once per second max).
/// For high-frequency scenarios (real-time stats streaming) we'd use a persistent connection.
///
/// Thread safety: each call is independent. No shared state. Safe to call from any thread.
/// </summary>
public sealed class IpcClient
{
    private readonly string _pipeName;
    private readonly TimeSpan _timeout;

    public IpcClient(
        string pipeName = IpcConstants.PipeName,
        int timeoutMs = IpcConstants.ConnectionTimeoutMs)
    {
        _pipeName = pipeName;
        _timeout = TimeSpan.FromMilliseconds(timeoutMs);
    }

    public async Task<IpcResponse> SendAsync(
        IpcMessageType type,
        byte[]? payload = null,
        CancellationToken ct = default)
    {
        using var pipe = new NamedPipeClientStream(
            ".", _pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous);

        try
        {
            await pipe.ConnectAsync((int)_timeout.TotalMilliseconds, ct);
        }
        catch (TimeoutException)
        {
            return Failure("Service is not running or not responding.");
        }

        var message = new IpcMessage
        {
            Type = type,
            Payload = payload
        };

        await WriteMessageAsync(pipe, message, ct);
        return await ReadResponseAsync(pipe, ct)
               ?? Failure("No response from service.");
    }

    // ── Typed helpers ────────────────────────────────────────────────────────

    public Task<IpcResponse> PingAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.Ping, null, ct);

    public Task<IpcResponse> GetBlockRulesAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.GetBlockRules, null, ct);

    public Task<IpcResponse> AddBlockRuleAsync(
        AddAppBlockRuleIpcRequest request,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.AddBlockRule,
            MessagePackSerializer.Serialize(request), ct);

    public Task<IpcResponse> DeleteBlockRuleAsync(
        Guid ruleId,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.DeleteBlockRule,
            MessagePackSerializer.Serialize(ruleId), ct);

    public Task<IpcResponse> ToggleBlockRuleAsync(
        Guid ruleId,
        bool enable,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.ToggleBlockRule,
            MessagePackSerializer.Serialize(new ToggleRuleIpcRequest
            {
                RuleId = ruleId,
                Enable = enable
            }), ct);

    // ── Website blocking helpers ─────────────────────────────────────────────

    public Task<IpcResponse> GetWebsiteRulesAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.GetWebsiteRules, null, ct);

    public Task<IpcResponse> AddWebsiteRuleAsync(
        AddWebsiteRuleIpcRequest request,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.AddWebsiteRule,
            MessagePackSerializer.Serialize(request), ct);

    public Task<IpcResponse> DeleteWebsiteRuleAsync(
        Guid ruleId,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.DeleteWebsiteRule,
            MessagePackSerializer.Serialize(ruleId), ct);

    public Task<IpcResponse> ToggleWebsiteRuleAsync(
        Guid ruleId,
        bool enable,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.ToggleWebsiteRule,
            MessagePackSerializer.Serialize(new ToggleRuleIpcRequest
            {
                RuleId = ruleId,
                Enable = enable
            }), ct);

    // ── Schedule helpers ─────────────────────────────────────────────────────

    public Task<IpcResponse> GetSchedulesAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.GetSchedules, null, ct);

    public Task<IpcResponse> AddDailyScheduleAsync(
        AddDailyScheduleIpcRequest request,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.AddDailySchedule,
            MessagePackSerializer.Serialize(request), ct);

    public Task<IpcResponse> AddWeeklyScheduleAsync(
        AddWeeklyScheduleIpcRequest request,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.AddWeeklySchedule,
            MessagePackSerializer.Serialize(request), ct);

    public Task<IpcResponse> AddSpecificDateScheduleAsync(
        AddSpecificDateScheduleIpcRequest request,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.AddSpecificDateSchedule,
            MessagePackSerializer.Serialize(request), ct);

    public Task<IpcResponse> DeleteScheduleAsync(
        Guid scheduleId,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.DeleteSchedule,
            MessagePackSerializer.Serialize(scheduleId), ct);

    public Task<IpcResponse> ToggleScheduleAsync(
        Guid scheduleId,
        bool enable,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.ToggleSchedule,
            MessagePackSerializer.Serialize(new ToggleRuleIpcRequest
            {
                RuleId = scheduleId,
                Enable = enable
            }), ct);

    // ── Focus session helpers ────────────────────────────────────────────────

    public Task<IpcResponse> GetActiveFocusSessionAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.GetActiveFocusSession, null, ct);

    public Task<IpcResponse> StartFocusSessionAsync(
        StartFocusSessionIpcRequest request,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.StartFocusSession,
            MessagePackSerializer.Serialize(request), ct);

    public Task<IpcResponse> StopFocusSessionAsync(
        bool overrideUsed = false,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.StopFocusSession,
            MessagePackSerializer.Serialize(new StopFocusSessionIpcRequest
            {
                OverrideUsed = overrideUsed
            }), ct);

    // ── Dashboard + Event Log helpers ────────────────────────────────────────

    public Task<IpcResponse> GetDashboardStatsAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.GetDashboardStats, null, ct);

    public Task<IpcResponse> GetRecentEventsAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.GetRecentEvents, null, ct);

    public Task<IpcResponse> GetFilteredEventsAsync(
        GetFilteredEventsIpcRequest request,
        CancellationToken ct = default) =>
        SendAsync(IpcMessageType.GetFilteredEvents,
            MessagePackSerializer.Serialize(request), ct);

    public Task<IpcResponse> ExportEventsCsvAsync(CancellationToken ct = default) =>
        SendAsync(IpcMessageType.ExportEventsCsv, null, ct);

    // ── Wire protocol ────────────────────────────────────────────────────────

    private static async Task WriteMessageAsync(
        NamedPipeClientStream pipe, IpcMessage message, CancellationToken ct)
    {
        var payload = MessagePackSerializer.Serialize(message);
        var lengthPrefix = BitConverter.GetBytes(payload.Length);
        await pipe.WriteAsync(lengthPrefix.AsMemory(), ct);
        await pipe.WriteAsync(payload.AsMemory(), ct);
        await pipe.FlushAsync(ct);
    }

    private static async Task<IpcResponse?> ReadResponseAsync(
        NamedPipeClientStream pipe, CancellationToken ct)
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

        return MessagePackSerializer.Deserialize<IpcResponse>(payload);
    }

    private static IpcResponse Failure(string message) =>
        new() { Success = false, ErrorMessage = message };
}
