using System.Windows;
using System.Windows.Input;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Auth;

/// <summary>
/// Code-behind for the login window.
///
/// Note on PasswordBox: WPF PasswordBox intentionally doesn't support binding
/// because the password is stored as a SecureString. We read it in code-behind
/// and pass it to the ViewModel. This is the correct WPF pattern.
/// The password is cleared from the PasswordBox as soon as it's passed to the VM.
/// </summary>
public partial class LoginWindow : Window
{
    private readonly LoginViewModel _viewModel;

    public event Action? LoginCompleted;

    public LoginWindow(LoginViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;

        _viewModel.LoginSucceeded += OnLoginSucceeded;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;

        // Focus the password field on load
        Loaded += (_, _) => PasswordBox.Focus();
    }

    private void PasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            TryLogin();
    }

    private void LoginButton_Click(object sender, RoutedEventArgs e)
        => TryLogin();

    private void TryLogin()
    {
        // Read password from PasswordBox and set on ViewModel
        // Then clear immediately from the UI control
        _viewModel.Password = PasswordBox.Password;
        PasswordBox.Clear();

        if (_viewModel.LoginCommand.CanExecute(null))
            _viewModel.LoginCommand.Execute(null);
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LoginViewModel.IsLoading))
        {
            LoginButton.IsEnabled = !_viewModel.IsLoading;
            LoadingText.Visibility = _viewModel.IsLoading ? Visibility.Visible : Visibility.Collapsed;
        }

        if (e.PropertyName == nameof(LoginViewModel.ErrorMessage))
        {
            ErrorText.Text = _viewModel.ErrorMessage;
            ErrorText.Visibility = string.IsNullOrEmpty(_viewModel.ErrorMessage)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }

    private void OnLoginSucceeded()
    {
        LoginCompleted?.Invoke();
        Close();
    }
}
