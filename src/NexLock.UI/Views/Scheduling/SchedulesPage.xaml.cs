using System.Windows.Controls;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Scheduling;

public partial class SchedulesPage : UserControl
{
    private readonly SchedulesViewModel _vm;

    public SchedulesPage(SchedulesViewModel vm)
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
