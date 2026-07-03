using System.Windows.Controls;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Website;

public partial class WebsiteBlockingPage : UserControl
{
    private readonly WebsiteBlockingViewModel _vm;

    public WebsiteBlockingPage(WebsiteBlockingViewModel vm)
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
