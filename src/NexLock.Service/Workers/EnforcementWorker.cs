using NexLock.Application.Blocking;
using NexLock.Application.Common.Interfaces;
using NexLock.Application.Website;
using NexLock.Infrastructure.Windows;

namespace NexLock.Service.Workers;

/// <summary>
/// The main enforcement BackgroundService.
///
/// On startup:
/// 1. Loads all active block rules from DB into the in-memory cache.
/// 2. Starts the ETW process monitor (primary, kernel-level).
/// 3. Starts the polling fallback monitor (safety net).
///
/// On rule change (triggered by IPC handlers via BlockingService):
/// - BlockingService.RefreshCacheAsync() updates the cache atomically.
/// - No restart of monitors needed — they read the cache on every event.
///
/// Design: ETW and polling are separate concerns. If ETW fails to start
/// (e.g. insufficient privileges in a test environment), we fall back
/// gracefully to polling-only mode with a warning.
/// </summary>
public sealed class EnforcementWorker(
    ILogger<EnforcementWorker> logger,
    EtwProcessMonitor etwMonitor,
    PollingProcessMonitor pollingMonitor,
    BlockingService blockingService,
    WebsiteBlockingService websiteBlockingService,
    IDnsSinkhole dnsSinkhole,
    IWfpEngine wfpEngine) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("NexLock enforcement worker starting.");

        // Load active block rules into cache before starting monitors
        await blockingService.RefreshCacheAsync(stoppingToken);
        logger.LogInformation("Application block rule cache loaded.");

        // Initialise website blocking layers
        await InitialiseWebsiteBlockingAsync(stoppingToken);

        // Start ETW monitor (primary — requires admin / LocalSystem)
        var etwStarted = TryStartEtw(stoppingToken);

        if (!etwStarted)
        {
            logger.LogWarning(
                "ETW process monitor could not start. " +
                "Enforcement will use polling-only mode (less responsive). " +
                "Run the service as LocalSystem or Administrator to enable ETW.");
        }

        // Start polling fallback on a dedicated task (runs forever until cancellation)
        var pollingTask = pollingMonitor.RunAsync(stoppingToken);

        // Heartbeat loop — refreshes cache every 60 seconds for any DB changes
        // not triggered via IPC (e.g. direct DB edits during development)
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                await blockingService.RefreshCacheAsync(stoppingToken);
                logger.LogDebug("Cache refreshed (heartbeat).");
            }
            catch (OperationCanceledException)
            {
                break;
            }
#pragma warning disable CA1031
            catch (Exception ex)
#pragma warning restore CA1031
            {
                logger.LogError(ex, "Heartbeat error.");
            }
        }

        await pollingTask;
        logger.LogInformation("Enforcement worker stopped.");
    }

    private async Task InitialiseWebsiteBlockingAsync(CancellationToken ct)
    {
        // 1. Load website rules into in-memory engine + hosts file + DNS sinkhole
        try
        {
            await websiteBlockingService.RefreshAllLayersAsync(ct);
            logger.LogInformation("Website blocking layers initialised.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to initialise website blocking layers.");
        }

        // 2. Start DNS sinkhole
        try
        {
            await dnsSinkhole.StartAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "DNS sinkhole failed to start (requires admin + port 53 free). " +
                "Website blocking will rely on hosts file only.");
        }

        // 3. Initialise WFP
        try
        {
            await wfpEngine.InitialiseAsync(ct);
            await wfpEngine.SetupDnsRedirectAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "WFP engine failed to initialise. Network-level blocking disabled.");
        }
    }

    private bool TryStartEtw(CancellationToken ct)
    {
        try
        {
            etwMonitor.Start(ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ETW monitor failed to start.");
            return false;
        }
    }
}
