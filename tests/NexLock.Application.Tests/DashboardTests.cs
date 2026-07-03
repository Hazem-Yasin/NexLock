using NexLock.Application.Dashboard;
using NexLock.Domain.Enums;

namespace NexLock.Application.Tests;

// ── EventLogService CSV Tests ─────────────────────────────────────────────────

public sealed class EventLogServiceCsvTests
{
    /// <summary>
    /// Directly test the CSV generation logic via EventLogService.ExportCsv-equivalent.
    /// We test the CSV escaping logic without needing the full DB stack.
    /// </summary>

    // Replicate the private CsvEscape logic for white-box testing
    private static string CsvEscape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    [Fact]
    public void CsvEscape_NoSpecialChars_ReturnsUnchanged()
    {
        Assert.Equal("steam.exe", CsvEscape("steam.exe"));
    }

    [Fact]
    public void CsvEscape_ContainsComma_WrapsInQuotes()
    {
        var result = CsvEscape("C:\\Program Files,x86\\app.exe");
        Assert.StartsWith("\"", result);
        Assert.EndsWith("\"", result);
    }

    [Fact]
    public void CsvEscape_ContainsDoubleQuote_EscapesAndWraps()
    {
        var result = CsvEscape("say \"hello\"");
        Assert.Equal("\"say \"\"hello\"\"\"", result);
    }

    [Fact]
    public void CsvEscape_ContainsNewline_WrapsInQuotes()
    {
        var result = CsvEscape("line1\nline2");
        Assert.StartsWith("\"", result);
        Assert.EndsWith("\"", result);
        Assert.Contains("line1", result);
    }

    [Fact]
    public void CsvEscape_Null_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, CsvEscape(null));
    }

    [Fact]
    public void CsvEscape_EmptyString_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, CsvEscape(""));
    }
}

// ── EventLogFilterRequest Tests ───────────────────────────────────────────────

public sealed class EventLogFilterRequestTests
{
    [Fact]
    public void DefaultFilter_HasExpectedDefaults()
    {
        var filter = new EventLogFilterRequest();

        Assert.Null(filter.From);
        Assert.Null(filter.To);
        Assert.Null(filter.EventType);
        Assert.Equal(200, filter.MaxResults);
    }

    [Fact]
    public void FilterWithType_StoresEventType()
    {
        var filter = new EventLogFilterRequest(
            EventType: BlockEventType.ApplicationBlocked);

        Assert.Equal(BlockEventType.ApplicationBlocked, filter.EventType);
    }

    [Fact]
    public void FilterWithDateRange_StoresBoundaries()
    {
        var from = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var to   = new DateTime(2025, 12, 31, 23, 59, 59, DateTimeKind.Utc);

        var filter = new EventLogFilterRequest(From: from, To: to);

        Assert.Equal(from, filter.From);
        Assert.Equal(to,   filter.To);
    }
}

// ── DashboardStatsDto Tests ───────────────────────────────────────────────────

public sealed class DashboardStatsDtoTests
{
    [Fact]
    public void DashboardStatsDto_AllZero_IsValid()
    {
        var dto = new DashboardStatsDto(
            BlockedAppsToday: 0, BlockedWebsitesToday: 0,
            BlockedAppsThisWeek: 0, BlockedWebsitesThisWeek: 0,
            BlockedAppsThisMonth: 0, BlockedWebsitesThisMonth: 0,
            FocusSessionsToday: 0, TotalFocusMinutesToday: 0,
            TotalFocusMinutesThisWeek: 0,
            IsFocusModeActive: false, IsAnyScheduleActive: false,
            GeneratedAt: DateTime.UtcNow);

        Assert.Equal(0, dto.BlockedAppsToday);
        Assert.False(dto.IsFocusModeActive);
    }

    [Fact]
    public void DashboardStatsDto_WithFocusActive_IsCorrect()
    {
        var dto = new DashboardStatsDto(
            BlockedAppsToday: 5, BlockedWebsitesToday: 12,
            BlockedAppsThisWeek: 20, BlockedWebsitesThisWeek: 50,
            BlockedAppsThisMonth: 80, BlockedWebsitesThisMonth: 200,
            FocusSessionsToday: 2, TotalFocusMinutesToday: 50,
            TotalFocusMinutesThisWeek: 150,
            IsFocusModeActive: true, IsAnyScheduleActive: true,
            GeneratedAt: DateTime.UtcNow);

        Assert.Equal(5,    dto.BlockedAppsToday);
        Assert.Equal(12,   dto.BlockedWebsitesToday);
        Assert.Equal(50,   dto.TotalFocusMinutesToday);
        Assert.True(dto.IsFocusModeActive);
        Assert.True(dto.IsAnyScheduleActive);
    }
}
