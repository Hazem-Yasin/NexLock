using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexLock.Application.Auth;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for the login screen.
/// CommunityToolkit.Mvvm generates the boilerplate — no hand-written INotifyPropertyChanged.
/// </summary>
public sealed partial class LoginViewModel : ObservableObject
{
    private readonly AuthService _authService;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private string _lockedMessage = string.Empty;

    public event Action? LoginSucceeded;

    public LoginViewModel(AuthService authService)
    {
        _authService = authService;
    }

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        IsLoading = true;
        ErrorMessage = string.Empty;

        try
        {
            var (result, _) = await _authService.VerifyAsync(Password);

            if (result.Success)
            {
                // Clear password from memory immediately
                Password = string.Empty;
                LoginSucceeded?.Invoke();
            }
            else if (result.IsLocked)
            {
                IsLocked = true;
                var until = result.LockedUntil.HasValue
                    ? $" until {result.LockedUntil.Value.ToLocalTime():HH:mm:ss}"
                    : string.Empty;
                LockedMessage = $"Too many failed attempts. Account locked{until}.";
                ErrorMessage = LockedMessage;
            }
            else
            {
                ErrorMessage = result.ErrorMessage ?? "Incorrect password.";
            }
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ErrorMessage = $"An error occurred: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private bool CanLogin() => !string.IsNullOrEmpty(Password) && !IsLoading;
}
