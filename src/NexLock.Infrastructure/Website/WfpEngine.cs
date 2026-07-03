using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Website;

/// <summary>
/// WFP-based network filter engine.
///
/// What this does:
/// 1. Opens a WFP session on service startup (FwpmEngineOpen0)
/// 2. Creates a NexLock sublayer to group all our filters
/// 3. Adds per-IP block filters for each blocked domain's resolved IPs
/// 4. Removes all NexLock filters on shutdown (FwpmSubLayerDeleteByKey0)
///
/// What this does NOT do (by design in M3):
/// - Deep packet inspection (would require kernel driver)
/// - HTTPS interception (requires MITM CA)
/// - Port 443 blocking by domain name (requires SNI inspection)
///
/// Port 443 blocking for DoH providers (Cloudflare 1.1.1.1, Google 8.8.8.8):
/// We add explicit IP block filters for the well-known DoH providers when DNS
/// blocking is enabled. This forces the OS to use our sinkhole for DNS.
/// Users can still use port 443 to the general internet.
///
/// Thread safety:
/// - All WFP calls must be made from the same thread that opened the session (or use transactions).
/// - We use a dedicated semaphore to serialize WFP API calls.
/// </summary>
public sealed class WfpEngine(ILogger<WfpEngine> logger) : IWfpEngine, IDisposable
{
    // Our sublayer GUID — stable across runs so we can clean up after a crash
    private static readonly Guid NexLockSublayerGuid =
        new("a1b2c3d4-e5f6-7890-abcd-ef1234567890");

    private IntPtr _engineHandle = IntPtr.Zero;
    private readonly SemaphoreSlim _lock = new(1, 1);

    // Track our filter IDs so we can remove them individually
    private readonly Dictionary<Guid, ulong> _filterIds = new();

    public bool IsInitialised => _engineHandle != IntPtr.Zero;

    public async Task InitialiseAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (IsInitialised) return;

            var session = new WfpNative.FWPM_SESSION0
            {
                sessionKey   = Guid.NewGuid(),
                displayData  = new WfpNative.FWPM_DISPLAY_DATA0 { name = "NexLock" },
                flags        = 0,
                txnWaitTimeoutInMSec = 5000
            };

            var result = WfpNative.FwpmEngineOpen0(
                null, WfpNative.RPC_C_AUTHN_WINNT, IntPtr.Zero,
                ref session, out _engineHandle);

            ThrowIfFailed(result, "FwpmEngineOpen0");

            // Create our sublayer (if it doesn't already exist)
            EnsureSublayer();

