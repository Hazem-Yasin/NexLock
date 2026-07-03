using NexLock.Domain.Interfaces;

namespace NexLock.Service.Workers;

/// <summary>
/// The main enforcement worker.
///
/// Responsibilities in M1:
/// - Periodic health check and log heartbeat
///
/// In M2 this will add:
/// - ETW process monitoring
/// - Process termination on blocklist match
/// - Polling fallback
///
/// Design: Each major concern gets its own BackgroundService worker
/// so they can fail/restart independently without taking down the service.
/// </summary>
public sealed class EnforcementWorker(
    ILogger<EnforcementWorker> logger,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("NexLock enforcement worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PerformHeartbeatAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
#pragma warning disable CA1031 // Do not catch general exception types
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // Log and continue — the enforcement worker must never crash
                logger.LogError(ex, "Error in enforcement worker. Continuing after backoff.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }

            await Task.Delay(HeartbeatInterval, stoppingToken);
        }

        logger.LogInformation("NexLock enforcement worker stopped.");
    }

    private async Task PerformHeartbeatAsync(CancellationToken ct)
    {
        // In M2: load active rules from DB and refresh the in-memory enforcement cache
        using var scope = scopeFactory.CreateScope();
        var ruleRepo = scope.ServiceProvider.GetRequiredService<IBlockRuleRepository>();

        var activeRules = await ruleRepo.GetActiveRulesAsync(ct);
        logger.LogDebug("Heartbeat: {Count} active block rules loaded.", activeRules.Count);
    }
}
