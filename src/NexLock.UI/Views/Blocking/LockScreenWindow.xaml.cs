using System.Windows;
using System.Windows.Input;
using NexLock.Application.Auth;

namespace NexLock.UI.Views.Blocking;

/// <summary>
/// Full-screen lock screen displayed when a blocked application is detected.
///
/// Security:
/// - WindowStyle=None + Topmost=True prevents the user from seeing or interacting with
///   the blocked app behind the overlay.
/// - Alt+F4 and Escape are intercepted — the only way to dismiss is via the master password.
/// - The overlay is shown on the UI thread (Dispatcher.Invoke from Service notification).
/// </summary>
public partial class LockScreenWindow : Window
{
    private readonly AuthService _authService;

    public LockScreenWindow(
        AuthService authService,
        string blockedProcessName,
        string matchedRuleName)
    {
        InitializeComponent();
        _authService = authService;

        AppNameText.Text = blockedProcessName;
        RuleNameText.Text = $"Blocked by rule: {matchedRuleName}";

        // Prevent closing via window chrome interactions
        Closing += (_, e) => e.Cancel = true;

        Loaded += (_, _) => PasswordBox.Focus();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        // Intercept Alt+F4 and Escape — do not close
        if (e.Key == Key.F4 && (Keyboard.Modifiers & ModifierKeys.Alt) != 0)
            e.Handled = true;

        if (e.Key == Key.Escape)
            e.Handled = true;

        if (e.Key == Key.Enter)
            TryOverride();
    }

    private void PasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            TryOverride();
        }
    }

    private void OverrideButton_Click(object sender, RoutedEventArgs e)
        => TryOverride();

    private async void TryOverride()
    {
        var password = PasswordBox.Password;
        PasswordBox.Clear();
        ErrorText.Visibility = Visibility.Collapsed;
        OverrideButton.IsEnabled = false;

        try
        {
            var (result, _) = await _authService.VerifyAsync(password);

            if (result.Success)
            {
                // Unsubscribe closing handler, then close
                Closing -= null;
                // Re-enable close
                Closing += (_, e) => e.Cancel = false;
                Close();
            }
            else if (result.IsLocked)
            {
                ErrorText.Text = "Account locked. Try again later.";
                ErrorText.Visibility = Visibility.Visible;
            }
            else
            {
                ErrorText.Text = "Incorrect password.";
                ErrorText.Visibility = Visibility.Visible;
            }
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ErrorText.Text = $"Error: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            OverrideButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// Called externally to force-close the lock screen (e.g. after blocked app confirmed killed).
    /// </summary>
    public void ForceClose()
    {
        Dispatcher.Invoke(() =>
        {
            Closing -= null;
            Closing += (_, e) => e.Cancel = false;
            Close();
        });
    }
}
