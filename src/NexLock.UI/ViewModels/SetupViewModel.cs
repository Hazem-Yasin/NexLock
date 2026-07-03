using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexLock.Application.Auth;
using NexLock.Domain.Exceptions;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for first-run setup screen.
/// </summary>
public sealed partial class SetupViewModel : ObservableObject
{
    private readonly AuthService _authService;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetupCommand))]
    private string _password = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetupCommand))]
    private string _confirmPassword = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private string _passwordStrength = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    public event Action? SetupCompleted;

    public SetupViewModel(AuthService authService)
    {
        _authService = authService;
    }

    partial void OnPasswordChanged(string value)
    {
        PasswordStrength = EvaluatePasswordStrength(value);
    }

    [RelayCommand(CanExecute = nameof(CanSetup))]
    private async Task SetupAsync()
    {
        ErrorMessage = string.Empty;

        if (Password != ConfirmPassword)
        {
            ErrorMessage = "Passwords do not match.";
            return;
        }

        IsLoading = true;
        try
        {
            await _authService.SetupMasterPasswordAsync(Password);
            Password = string.Empty;
            ConfirmPassword = string.Empty;
            SetupCompleted?.Invoke();
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ErrorMessage = $"Setup failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private bool CanSetup() =>
        !string.IsNullOrEmpty(Password) &&
        !string.IsNullOrEmpty(ConfirmPassword) &&
        !IsLoading;

    private static string EvaluatePasswordStrength(string password)
    {
        if (string.IsNullOrEmpty(password)) return string.Empty;

        var score = 0;
        if (password.Length >= 8) score++;
        if (password.Length >= 12) score++;
        if (password.Any(char.IsUpper)) score++;
        if (password.Any(char.IsLower)) score++;
        if (password.Any(char.IsDigit)) score++;
        if (password.Any(c => !char.IsLetterOrDigit(c))) score++;

        return score switch
        {
            <= 2 => "Weak",
            <= 4 => "Fair",
            5 => "Strong",
            _ => "Very Strong"
        };
    }
}
