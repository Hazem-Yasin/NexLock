using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MessagePack;
using NexLock.Shared.IPC;
using NexLock.UI.Infrastructure;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for the Dashboard page.
///
/// Auto-refreshes every 30 seconds via a DispatcherTimer.
/// Keeps last-known stat values in memory so the UI doesn't flash blank
/// during a refresh.
///
/// Activity feed shows the 50 most recent block events from all categories.
/// Each item is pre-formatted to a human-readable string for simple display.
/// A richer feed with icons and filtering is planned for M6.
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject, IDisposable
{
    private readonly IpcClient _ipc;
    private readonly DispatcherTimer _refreshTimer;

    // ── Stat cards ────────────────────────────────────────────────────────────

    [ObservableProperty] private int _blockedAppsToday;
    [ObservableProperty] private int _blockedWebsitesToday;
    [ObservableProperty] private int _blockedAppsThisWeek;
    [ObservableProperty] private int _blockedWebsitesThisWeek;
    [ObservableProperty] private int _blockedAppsThisMonth;
    [ObservableProperty] private int _blockedWebsitesThisMonth;
    [ObservableProperty] private int _focusMinutesToday;
    [ObservableProperty] private int _focusMinutesThisWeek;

    [ObservableProperty] private bool _isFocusModeActive;
    [ObservableProperty] private bool _isAnyScheduleActive;

    [ObservableProperty] private string _statusBadge = string.Empty;
    [ObservableProperty] private string _lastRefreshed = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    // ── Activity feed ─────────────────────────────────────────────────────────
    [ObservableProperty]
    private ObservableCollection<ActivityFeedItem> _recentEvents = [];

    public DashboardViewModel(IpcClient ipc)
    {
        _ipc = ipc;
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _refreshTimer.Tick += async (_, _) => await RefreshAsync();
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RefreshAsync();
        _refreshTimer.Start();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            // Fire both requests concurrently
            var statsTask  = _ipc.GetDashboardStatsAsync();
            var eventsTask = _ipc.GetRecentEventsAsync();
            await Task.WhenAll(statsTask, eventsTask);

            // Stats
            var statsResp = statsTask.Result;
            if (statsResp.Success && statsResp.Payload != null)
            {
                var s = MessagePackSerializer.Deserialize<DashboardStatsIpcDto>(statsResp.Payload);
                BlockedAppsToday        = s.BlockedAppsToday;
                BlockedWebsitesToday    = s.BlockedWebsitesToday;
                BlockedAppsThisWeek     = s.BlockedAppsThisWeek;
                BlockedWebsitesThisWeek = s.BlockedWebsitesThisWeek;
                BlockedAppsThisMonth    = s.BlockedAppsThisMonth;
                BlockedWebsitesThisMonth= s.BlockedWebsitesThisMonth;
                FocusMinutesToday       = s.TotalFocusMinutesToday;
                FocusMinutesThisWeek    = s.TotalFocusMinutesThisWeek;
                IsFocusModeActive       = s.IsFocusModeActive;
                IsAnyScheduleActive     = s.IsAnyScheduleActive;

                StatusBadge = s.IsFocusModeActive   ? "● Focus Active"   :
                              s.IsAnyScheduleActive  ? "● Schedule Active" :
                                                       "● Protected";
                LastRefreshed = $"Last refreshed {s.GeneratedAt.ToLocalTime():HH:mm:ss}";
            }

            // Events feed
            var eventsResp = eventsTask.Result;
            if (eventsResp.Success && eventsResp.Payload != null)
            {
                var evts = MessagePackSerializer.Deserialize<List<RecentEventIpcDto>>(eventsResp.Payload);
                RecentEvents = new ObservableCollection<ActivityFeedItem>(
                    (evts ?? []).Select(MapToFeedItem));
            }
        }
#pragma warning disable CA1031
        catch
#pragma warning restore CA1031
        {
            StatusMessage = "Service unreachable.";
        }
    }

    private static ActivityFeedItem MapToFeedItem(RecentEventIpcDto e)
    {
        var when = e.OccurredAt.ToLocalTime().ToString("HH:mm:ss");
        var (icon, description) = e.EventType switch
        {
            0 => ("🚫", $"App blocked: {e.ProcessName ?? "unknown"}"),
            1 => ("🌐", $"Website blocked: {e.Url ?? e.MatchedPattern ?? "unknown"}"),
            2 => ("▶", "Focus session started"),
            3 => ("■", "Focus session ended"),
            4 => ("📅", "Schedule activated"),
            5 => ("📅", "Schedule deactivated"),
            _ => ("•", $"Event type {e.EventType}")
        };
        return new ActivityFeedItem(when, icon, description);
    }

    public void Dispose()
    {
        _refreshTimer.Stop();
    }
}

public sealed record ActivityFeedItem(string Time, string Icon, string Description);
