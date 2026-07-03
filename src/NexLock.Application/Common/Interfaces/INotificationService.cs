namespace NexLock.Application.Common.Interfaces;

/// <summary>
/// Abstracts the OS notification subsystem.
/// The concrete implementation lives in NexLock.Service (Windows App SDK toasts).
/// The interface lives here so Application-layer services can fire notifications
/// without taking a hard dependency on the Windows App SDK.
///
/// All methods are fire-and-forget — failures must be silently swallowed.
/// </summary>
public interface INotificationService
{
    void ShowApplicationBlocked(string processName);
    void ShowWebsiteBlocked(string domain);
    void ShowFocusStarted(string sessionName, int durationMinutes);
    void ShowFocusEnded(string sessionName, bool wasOverride);
    void ShowScheduleActivated(string scheduleName);
}
