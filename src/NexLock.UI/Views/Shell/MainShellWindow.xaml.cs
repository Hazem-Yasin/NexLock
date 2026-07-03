using System.Windows;
using System.Windows.Controls;
using NexLock.UI.ViewModels;
using NexLock.UI.Views.Blocking;
using NexLock.UI.Views.Scheduling;
using NexLock.UI.Views.Website;

namespace NexLock.UI.Views.Shell;

public partial class MainShellWindow : Window
{
    private readonly BlockRulesViewModel   _blockRulesVm;
    private readonly WebsiteBlockingViewModel _websiteVm;
    private readonly SchedulesViewModel    _schedulesVm;
    private readonly FocusModeViewModel    _focusVm;

    public MainShellWindow(
        BlockRulesViewModel blockRulesVm,
        WebsiteBlockingViewModel websiteVm,
        SchedulesViewModel schedulesVm,
        FocusModeViewModel focusVm)
    {
        InitializeComponent();
        _blockRulesVm = blockRulesVm;
        _websiteVm    = websiteVm;
        _schedulesVm  = schedulesVm;
        _focusVm      = focusVm;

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
            "Blocking"  => new BlockRulesPage(_blockRulesVm),
            "Websites"  => new WebsiteBlockingPage(_websiteVm),
            "Schedules" => new SchedulesPage(_schedulesVm),
            "Focus"     => new FocusModePage(_focusVm),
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
