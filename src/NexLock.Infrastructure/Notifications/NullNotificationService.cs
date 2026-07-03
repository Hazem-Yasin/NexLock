using NexLock.Application.Common.Interfaces;

namespace NexLock.Infrastructure.Notifications;

/// <summary>
/// A null-object implementation of INotificationService used when the concrete
/// platform notification system is not available (e.g. unit tests, CI, or when
/// the service doesn't have a user session to display toasts to).
///
/// The real ToastNotificationService is registered by NexLock.Service's Program.cs
/// AFTER the Infrastructure DI registration, overwriting this default.
/// ASP.NET / Microsoft.Extensions.DI last-registration-wins semantics apply.
///
/// This keeps NexLock.Infrastructure free of WinRT / Windows App SDK dependencies
/// while still allowing the service to override the implementation at runtime.
/// </summary>
public sealed class NullNotificationService : INotificationService
{
    public void ShowApplicationBlocked(string processName) { }
    public void ShowWebsiteBlocked(string domain) { }
    public void ShowFocusStarted(string sessionName, int durationMinutes) { }
    public void ShowFocusEnded(string sessionName, bool wasOverride) { }
    public void ShowScheduleActivated(string scheduleName) { }
}
