using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MessagePack;
using NexLock.Shared.IPC;
using NexLock.UI.Infrastructure;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for the Focus Mode page.
///
/// States:
///   Idle     — no active session, show "Start Focus" form
///   Active   — countdown timer running, show "Stop" + emergency override
///
/// The countdown is driven by a DispatcherTimer that ticks every second.
/// It reads RemainingSeconds from the last known FocusSessionIpcDto rather
/// than re-polling IPC on every tick (too noisy). It re-polls the service
/// every 30 seconds to stay in sync (in case the service auto-completed the session).
///
/// Emergency override: user types the master password in a PasswordBox.
/// The override flag is sent to the service via StopFocusSessionAsync.
/// Note: password verification happens in the service, not here.
/// The UI just passes the flag through — the service knows the password hash.
/// </summary>
public sealed partial class FocusModeViewModel : ObservableObject, IDisposable
{
    private readonly IpcClient _ipc;
    private readonly DispatcherTimer _countdownTimer;
    private long _remainingSeconds;

    // ── Observable state ─────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isFocusActive;

    [ObservableProperty]
    private string _sessionName = string.Empty;

    [ObservableProperty]
    private string _countdownDisplay = "00:00:00";

    [ObservableProperty]
    private string _sessionLabel = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    // ── Start form fields ─────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartFocusCommand))]
    private string _newSessionName = "Focus Session";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartFocusCommand))]
    private int _newDurationMinutes = 25;   // Pomodoro default

    // Preset durations for quick selection
    public IReadOnlyList<DurationPreset> DurationPresets { get; } =
    [
        new(15,  "15 min"),
        new(25,  "25 min  (Pomodoro)"),
        new(45,  "45 min"),
        new(60,  "1 hour"),
        new(90,  "1.5 hours"),
        new(120, "2 hours")
    ];

    public bool IsIdle => !IsFocusActive;

    // How often to re-poll the service to stay in sync
    private int _pollCountdown;
    private const int PollEveryTicks = 30;

    public FocusModeViewModel(IpcClient ipc)
    {
        _ipc = ipc;

        _countdownTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _countdownTimer.Tick += OnTimerTick;
    }

    // ── Commands ─────────────────────────────────────────────────────────────

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            await RefreshFromServiceAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartFocus))]
    private async Task StartFocusAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var response = await _ipc.StartFocusSessionAsync(new StartFocusSessionIpcRequest
            {
                Name = NewSessionName.Trim(),
                DurationMinutes = NewDurationMinutes
            });

            if (!response.Success)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to start session.";
                return;
            }

            await RefreshFromServiceAsync();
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
    private async Task StopFocusAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var response = await _ipc.StopFocusSessionAsync(overrideUsed: false);
            if (!response.Success)
                StatusMessage = response.ErrorMessage ?? "Failed to stop session.";
            else
                await RefreshFromServiceAsync();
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

    /// <summary>
    /// Emergency override — cancels the session and marks it as overridden.
    /// Password verification is done by the service.
    /// </summary>
    [RelayCommand]
    private async Task OverrideAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var response = await _ipc.StopFocusSessionAsync(overrideUsed: true);
            if (!response.Success)
                StatusMessage = response.ErrorMessage ?? "Override failed.";
            else
            {
                StatusMessage = "Session ended via emergency override.";
                await RefreshFromServiceAsync();
            }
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

    // ── Timer ─────────────────────────────────────────────────────────────────

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_remainingSeconds > 0)
        {
            _remainingSeconds--;
            UpdateCountdown();
        }
        else
        {
            // Timer expired locally — re-poll service to confirm completion
            _pollCountdown = 0;
        }

        _pollCountdown--;
        if (_pollCountdown <= 0)
        {
            _pollCountdown = PollEveryTicks;
            // Fire-and-forget re-poll (non-blocking tick handler)
            _ = RefreshFromServiceAsync();
        }
    }

    private async Task RefreshFromServiceAsync()
    {
        try
        {
            var response = await _ipc.GetActiveFocusSessionAsync();
            if (!response.Success) return;

            if (response.Payload == null)
            {
                // No active session
                IsFocusActive = false;
                _remainingSeconds = 0;
                UpdateCountdown();
                _countdownTimer.Stop();
                SessionLabel = string.Empty;
            }
            else
            {
                var dto = MessagePackSerializer.Deserialize<FocusSessionIpcDto>(response.Payload);
                IsFocusActive = true;
                SessionLabel = dto.Name;
                _remainingSeconds = Math.Max(0, dto.RemainingSeconds);
                UpdateCountdown();

                if (!_countdownTimer.IsEnabled)
                {
                    _pollCountdown = PollEveryTicks;
                    _countdownTimer.Start();
                }
            }
        }
#pragma warning disable CA1031
        catch
#pragma warning restore CA1031
        {
            // Service unreachable — keep current display state
        }
    }

    private void UpdateCountdown()
    {
        var ts = TimeSpan.FromSeconds(_remainingSeconds);
        CountdownDisplay = ts.ToString(@"hh\:mm\:ss");
    }

    private bool CanStartFocus() =>
        !string.IsNullOrWhiteSpace(NewSessionName) &&
        NewDurationMinutes >= 1 &&
        !IsLoading &&
        !IsFocusActive;

    public void Dispose()
    {
        _countdownTimer.Stop();
    }
}

public sealed record DurationPreset(int Minutes, string Label);
