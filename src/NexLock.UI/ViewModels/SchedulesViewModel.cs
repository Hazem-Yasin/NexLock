using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MessagePack;
using NexLock.Shared.IPC;
using NexLock.UI.Infrastructure;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for the Schedules management page.
///
/// Supports three schedule types exposed via a tab/selector:
///   0 = Daily   — active every matching day of week in the time window
///   1 = Weekly  — same as daily but with explicit day selection
///   2 = SpecificDate — active only on a chosen date
///
/// Day-of-week is a bitmask (DayOfWeekFlags).  The UI exposes seven
/// bool properties for each day and computes the int bitmask on submit.
///
/// Time inputs use string round-tripping (HH:mm) since WPF has no
/// native TimeOnly picker. Parsed on the way out; validated before send.
/// </summary>
public sealed partial class SchedulesViewModel : ObservableObject
{
    private readonly IpcClient _ipc;

    // ── Rule list ─────────────────────────────────────────────────────────────

    [ObservableProperty]
    private ObservableCollection<ScheduleIpcDto> _schedules = [];

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    // ── Form fields ───────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddScheduleCommand))]
    private string _newName = string.Empty;

    // Schedule type: 0=Daily, 1=Weekly, 2=SpecificDate
    [ObservableProperty]
    private int _newScheduleType;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddScheduleCommand))]
    private string _newStartTime = "09:00";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddScheduleCommand))]
    private string _newEndTime = "17:00";

    // Day-of-week checkboxes (DayOfWeekFlags bitmask)
    [ObservableProperty] private bool _monday = true;
    [ObservableProperty] private bool _tuesday = true;
    [ObservableProperty] private bool _wednesday = true;
    [ObservableProperty] private bool _thursday = true;
    [ObservableProperty] private bool _friday = true;
    [ObservableProperty] private bool _saturday;
    [ObservableProperty] private bool _sunday;

    // Specific-date field (ISO date string "yyyy-MM-dd")
    [ObservableProperty]
    private string _newSpecificDate = DateTime.Today.ToString("yyyy-MM-dd");

    public IReadOnlyList<ScheduleTypeItem> ScheduleTypes { get; } =
    [
        new(0, "Daily   (same time every selected day)"),
        new(1, "Weekly  (custom day selection)"),
        new(2, "Specific Date")
    ];

    public SchedulesViewModel(IpcClient ipc)
    {
        _ipc = ipc;
    }

    // ── Commands ─────────────────────────────────────────────────────────────

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var response = await _ipc.GetSchedulesAsync();
            if (!response.Success || response.Payload == null)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to load schedules.";
                return;
            }
            var dtos = MessagePackSerializer.Deserialize<List<ScheduleIpcDto>>(response.Payload);
            Schedules = new ObservableCollection<ScheduleIpcDto>(dtos ?? []);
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

    [RelayCommand(CanExecute = nameof(CanAddSchedule))]
    private async Task AddScheduleAsync()
    {
        // Parse and validate times
        if (!TimeOnly.TryParseExact(NewStartTime, "HH:mm",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var start))
        {
            StatusMessage = "Invalid start time. Use HH:mm format (e.g. 09:00).";
            return;
        }
        if (!TimeOnly.TryParseExact(NewEndTime, "HH:mm",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var end))
        {
            StatusMessage = "Invalid end time. Use HH:mm format (e.g. 17:00).";
            return;
        }

        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            IpcResponse response;

            if (NewScheduleType == 2)
            {
                // Specific date
                if (!DateOnly.TryParseExact(NewSpecificDate, "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var date))
                {
                    StatusMessage = "Invalid date. Use yyyy-MM-dd format.";
                    return;
                }
                response = await _ipc.AddSpecificDateScheduleAsync(
                    new AddSpecificDateScheduleIpcRequest
                    {
                        Name = NewName.Trim(),
                        Date = date,
                        StartTime = start,
                        EndTime = end
                    });
            }
            else
            {
                // Daily or Weekly — use the same request type
                var days = ComputeDayFlags();
                if (days == 0)
                {
                    StatusMessage = "Select at least one day.";
                    return;
                }
                var req = new AddDailyScheduleIpcRequest
                {
                    Name = NewName.Trim(),
                    StartTime = start,
                    EndTime = end,
                    ActiveDays = days
                };
                response = NewScheduleType == 0
                    ? await _ipc.AddDailyScheduleAsync(req)
                    : await _ipc.AddWeeklyScheduleAsync(new AddWeeklyScheduleIpcRequest
                      {
                          Name = req.Name, StartTime = req.StartTime,
                          EndTime = req.EndTime, ActiveDays = req.ActiveDays
                      });
            }

            if (!response.Success)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to add schedule.";
                return;
            }

            NewName = string.Empty;
            StatusMessage = "Schedule added.";
            await LoadAsync();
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
    private async Task DeleteScheduleAsync(Guid scheduleId)
    {
        IsLoading = true;
        try
        {
            var response = await _ipc.DeleteScheduleAsync(scheduleId);
            StatusMessage = response.Success ? "Schedule deleted." : (response.ErrorMessage ?? "Delete failed.");
            if (response.Success) await LoadAsync();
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
    private async Task ToggleScheduleAsync(ScheduleIpcDto schedule)
    {
        IsLoading = true;
        try
        {
            var response = await _ipc.ToggleScheduleAsync(schedule.Id, !schedule.IsEnabled);
            StatusMessage = response.Success
                ? (!schedule.IsEnabled ? "Schedule enabled." : "Schedule disabled.")
                : (response.ErrorMessage ?? "Toggle failed.");
            if (response.Success) await LoadAsync();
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

    private bool CanAddSchedule() =>
        !string.IsNullOrWhiteSpace(NewName) &&
        !string.IsNullOrWhiteSpace(NewStartTime) &&
        !string.IsNullOrWhiteSpace(NewEndTime) &&
        !IsLoading;

    private int ComputeDayFlags()
    {
        var flags = 0;
        if (Monday)    flags |= 1;    // DayOfWeekFlags.Monday
        if (Tuesday)   flags |= 2;
        if (Wednesday) flags |= 4;
        if (Thursday)  flags |= 8;
        if (Friday)    flags |= 16;
        if (Saturday)  flags |= 32;
        if (Sunday)    flags |= 64;
        return flags;
    }
}

public sealed record ScheduleTypeItem(int Value, string Label);