            logger.LogInformation("WFP engine initialised.");
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<Guid> BlockRemoteAddressAsync(
        string ipAddress, string filterName, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            EnsureInitialised();

            if (!IPAddress.TryParse(ipAddress, out var ip))
                throw new ArgumentException($"Invalid IP address: {ipAddress}");

            var filterId = AddIpBlockFilter(ip, filterName);
            var filterGuid = Guid.NewGuid();
            _filterIds[filterGuid] = filterId;

            logger.LogInformation("WFP: blocked remote address {IP} ({Filter})", ipAddress, filterName);
            return filterGuid;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SetupDnsRedirectAsync(CancellationToken ct = default)
    {
        // WFP-based DNS redirect requires a callout driver (kernel-mode).
        // In M3 we instead block known DoH IPs and rely on the DNS sinkhole + hosts file.
        // Full port-redirect via WFP ALE layer is deferred to M7 (Advanced DNS filtering).
        await Task.CompletedTask;
        logger.LogInformation(
            "WFP DNS redirect: blocking known DoH provider IPs to force use of sinkhole.");

        // Block Cloudflare DoH IPs (1.1.1.1, 1.0.0.1)
        // Block Google DNS IPs (8.8.8.8, 8.8.4.4)
        // These are blocked on port 443 to force non-DoH DNS resolution through our sinkhole
        var dohBlockList = new[]
        {
            ("1.1.1.1",   "Block Cloudflare DoH"),
            ("1.0.0.1",   "Block Cloudflare DoH (secondary)"),
            ("8.8.8.8",   "Block Google DNS DoH"),
            ("8.8.4.4",   "Block Google DNS DoH (secondary)"),
            ("9.9.9.9",   "Block Quad9 DoH"),
        };

        foreach (var (ip, name) in dohBlockList)
        {
            try
            {
                await BlockRemoteAddressAsync(ip, name, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not block DoH IP {IP}", ip);
            }
        }
    }

    public async Task RemoveFilterAsync(Guid filterId, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            EnsureInitialised();

            if (!_filterIds.TryGetValue(filterId, out var wfpId))
                return;

            var result = WfpNative.FwpmFilterDeleteById0(_engineHandle, wfpId);
            if (result == WfpNative.ERROR_SUCCESS)
                _filterIds.Remove(filterId);
            else
                logger.LogWarning("FwpmFilterDeleteById0 failed for filter {Id}: 0x{Result:X}", filterId, result);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RemoveAllNexLockFiltersAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (!IsInitialised) return;

            // Deleting the sublayer removes all filters within it atomically
            var key = NexLockSublayerGuid;
            var result = WfpNative.FwpmSubLayerDeleteByKey0(_engineHandle, ref key);

            if (result == WfpNative.ERROR_SUCCESS)
            {
                _filterIds.Clear();
                logger.LogInformation("All NexLock WFP filters removed.");
            }
            else
            {
                logger.LogWarning("FwpmSubLayerDeleteByKey0 failed: 0x{Result:X}", result);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        if (_engineHandle != IntPtr.Zero)
        {
            WfpNative.FwpmEngineClose0(_engineHandle);
            _engineHandle = IntPtr.Zero;
        }
        _lock.Dispose();
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private void EnsureSublayer()
    {
        var sublayer = new WfpNative.FWPM_SUBLAYER0
        {
            subLayerKey = NexLockSublayerGuid,
            displayData = new WfpNative.FWPM_DISPLAY_DATA0
            {
                name        = "NexLock",
                description = "NexLock website blocking filters"
            },
            weight = 0x8000  // Mid-range priority
        };

        var result = WfpNative.FwpmSubLayerAdd0(_engineHandle, ref sublayer, IntPtr.Zero);

        // FWP_E_ALREADY_EXISTS (0x80320009) is fine — we created it in a previous run
        if (result != WfpNative.ERROR_SUCCESS && result != 0x80320009)
            logger.LogWarning("FwpmSubLayerAdd0 returned 0x{Result:X}", result);
    }

    private ulong AddIpBlockFilter(IPAddress ip, string filterName)
    {
        // We support IPv4 only in M3. IPv6 requires a different layer and condition type.
        if (ip.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new NotSupportedException(
                $"IPv6 blocking not yet implemented (IP: {ip}). Deferred to M7.");
        }

        var ipBytes = ip.GetAddressBytes();
        var ipUint32 = (uint)((ipBytes[0] << 24) | (ipBytes[1] << 16) | (ipBytes[2] << 8) | ipBytes[3]);

        var condition = new WfpNative.FWPM_FILTER_CONDITION0
        {
            fieldKey   = WfpNative.FWPM_CONDITION_IP_REMOTE_ADDRESS,
            matchType  = WfpNative.FWP_MATCH_EQUAL,
            conditionValue = new WfpNative.FWP_CONDITION_VALUE0
            {
                type     = WfpNative.FWP_UINT32,
                uint32Val = ipUint32
            }
        };

        // Marshal condition to unmanaged memory
        var conditionPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WfpNative.FWPM_FILTER_CONDITION0>());
        try
        {
            Marshal.StructureToPtr(condition, conditionPtr, false);

            var filter = new WfpNative.FWPM_FILTER0
            {
                filterKey  = Guid.NewGuid(),
                displayData = new WfpNative.FWPM_DISPLAY_DATA0 { name = filterName },
                layerKey   = WfpNative.FWPM_LAYER_ALE_AUTH_CONNECT_V4,
                subLayerKey = NexLockSublayerGuid,
                weight     = new WfpNative.FWP_VALUE0 { type = WfpNative.FWP_UINT8, value = 15 },
                numFilterConditions = 1,
                filterCondition = conditionPtr,
                action = new WfpNative.FWPM_ACTION0 { type = WfpNative.FWP_ACTION_BLOCK }
            };

            var result = WfpNative.FwpmFilterAdd0(_engineHandle, ref filter, IntPtr.Zero, out var filterId);
            ThrowIfFailed(result, "FwpmFilterAdd0");
            return filterId;
        }
        finally
        {
            Marshal.FreeHGlobal(conditionPtr);
        }
    }

    private void EnsureInitialised()
    {
        if (!IsInitialised)
            throw new InvalidOperationException(
                "WFP engine is not initialised. Call InitialiseAsync() first.");
    }

    private static void ThrowIfFailed(uint result, string operation)
    {
        if (result != WfpNative.ERROR_SUCCESS)
            throw new InvalidOperationException(
                $"WFP {operation} failed with error code 0x{result:X8}");
    }
}
