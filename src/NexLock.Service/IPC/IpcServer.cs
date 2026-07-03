using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using MessagePack;
using NexLock.Shared.IPC;

namespace NexLock.Service.IPC;

/// <summary>
/// Named Pipe IPC server.
///
/// Security design:
/// - The pipe has a DACL that only allows the current user (or Administrators) to connect.
/// - The Service validates each request before acting — the UI is untrusted.
/// - Messages are MessagePack-serialized for type safety and performance.
/// - Each client connection is handled in its own Task to prevent head-of-line blocking.
///
/// In M2+ this will dispatch messages to handler services (AddBlockRule, etc.).
/// For M1 it handles Ping and GetServiceStatus to prove the channel works.
/// </summary>
public sealed class IpcServer(ILogger<IpcServer> logger) : BackgroundService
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

                // Handle each client on a background task — don't await here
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
        // Create a pipe security descriptor: only current user and SYSTEM can connect
        var security = new PipeSecurity();

        // Allow the current user full control
        var currentUser = WindowsIdentity.GetCurrent().User;
        if (currentUser != null)
        {
            security.AddAccessRule(new PipeAccessRule(
                currentUser,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
        }

        // Allow SYSTEM (for service-to-service communication)
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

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
                // Read the incoming message
                var message = await ReadMessageAsync(pipe, ct);
                if (message == null) return;

                logger.LogDebug("IPC received: {Type} (RequestId={Id})", message.Type, message.RequestId);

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

    private static async Task<IpcMessage?> ReadMessageAsync(
        NamedPipeServerStream pipe,
        CancellationToken ct)
    {
        // 4-byte length prefix + payload
        var lengthBuffer = new byte[4];
        var bytesRead = await pipe.ReadAsync(lengthBuffer.AsMemory(), ct);
        if (bytesRead != 4) return null;

        var length = BitConverter.ToInt32(lengthBuffer, 0);
        if (length <= 0 || length > 1_048_576) return null;  // Reject > 1 MB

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
        NamedPipeServerStream pipe,
        IpcResponse response,
        CancellationToken ct)
    {
        var payload = MessagePackSerializer.Serialize(response);
        var lengthPrefix = BitConverter.GetBytes(payload.Length);

        await pipe.WriteAsync(lengthPrefix.AsMemory(), ct);
        await pipe.WriteAsync(payload.AsMemory(), ct);
        await pipe.FlushAsync(ct);
    }

    private Task<IpcResponse> DispatchAsync(IpcMessage message, CancellationToken ct)
    {
        return message.Type switch
        {
            IpcMessageType.Ping => Task.FromResult(new IpcResponse
            {
                Success = true,
                RequestId = message.RequestId,
                Payload = MessagePackSerializer.Serialize("Pong")
            }),
            IpcMessageType.GetServiceStatus => Task.FromResult(new IpcResponse
            {
                Success = true,
                RequestId = message.RequestId,
                Payload = MessagePackSerializer.Serialize("Running")
            }),
            _ => Task.FromResult(new IpcResponse
            {
                Success = false,
                ErrorMessage = $"Unknown message type: {message.Type}",
                RequestId = message.RequestId
            })
        };
    }
}
