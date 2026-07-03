using System.Windows.Controls;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Dashboard;

public partial class DashboardPage : UserControl
{
    private readonly DashboardViewModel _vm;

    public DashboardPage(DashboardViewModel vm)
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
