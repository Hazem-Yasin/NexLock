using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Website;

/// <summary>
/// A minimal DNS sinkhole server.
///
/// Architecture:
/// - Listens on UDP 127.0.0.1:53 and TCP 127.0.0.1:53.
/// - For each incoming DNS query:
///     • If the queried hostname is in the blocked set → respond with 0.0.0.0 (REFUSED/NXDOMAIN)
///     • Otherwise → forward to upstream DNS (Cloudflare 1.1.1.1) and return the real answer
/// - The blocked domain set is updated atomically via UpdateBlockedDomains().
///
/// Privilege: binding to port 53 requires admin rights (privileged port < 1024).
///
/// DNS message format (RFC 1035):
/// - Header: 12 bytes
/// - Question: variable-length name + 2-byte QTYPE + 2-byte QCLASS
/// - Answer: name + TYPE + CLASS + TTL + RDLENGTH + RDATA
///
/// We implement only the minimum subset needed:
/// - Parse query: extract transaction ID + queried hostname
/// - Build block response: NXDOMAIN (RCODE=3) with 0.0.0.0 answer for A queries
/// - Forward non-blocked queries to upstream unchanged
/// </summary>
public sealed class DnsSinkhole(
    ILogger<DnsSinkhole> logger) : IDnsSinkhole, IAsyncDisposable
{
    private const string UpstreamDns = "1.1.1.1";   // Cloudflare — fast, privacy-respecting
    private const int    DnsPort     = 53;
    private const int    UdpMaxSize  = 512;          // RFC 1035 max UDP DNS message size

    private static readonly IPEndPoint ListenEndpoint =
        new(IPAddress.Loopback, DnsPort);

    private static readonly IPEndPoint UpstreamEndpoint =
        new(IPAddress.Parse(UpstreamDns), DnsPort);

    // Volatile reference swap — lock-free reads from DNS query thread
    private volatile HashSet<string> _blockedDomains = new(StringComparer.OrdinalIgnoreCase);

    private UdpClient?    _udpServer;
    private TcpListener?  _tcpListener;
    private CancellationTokenSource? _cts;

    public bool IsRunning => _cts != null && !_cts.IsCancellationRequested;

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (IsRunning)
        {
            logger.LogWarning("DNS sinkhole is already running.");
            return;
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        try
        {
            _udpServer = new UdpClient(ListenEndpoint);
            _tcpListener = new TcpListener(ListenEndpoint);
            _tcpListener.Start();
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to bind DNS sinkhole on {Endpoint}. " +
                "Ensure the Service is running as Administrator and no other process is using port 53.",
                ListenEndpoint);
            throw;
        }

        // Start UDP and TCP listeners concurrently
        _ = RunUdpLoopAsync(_cts.Token);
        _ = RunTcpLoopAsync(_cts.Token);

        logger.LogInformation("DNS sinkhole started on {Endpoint}", ListenEndpoint);
        await Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        _cts?.Cancel();
        _udpServer?.Close();
        _tcpListener?.Stop();
        _udpServer   = null;
        _tcpListener = null;

        logger.LogInformation("DNS sinkhole stopped.");
        await Task.CompletedTask;
    }

    public void UpdateBlockedDomains(IReadOnlySet<string> blockedDomains)
    {
        // Atomic reference swap — running query handlers see a consistent snapshot
        _blockedDomains = new HashSet<string>(blockedDomains, StringComparer.OrdinalIgnoreCase);
        logger.LogDebug("DNS sinkhole updated: {Count} blocked domains.", blockedDomains.Count);
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    // ── UDP Loop ─────────────────────────────────────────────────────────────

    private async Task RunUdpLoopAsync(CancellationToken ct)
    {
        if (_udpServer == null) return;

        logger.LogDebug("DNS sinkhole UDP loop started.");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await _udpServer.ReceiveAsync(ct);
                // Handle each query on a thread pool task — don't block the receive loop
                _ = HandleUdpQueryAsync(result.Buffer, result.RemoteEndPoint, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (SocketException ex) when (ct.IsCancellationRequested)
            {
                _ = ex; // Expected on shutdown
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "UDP DNS query error.");
            }
        }
    }

    private async Task HandleUdpQueryAsync(
        byte[] query, IPEndPoint remoteEndPoint, CancellationToken ct)
    {
        var blocked = _blockedDomains;  // volatile read

        try
        {
            var hostname = DnsParser.ExtractQueryHostname(query);
            byte[] response;

            if (hostname != null && IsBlocked(hostname, blocked))
            {
                logger.LogInformation("DNS blocked: {Host} (from {Remote})", hostname, remoteEndPoint);
                response = DnsParser.BuildBlockedResponse(query);
            }
            else
            {
                response = await ForwardUdpAsync(query, ct);
            }

            if (_udpServer != null)
                await _udpServer.SendAsync(response, response.Length, remoteEndPoint);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "UDP query handler error for {Remote}", remoteEndPoint);
        }
    }

    // ── TCP Loop ─────────────────────────────────────────────────────────────

    private async Task RunTcpLoopAsync(CancellationToken ct)
    {
        if (_tcpListener == null) return;

        logger.LogDebug("DNS sinkhole TCP loop started.");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await _tcpListener.AcceptTcpClientAsync(ct);
                _ = HandleTcpClientAsync(client, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "TCP DNS accept error.");
            }
        }
    }

    private async Task HandleTcpClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        using (var stream = client.GetStream())
        {
            try
            {
                // DNS over TCP: 2-byte length prefix + message
                var lengthBuf = new byte[2];
                await stream.ReadExactlyAsync(lengthBuf, ct);
                var msgLen = (lengthBuf[0] << 8) | lengthBuf[1];

                var query = new byte[msgLen];
                await stream.ReadExactlyAsync(query, ct);

                var blocked = _blockedDomains;
                var hostname = DnsParser.ExtractQueryHostname(query);
                byte[] response;

                if (hostname != null && IsBlocked(hostname, blocked))
                {
                    logger.LogInformation("[TCP] DNS blocked: {Host}", hostname);
                    response = DnsParser.BuildBlockedResponse(query);
                }
                else
                {
                    response = await ForwardTcpAsync(query, ct);
                }

                var respLen = new byte[] { (byte)(response.Length >> 8), (byte)(response.Length & 0xFF) };
                await stream.WriteAsync(respLen, ct);
                await stream.WriteAsync(response, ct);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "TCP DNS client error.");
            }
        }
    }

    // ── Upstream forwarding ───────────────────────────────────────────────────

    private static async Task<byte[]> ForwardUdpAsync(byte[] query, CancellationToken ct)
    {
        using var upstream = new UdpClient();
        await upstream.SendAsync(query, query.Length, UpstreamEndpoint);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(3));

        var result = await upstream.ReceiveAsync(cts.Token);
        return result.Buffer;
    }

    private static async Task<byte[]> ForwardTcpAsync(byte[] query, CancellationToken ct)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(UpstreamEndpoint, ct);
        using var stream = client.GetStream();

        var queryLen = new byte[] { (byte)(query.Length >> 8), (byte)(query.Length & 0xFF) };
        await stream.WriteAsync(queryLen, ct);
        await stream.WriteAsync(query, ct);

        var respLenBuf = new byte[2];
        await stream.ReadExactlyAsync(respLenBuf, ct);
        var respLen = (respLenBuf[0] << 8) | respLenBuf[1];

        var response = new byte[respLen];
        await stream.ReadExactlyAsync(response, ct);
        return response;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static bool IsBlocked(string hostname, HashSet<string> blocked)
    {
        // Check exact match + parent domains (e.g. "www.facebook.com" matches "facebook.com" rule)
        var parts = hostname.Split('.');
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var candidate = string.Join('.', parts[i..]);
            if (blocked.Contains(candidate)) return true;
        }
        return false;
    }
}
