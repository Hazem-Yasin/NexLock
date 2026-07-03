using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NexLock.Application.Common.Interfaces;
using NexLock.Domain.Entities;
using NexLock.Domain.Interfaces;

namespace NexLock.Infrastructure.Persistence;

/// <summary>
/// EF Core-backed implementation of IBlockEventWriter.
///
/// Uses a dedicated DI scope per write to avoid threading issues with DbContext.
/// After each successful write, fires a fire-and-forget toast notification.
///
/// Design: notifications are optional — a toast failure must never prevent
/// the event from being persisted or affect enforcement.
/// </summary>
public sealed class BlockEventWriter(
    IServiceScopeFactory scopeFactory,
    INotificationService notifications,
    ILogger<BlockEventWriter> logger) : IBlockEventWriter
{
    public async Task WriteApplicationBlockedAsync(
        string processName,
        string executablePath,
        Guid? ruleId,
        int pid,
        CancellationToken ct = default)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IBlockEventRepository>();

            var ev = BlockEvent.ForApplicationBlock(processName, executablePath, ruleId);
            await repo.AddAsync(ev, ct);
            await repo.SaveChangesAsync(ct);

            // Best-effort toast (fire-and-forget — no await)
            notifications.ShowApplicationBlocked(processName);
        }
        catch (Exception ex)
        {
            // Logging failure must never affect enforcement
            logger.LogError(ex,
                "Failed to write ApplicationBlocked event for {Name} PID {Pid}",
                processName, pid);
        }
    }

    public async Task WriteWebsiteBlockedAsync(
        string url,
        string matchedPattern,
        Guid? ruleId,
        CancellationToken ct = default)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IBlockEventRepository>();

            var ev = BlockEvent.ForWebsiteBlock(url, matchedPattern, ruleId);
            await repo.AddAsync(ev, ct);
            await repo.SaveChangesAsync(ct);

            // Extract domain for the notification
            var domain = TryExtractDomain(url) ?? url;
            notifications.ShowWebsiteBlocked(domain);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to write WebsiteBlocked event for {Url}", url);
        }
    }

    private static string? TryExtractDomain(string url)
    {
        try { return new Uri(url).Host; }
        catch { return null; }
    }
}
