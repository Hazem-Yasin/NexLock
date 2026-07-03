namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// Abstracts the local DNS sinkhole server.
///
/// The sinkhole listens on 127.0.0.1:53 and intercepts DNS queries.
/// Blocked domains are answered with 0.0.0.0; all others are forwarded upstream.
///
/// Design:
/// - The sinkhole is started/stopped by the EnforcementWorker.
/// - Windows DNS Client is configured to use 127.0.0.1 as its resolver via the registry.
/// - We intercept UDP (DNS/53) and TCP (DNS/53). DoH (port 443) is handled by WFP rules.
/// </summary>
public interface IDnsSinkhole
{
    /// <summary>
    /// Starts the DNS sinkhole on 127.0.0.1:53.
    /// Requires the DNS Client service to be redirected to 127.0.0.1 (done by infrastructure).
    /// </summary>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>
    /// Stops the DNS sinkhole and restores the original upstream DNS.
    /// </summary>
    Task StopAsync(CancellationToken ct = default);

    /// <summary>
    /// Updates the blocked domain list in the sinkhole.
    /// Thread-safe — can be called while the sinkhole is running.
    /// </summary>
    void UpdateBlockedDomains(IReadOnlySet<string> blockedDomains);

    bool IsRunning { get; }
}
