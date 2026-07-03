using NexLock.Application.Common.Interfaces;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace NexLock.Service.Notifications;

/// <summary>
/// Windows Toast notification service using the WinRT Windows.UI.Notifications API.
///
/// This lives in NexLock.Service (not Infrastructure) because it requires the
/// net10.0-windows10.0.17763.0 TFM to access WinRT projections — a dependency
/// not appropriate for the shared Infrastructure library.
///
/// Registered in Program.cs to override the NullNotificationService registered
/// by AddInfrastructure() — last-registration-wins with Microsoft DI.
///
/// AUMID "NexLock.Service" must be registered in the Start Menu or registry for
/// the Action Center to show notification history. Without a Start Menu entry
/// the toast still pops up, but won't appear in Action Center history.
///
/// Thread safety: WinRT toast API is apartment-threaded but safe to call from
/// background service threads — each call creates a new notifier instance.
/// </summary>
public sealed class ToastNotificationService : INotificationService
{
    private const string AppId = "NexLock.Service";

    public void ShowApplicationBlocked(string processName) =>
        TryShow("NexLock — Application Blocked", $"{processName} was blocked.");

    public void ShowWebsiteBlocked(string domain) =>
        TryShow("NexLock — Website Blocked", $"Access to {domain} was blocked.");

    public void ShowFocusStarted(string sessionName, int durationMinutes) =>
        TryShow("Focus Mode Started",
            $"{sessionName} — {durationMinutes} min. Stay focused!");

    public void ShowFocusEnded(string sessionName, bool wasOverride)
    {
        var body = wasOverride
            ? $"{sessionName} ended via emergency override."
            : $"{sessionName} completed. Great work!";
        TryShow("Focus Mode Ended", body);
    }

    public void ShowScheduleActivated(string scheduleName) =>
        TryShow("Schedule Active",
            $"'{scheduleName}' is now enforcing blocking rules.");

    private static void TryShow(string title, string body)
    {
        try
        {
            var xml = $"""
                <toast>
                  <visual>
                    <binding template="ToastGeneric">
                      <text>{EscapeXml(title)}</text>
                      <text>{EscapeXml(body)}</text>
                    </binding>
                  </visual>
                </toast>
                """;

            var doc = new XmlDocument();
            doc.LoadXml(xml);
            ToastNotificationManager.CreateToastNotifier(AppId)
                .Show(new ToastNotification(doc));
        }
#pragma warning disable CA1031
        catch
#pragma warning restore CA1031
        {
            // Best-effort — never block enforcement
        }
    }

    private static string EscapeXml(string s) =>
        s.Replace("&", "&amp;")
         .Replace("<", "&lt;")
         .Replace(">", "&gt;")
         .Replace("\"", "&quot;");
}
