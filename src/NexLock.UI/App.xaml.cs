using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NexLock.Application.Auth;
using NexLock.Infrastructure.Extensions;
using NexLock.Shared.Constants;
using NexLock.UI.Infrastructure;
using NexLock.UI.ViewModels;
using NexLock.UI.Views.Auth;
using NexLock.UI.Views.Shell;
using WpfApplication = System.Windows.Application;
using WpfStartupEventArgs = System.Windows.StartupEventArgs;
using WpfExitEventArgs = System.Windows.ExitEventArgs;

namespace NexLock.UI;

/// <summary>
/// WPF Application entry point.
///
/// Uses Microsoft.Extensions.Hosting so the UI process has the same
/// DI, logging, and configuration infrastructure as the Service.
///
/// Startup flow:
/// 1. Build DI container
/// 2. Check if master password is initialised
/// 3. Show setup window (first run) or login window
/// 4. On successful auth → show main shell
/// </summary>
public partial class App : WpfApplication
{
    private IHost? _host;

    protected override async void OnStartup(WpfStartupEventArgs e)
    {
        base.OnStartup(e);

        _host = BuildHost();
        await _host.StartAsync();

        // Ensure DB is ready
        await _host.Services.InitialiseDatabaseAsync();

        await ShowInitialWindowAsync();
    }

    protected override async void OnExit(WpfExitEventArgs e)
    {
        if (_host != null)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(5));
            _host.Dispose();
        }
        base.OnExit(e);
    }

    private static IHost BuildHost()
    {
        return Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                // Ensure app data directory exists
                Directory.CreateDirectory(AppConstants.AppDataPath);

                // Infrastructure
                services.AddInfrastructure(AppConstants.DatabasePath);

                // IPC client (singleton — shared across ViewModels)
                services.AddSingleton<IpcClient>();

                // ViewModels
                services.AddTransient<LoginViewModel>();
                services.AddTransient<SetupViewModel>();
                services.AddTransient<BlockRulesViewModel>();
                services.AddTransient<WebsiteBlockingViewModel>();
                services.AddTransient<SchedulesViewModel>();
                services.AddSingleton<FocusModeViewModel>();
                services.AddSingleton<DashboardViewModel>();
                services.AddTransient<EventLogViewModel>();
            })
            .Build();
    }

    private async Task ShowInitialWindowAsync()
    {
        var authService = _host!.Services.GetRequiredService<AuthService>();
        var isInitialised = await authService.IsInitialisedAsync();

        if (!isInitialised)
        {
            var setupVm = _host.Services.GetRequiredService<SetupViewModel>();
            var setupWindow = new SetupWindow(setupVm);
            setupWindow.SetupCompleted += OnAuthCompleted;
            setupWindow.Show();
        }
        else
        {
            var loginVm = _host.Services.GetRequiredService<LoginViewModel>();
            var loginWindow = new LoginWindow(loginVm);
            loginWindow.LoginCompleted += OnAuthCompleted;
            loginWindow.Show();
        }
    }

    private void OnAuthCompleted()
    {
        var blockRulesVm = _host!.Services.GetRequiredService<BlockRulesViewModel>();
        var websiteVm    = _host.Services.GetRequiredService<WebsiteBlockingViewModel>();
        var schedulesVm  = _host.Services.GetRequiredService<SchedulesViewModel>();
        var focusVm      = _host.Services.GetRequiredService<FocusModeViewModel>();
        var dashboardVm  = _host.Services.GetRequiredService<DashboardViewModel>();
        var eventLogVm   = _host.Services.GetRequiredService<EventLogViewModel>();
        var shell = new MainShellWindow(
            blockRulesVm, websiteVm, schedulesVm, focusVm, dashboardVm, eventLogVm);
        shell.Show();
    }
}
