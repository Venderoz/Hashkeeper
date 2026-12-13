using Microsoft.Win32;

namespace Hashkeeper.Tray.Services.AutoLock;

/// <summary>Why Windows asks the vault to lock.</summary>
public enum SystemLockReason
{
    /// <summary>The Windows session was locked (Win+L) or disconnected.</summary>
    SessionLocked,

    /// <summary>The user signs out.</summary>
    SessionEnding,

    /// <summary>The computer goes to sleep or hibernates.</summary>
    Suspend,
}

/// <summary>Moments in Windows after which the vault must not stay unlocked (HK-50).</summary>
public interface ISystemLockEvents
{
    /// <summary>Raised on a background thread.</summary>
    event EventHandler<SystemLockReason>? LockRequested;
}

/// <summary>
/// <see cref="ISystemLockEvents"/> from <see cref="SystemEvents"/>. Its events are static, so this class
/// unsubscribes on <see cref="Dispose"/> to avoid keeping itself alive.
/// </summary>
public sealed class WindowsSystemLockEvents : ISystemLockEvents, IDisposable
{
    public WindowsSystemLockEvents()
    {
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.SessionEnding += OnSessionEnding;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public event EventHandler<SystemLockReason>? LockRequested;

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.SessionEnding -= OnSessionEnding;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock
            or SessionSwitchReason.ConsoleDisconnect
            or SessionSwitchReason.RemoteDisconnect
            or SessionSwitchReason.SessionLogoff)
        {
            LockRequested?.Invoke(this, SystemLockReason.SessionLocked);
        }
    }

    private void OnSessionEnding(object? sender, SessionEndingEventArgs e) =>
        LockRequested?.Invoke(this, SystemLockReason.SessionEnding);

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            LockRequested?.Invoke(this, SystemLockReason.Suspend);
        }
    }
}
