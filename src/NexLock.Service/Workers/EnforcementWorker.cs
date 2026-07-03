using NexLock.Application.Blocking;
using NexLock.Application.Common.Interfaces;
using NexLock.Application.Scheduling;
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
/// 4. Initialises website blocking (hosts file, DNS sinkhole, WFP).
///
/// Every 60 seconds (heartbeat):
/// - Refreshes the block rule cache (catches any out-of-band DB edits).
/// - Evaluates active schedules and applies/removes enforcement accordingly.
/// - Auto-completes any focus sessions that have expired.
///
/// Design: ETW and polling are separate concerns. If ETW fails to start
/// (e.g. insufficient privileges in a test environment), we fall back
/// gracefully to polling-only mode with a warning.
/// </summary>
public sealed class EnforcementWorker(
    ILogger<EnforcementWorker> logger,
    IServiceScopeFactory scopeFactory,
    EtwProcessMonitor etwMonitor,
    PollingProcessMonitor pollingMonitor,
    IDnsSinkhole dnsSinkhole,
    IWfpEngine wfpEngine) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("NexLock enforcement worker starting.");

        // Initial cache load and website blocking setup
        using (var scope = scopeFactory.CreateScope())
        {
            var blockingSvc = scope.ServiceProvider.GetRequiredService<BlockingService>();
            await blockingSvc.RefreshCacheAsync(stoppingToken);
            logger.LogInformation("Application block rule cache loaded.");

            var websiteSvc = scope.ServiceProvider.GetRequiredService<WebsiteBlockingService>();
            await InitialiseWebsiteBlockingAsync(websiteSvc, stoppingToken);
        }

        // Start ETW monitor (primary — requires admin / LocalSystem)
        if (!TryStartEtw(stoppingToken))
        {
            logger.LogWarning(
                "ETW process monitor could not start. " +
                "Enforcement will use polling-only mode (less responsive). " +
                "Run the service as LocalSystem or Administrator to enable ETW.");
        }

        // Polling fallback runs until cancellation
        var pollingTask = pollingMonitor.RunAsync(stoppingToken);

        // Heartbeat: 60-second evaluation loop
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                await RunHeartbeatAsync(stoppingToken);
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

    // ── Heartbeat ────────────────────────────────────────────────────────────

    private async Task RunHeartbeatAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();

        // 1. Refresh app block rule cache
        var blockingSvc = scope.ServiceProvider.GetRequiredService<BlockingService>();
        await blockingSvc.RefreshCacheAsync(ct);

        // 2. Evaluate schedules — log what's currently active
        var scheduleSvc = scope.ServiceProvider.GetRequiredService<ScheduleService>();
        var activeSchedules = await scheduleSvc.GetActiveNowAsync(ct);
        if (activeSchedules.Count > 0)
        {
            logger.LogDebug(
                "Active schedules: {Names}",
                string.Join(", ", activeSchedules.Select(s => s.Name)));
        }

        // 3. Auto-complete expired focus sessions
        var focusSvc = scope.ServiceProvider.GetRequiredService<FocusSessionService>();
        var completed = await focusSvc.CompleteExpiredSessionAsync(ct);
        if (completed)
            logger.LogInformation("Focus session completed automatically (timer expired).");

        logger.LogDebug("Heartbeat complete. Active schedules: {Count}.", activeSchedules.Count);
    }

    // ── Website blocking initialisation ──────────────────────────────────────

    private async Task InitialiseWebsiteBlockingAsync(
        WebsiteBlockingService websiteSvc,
        CancellationToken ct)
    {
        try
        {
            await websiteSvc.RefreshAllLayersAsync(ct);
            logger.LogInformation("Website blocking layers initialised.");
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Failed to initialise website blocking layers.");
        }

        try
        {
            await dnsSinkhole.StartAsync(ct);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex,
                "DNS sinkhole failed to start (requires admin + port 53 free). " +
                "Website blocking will rely on hosts file only.");
        }

        try
        {
            await wfpEngine.InitialiseAsync(ct);
            await wfpEngine.SetupDnsRedirectAsync(ct);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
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
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex, "ETW monitor failed to start.");
            return false;
        }
    }
}
