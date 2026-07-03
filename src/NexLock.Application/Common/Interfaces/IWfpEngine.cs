namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// Abstracts the Windows Filtering Platform (WFP) engine.
///
/// WFP is the correct network-layer blocking mechanism for a Windows security product.
/// It operates in the kernel networking stack and cannot be bypassed by user-space code.
///
/// Scope for NexLock:
/// - Block outbound TCP/UDP connections to specific remote IPs or ports
/// - Block known DoH provider IPs when a blocked domain is queried via DoH
/// - Redirect DNS queries to our local sinkhole (port 53 redirect rule)
///
/// Privilege: WFP filter management requires admin rights. The Service runs as LocalSystem.
///
/// Implementation note:
/// WFP is called via P/Invoke against fwpuclnt.dll (Windows Filtering Platform User-Space API).
/// No driver signing is required — user-mode callers use the documented FwpmEngine* API family.
/// </summary>
public interface IWfpEngine
{
    /// <summary>
    /// Initializes the WFP session and opens the filter engine.
    /// Must be called before any other method.
    /// </summary>
    Task InitialiseAsync(CancellationToken ct = default);

    /// <summary>
    /// Adds a filter to block all outbound connections to a specific IPv4 or IPv6 address.
    /// Returns the GUID of the created filter (used for deletion).
    /// </summary>
    Task<Guid> BlockRemoteAddressAsync(
        string ipAddress,
        string filterName,
        CancellationToken ct = default);

    /// <summary>
    /// Adds a filter to redirect outbound DNS (UDP port 53) to 127.0.0.1:53.
    /// This ensures all DNS queries go through our sinkhole regardless of system DNS settings.
    /// </summary>
    Task SetupDnsRedirectAsync(CancellationToken ct = default);

    /// <summary>
    /// Removes a previously added filter by its GUID.
    /// </summary>
    Task RemoveFilterAsync(Guid filterId, CancellationToken ct = default);

    /// <summary>
    /// Removes all filters created by NexLock.
    /// Called on shutdown or when website blocking is disabled.
    /// </summary>
    Task RemoveAllNexLockFiltersAsync(CancellationToken ct = default);

    bool IsInitialised { get; }
}
