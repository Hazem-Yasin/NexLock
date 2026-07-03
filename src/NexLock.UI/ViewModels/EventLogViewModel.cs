using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MessagePack;
using Microsoft.Win32;
using NexLock.Shared.IPC;
using NexLock.UI.Infrastructure;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for the Event Log page.
///
/// Supports:
/// - "All" view — most recent 200 events
/// - Filter by event type
/// - Filter by date range (from/to as "yyyy-MM-dd" strings)
/// - CSV export — triggers a SaveFileDialog then writes the returned string
/// </summary>
public sealed partial class EventLogViewModel : ObservableObject
{
    private readonly IpcClient _ipc;

    [ObservableProperty]
    private ObservableCollection<EventLogItemVm> _events = [];

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    // ── Filter fields ─────────────────────────────────────────────────────────

    // -1 = All, 0 = AppBlocked, 1 = WebsiteBlocked, 2 = FocusStarted, etc.
    [ObservableProperty]
    private int _selectedEventType = -1;

    [ObservableProperty]
    private string _filterFrom = string.Empty;

    [ObservableProperty]
    private string _filterTo = string.Empty;

    public IReadOnlyList<EventTypeFilterItem> EventTypeFilters { get; } =
    [
        new(-1, "All Events"),
        new(0,  "Application Blocked"),
        new(1,  "Website Blocked"),
        new(2,  "Focus Session Started"),
        new(3,  "Focus Session Ended"),
        new(4,  "Schedule Activated"),
        new(5,  "Schedule Deactivated"),
        new(7,  "Unauthorized Access")
    ];

    public EventLogViewModel(IpcClient ipc)
    {
        _ipc = ipc;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        await ApplyFilterAsync();
    }

    [RelayCommand]
    private async Task ApplyFilterAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            IpcResponse response;

            if (SelectedEventType >= 0 ||
                !string.IsNullOrWhiteSpace(FilterFrom) ||
                !string.IsNullOrWhiteSpace(FilterTo))
            {
                DateTime? from = null;
                DateTime? to   = null;
                if (!string.IsNullOrWhiteSpace(FilterFrom) &&
                    DateOnly.TryParseExact(FilterFrom, "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var fd))
                    from = fd.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

                if (!string.IsNullOrWhiteSpace(FilterTo) &&
                    DateOnly.TryParseExact(FilterTo, "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var td))
                    to = td.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Local).ToUniversalTime();

                response = await _ipc.GetFilteredEventsAsync(
                    new GetFilteredEventsIpcRequest
                    {
                        From = from, To = to,
                        EventType = SelectedEventType >= 0 ? SelectedEventType : null,
                        MaxResults = 200
                    });
            }
            else
            {
                response = await _ipc.GetRecentEventsAsync();
            }

            if (!response.Success || response.Payload == null)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to load events.";
                return;
            }

            var dtos = MessagePackSerializer.Deserialize<List<RecentEventIpcDto>>(response.Payload);
            Events = new ObservableCollection<EventLogItemVm>(
                (dtos ?? []).Select(MapToVm));
            StatusMessage = $"{Events.Count} events";
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        var dlg = new SaveFileDialog
        {
            Title      = "Export Event Log",
            Filter     = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
            DefaultExt = "csv",
            FileName   = $"NexLock_Events_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dlg.ShowDialog() != true) return;

        IsLoading = true;
        StatusMessage = "Exporting…";
        try
        {
            var response = await _ipc.ExportEventsCsvAsync();
            if (!response.Success || response.Payload == null)
            {
                StatusMessage = response.ErrorMessage ?? "Export failed.";
                return;
            }

            var csv = MessagePackSerializer.Deserialize<string>(response.Payload);
            await File.WriteAllTextAsync(dlg.FileName, csv, System.Text.Encoding.UTF8);
            StatusMessage = $"Exported to {dlg.FileName}";
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            StatusMessage = $"Export error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static EventLogItemVm MapToVm(RecentEventIpcDto e) => new(
        e.OccurredAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
        e.EventType switch
        {
            0 => "App Blocked",
            1 => "Website Blocked",
            2 => "Focus Started",
            3 => "Focus Ended",
            4 => "Schedule On",
            5 => "Schedule Off",
            7 => "Unauthorized",
            _ => $"Event {e.EventType}"
        },
        e.ProcessName ?? e.Url ?? e.MatchedPattern ?? "—",
        e.TriggeringRuleId?.ToString() ?? "—");
}

public sealed record EventLogItemVm(
    string OccurredAt,
    string EventType,
    string Target,
    string RuleId);

public sealed record EventTypeFilterItem(int Value, string Label);
