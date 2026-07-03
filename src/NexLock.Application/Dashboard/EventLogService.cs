using System.Text;
using NexLock.Domain.Enums;
using NexLock.Domain.Interfaces;

namespace NexLock.Application.Dashboard;

// ── DTOs ──────────────────────────────────────────────────────────────────────

public sealed record EventLogFilterRequest(
    DateTime? From = null,
    DateTime? To = null,
    BlockEventType? EventType = null,
    int MaxResults = 200);

// ── Service ───────────────────────────────────────────────────────────────────

/// <summary>
/// Reads and exports the block event log.
///
/// Design:
/// - Filtering is applied at the DB layer (via repository) not in memory.
/// - CSV export is done in the Application layer (pure logic, no infrastructure).
///   The resulting string is returned to the IPC caller which writes the file.
/// - No pagination yet — MaxResults caps queries at 200 rows by default.
///   Pagination will be added in M6 if the log grows large.
/// </summary>
public sealed class EventLogService(IBlockEventRepository eventRepo)
{
    public async Task<IReadOnlyList<RecentEventDto>> GetFilteredAsync(
        EventLogFilterRequest filter,
        CancellationToken ct = default)
    {
        IReadOnlyList<Domain.Entities.BlockEvent> events;

        if (filter.EventType.HasValue)
        {
            events = await eventRepo.GetByTypeAsync(filter.EventType.Value, ct);
        }
        else if (filter.From.HasValue || filter.To.HasValue)
        {
            var from = filter.From ?? DateTime.UtcNow.AddDays(-30);
            var to   = filter.To   ?? DateTime.UtcNow;
            events   = await eventRepo.GetByDateRangeAsync(from, to, ct);
        }
        else
        {
            events = await eventRepo.GetRecentAsync(filter.MaxResults, ct);
        }

        return events
            .Take(filter.MaxResults)
            .Select(e => new RecentEventDto(
                e.Id, (int)e.EventType, e.OccurredAt,
                e.ProcessName, e.ExecutablePath,
                e.Url, e.MatchedPattern,
                e.TriggeringRuleId))
            .ToList();
    }

    /// <summary>
    /// Exports the filtered event log as RFC 4180-compliant CSV.
    /// Returns a UTF-8 string that the caller can write to disk.
    /// </summary>
    public async Task<string> ExportCsvAsync(
        EventLogFilterRequest filter,
        CancellationToken ct = default)
    {
        var events = await GetFilteredAsync(filter, ct);

        var sb = new StringBuilder();
        sb.AppendLine("Id,EventType,OccurredAt,ProcessName,ExecutablePath,Url,MatchedPattern,TriggeringRuleId");

        foreach (var e in events)
        {
            sb.AppendLine(string.Join(',',
                CsvEscape(e.Id.ToString()),
                CsvEscape(((BlockEventType)e.EventType).ToString()),
                CsvEscape(e.OccurredAt.ToString("o")),
                CsvEscape(e.ProcessName),
                CsvEscape(e.ExecutablePath),
                CsvEscape(e.Url),
                CsvEscape(e.MatchedPattern),
                CsvEscape(e.TriggeringRuleId?.ToString())));
        }

        return sb.ToString();
    }

    private static string CsvEscape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        // RFC 4180: if field contains comma, quote, or newline — wrap in quotes and escape inner quotes
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }
}
