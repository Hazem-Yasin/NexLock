using NexLock.Application.Common.Interfaces;
using NexLock.Infrastructure.Extensions;
using NexLock.Infrastructure.Windows;
using NexLock.Service.IPC;
using NexLock.Service.Notifications;
using NexLock.Service.Workers;
using NexLock.Shared.Constants;

// Ensure app data directory exists
Directory.CreateDirectory(AppConstants.AppDataPath);

var builder = Host.CreateApplicationBuilder(args);

// Configure as a Windows Service (no-op when run as console)
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = AppConstants.ServiceName;
});

// Infrastructure (DB, repositories, security services, block rule cache, monitors)
builder.Services.AddInfrastructure(AppConstants.DatabasePath);

// Override the default NullNotificationService with the real WinRT toast implementation
builder.Services.AddSingleton<INotificationService, ToastNotificationService>();

// IPC server (Named Pipe)
builder.Services.AddSingleton<IpcServer>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<IpcServer>());

// Core enforcement worker
builder.Services.AddHostedService<EnforcementWorker>();

// Logging: EventLog when running as service, Console when running interactively
builder.Services.AddLogging(logging =>
{
    logging.AddEventLog(settings =>
    {
        settings.SourceName = AppConstants.ServiceDisplayName;
    });
});

var host = builder.Build();

// Apply DB migrations and seed data on startup
await host.Services.InitialiseDatabaseAsync();

await host.RunAsync();
