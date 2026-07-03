using System.Windows.Controls;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Scheduling;

public partial class FocusModePage : UserControl
{
    private readonly FocusModeViewModel _vm;

    public FocusModePage(FocusModeViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private async void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        await _vm.LoadCommand.ExecuteAsync(null);
    }
}
