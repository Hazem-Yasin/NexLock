using System.Diagnostics;
using Microsoft.Extensions.Logging;
using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Windows;

/// <summary>
/// Polling-based fallback process monitor.
///
/// Runs every 250ms, scans all running processes, kills any that match the blocklist.
/// This ensures:
/// 1. Processes started before the ETW session was attached are caught.
/// 2. Any ETW delivery gaps are covered.
/// 3. Processes that restart rapidly are re-blocked.
///
/// Performance:
/// - Process.GetProcesses() is O(n processes on machine) — typically ~100-300 processes.
/// - At 250ms interval: ~4 scans/second. Each scan takes ~5-20ms on typical hardware.
/// - CPU overhead: < 0.5% on idle, negligible vs. the ETW primary path.
/// - We skip PIDs we already killed this scan cycle to avoid double-log spam.
///
/// The polling monitor is the DEFENSE IN DEPTH layer; ETW is the primary.
/// </summary>
public sealed class PollingProcessMonitor(
    IBlockRuleCache cache,
    ProcessTerminationService terminator,
    IBlockEventWriter eventWriter,
    ILogger<PollingProcessMonitor> logger)
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromMilliseconds(250);

    // Track PIDs we just killed to avoid duplicate log entries within a scan window
    private readonly HashSet<int> _recentlyKilled = new(capacity: 16);
    private DateTime _lastCleanup = DateTime.UtcNow;

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Polling process monitor started (interval: {Interval}ms)",
            ScanInterval.TotalMilliseconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(ScanInterval, stoppingToken);

            try
            {
                ScanOnce();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during process scan");
            }

            // Clean up the recently-killed set every 5 seconds so long-lived processes
            // can be re-evaluated if they restart
            if (DateTime.UtcNow - _lastCleanup > TimeSpan.FromSeconds(5))
            {
                _recentlyKilled.Clear();
                _lastCleanup = DateTime.UtcNow;
            }
        }

        logger.LogInformation("Polling process monitor stopped.");
    }

    private void ScanOnce()
    {
        if (cache.Count == 0) return;

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to enumerate processes");
            return;
        }

        foreach (var proc in processes)
        {
            try
            {
                if (_recentlyKilled.Contains(proc.Id)) continue;

                var processName = proc.ProcessName.ToLowerInvariant() + ".exe";
                string? exePath = null;

                try { exePath = proc.MainModule?.FileName; }
                catch { /* Access denied for some system processes — skip path check */ }

                var decision = cache.Evaluate(processName, exePath);
                if (!decision.ShouldBlock) continue;

                logger.LogInformation(
                    "[Poll] Blocking process: {Name} (PID {Pid}) — rule '{Rule}'",
                    processName, proc.Id, decision.MatchedRuleName);

                if (terminator.Terminate(proc.Id, processName))
                {
                    _recentlyKilled.Add(proc.Id);

                    _ = eventWriter.WriteApplicationBlockedAsync(
                        processName,
                        exePath ?? string.Empty,
                        decision.MatchedRuleId,
                        proc.Id);
                }
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Error checking PID {Pid}", proc.Id);
            }
            finally
            {
                proc.Dispose();
            }
        }
    }
}
