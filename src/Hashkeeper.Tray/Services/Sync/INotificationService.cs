using H.NotifyIcon;
using H.NotifyIcon.Core;

namespace Hashkeeper.Tray.Services.Sync;

/// <summary>Shows a short message from the tray icon (a Windows notification).</summary>
public interface INotificationService
{
    void Show(string message, bool isWarning = false);
}

/// <summary>Notifications through the app's <see cref="TaskbarIcon"/>; App sets <see cref="Icon"/> once it exists.</summary>
public sealed class TrayNotificationService : INotificationService
{
    public TaskbarIcon? Icon { get; set; }

    public void Show(string message, bool isWarning = false) =>
        Icon?.ShowNotification("Hashkeeper", message, isWarning ? NotificationIcon.Warning : NotificationIcon.Info);
}
