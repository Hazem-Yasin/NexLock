using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using MessagePack;
using NexLock.Application.Blocking;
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

    private static IpcResponse Ok(Guid requestId, byte[]? payload) =>
        new() { Success = true, RequestId = requestId, Payload = payload };

    private static IpcResponse Error(Guid requestId, string message) =>
        new() { Success = false, ErrorMessage = message, RequestId = requestId };
}
