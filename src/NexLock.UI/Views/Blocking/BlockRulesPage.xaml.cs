using System.Windows.Controls;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Blocking;

public partial class BlockRulesPage : UserControl
{
    private readonly BlockRulesViewModel _viewModel;

    public BlockRulesPage(BlockRulesViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    private async void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        await _viewModel.LoadCommand.ExecuteAsync(null);
    }
}
