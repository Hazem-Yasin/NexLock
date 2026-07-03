using System.Windows;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Auth;

public partial class SetupWindow : Window
{
    private readonly SetupViewModel _viewModel;

    public event Action? SetupCompleted;

    public SetupWindow(SetupViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;

        _viewModel.SetupCompleted += OnSetupCompleted;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;

        Loaded += (_, _) => PasswordBox.Focus();
    }

    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        _viewModel.Password = PasswordBox.Password;
    }

    private void SetupButton_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
        ConfirmPasswordBox.Clear();

        if (_viewModel.SetupCommand.CanExecute(null))
            _viewModel.SetupCommand.Execute(null);
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SetupViewModel.PasswordStrength))
        {
            StrengthText.Text = string.IsNullOrEmpty(_viewModel.PasswordStrength)
                ? string.Empty
                : $"Strength: {_viewModel.PasswordStrength}";

            StrengthText.Foreground = _viewModel.PasswordStrength switch
            {
                "Weak"        => FindResource("DangerBrush") as System.Windows.Media.Brush,
                "Fair"        => System.Windows.Media.Brushes.Orange,
                "Strong"      => FindResource("SuccessBrush") as System.Windows.Media.Brush,
                "Very Strong" => FindResource("SuccessBrush") as System.Windows.Media.Brush,
                _             => FindResource("TextMutedBrush") as System.Windows.Media.Brush
            };
        }

        if (e.PropertyName == nameof(SetupViewModel.ErrorMessage))
        {
            ErrorText.Text = _viewModel.ErrorMessage;
            ErrorText.Visibility = string.IsNullOrEmpty(_viewModel.ErrorMessage)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        if (e.PropertyName == nameof(SetupViewModel.IsLoading))
        {
            SetupButton.IsEnabled = !_viewModel.IsLoading;
        }
    }

    private void OnSetupCompleted()
    {
        SetupCompleted?.Invoke();
        Close();
    }
}
