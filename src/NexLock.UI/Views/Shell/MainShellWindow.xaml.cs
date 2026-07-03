using System.Windows;
using System.Windows.Controls;
using NexLock.UI.Views.Blocking;
using NexLock.UI.ViewModels;

namespace NexLock.UI.Views.Shell;

public partial class MainShellWindow : Window
{
    private readonly BlockRulesViewModel _blockRulesVm;

    public MainShellWindow(BlockRulesViewModel blockRulesVm)
    {
        InitializeComponent();
        _blockRulesVm = blockRulesVm;

        Loaded += (_, _) => NavigateTo("Blocking");
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string page)
            NavigateTo(page);
    }

    private void NavigateTo(string page)
    {
        ContentFrame.Content = page switch
        {
            "Blocking" => new BlockRulesPage(_blockRulesVm),
            _ => new TextBlock
            {
                Text = $"{page} — coming soon",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 16,
                Foreground = FindResource("TextMutedBrush") as System.Windows.Media.Brush
            }
        };
    }
}
