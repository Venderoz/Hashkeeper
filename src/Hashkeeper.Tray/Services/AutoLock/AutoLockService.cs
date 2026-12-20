using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Services.AutoLock;

/// <summary>Auto-lock settings.</summary>
/// <param name="IdleTimeout">
/// Lock after this long without keyboard or mouse input anywhere in Windows; <see cref="TimeSpan.Zero"/>
/// turns the idle lock off. Set in Settings (HK-51); <c>--AutoLock:IdleMinutes=5</c> overrides it, e.g. for tests.
/// </param>
public sealed record AutoLockOptions(TimeSpan IdleTimeout)
{
    public static AutoLockOptions Default { get; } = new(TimeSpan.FromMinutes(15));

    /// <summary>Options from a number of minutes; <see langword="null"/> keeps the default, 0 or less turns the idle lock off.</summary>
    public static AutoLockOptions FromMinutes(double? minutes) => minutes switch
    {
        null => Default,
        <= 0 => new AutoLockOptions(TimeSpan.Zero),
        _ => new AutoLockOptions(TimeSpan.FromMinutes(minutes.Value)),
    };
}

/// <summary>
/// Locks the vault after a period of inactivity (HK-49) and when Windows locks, signs out or goes to
/// sleep (HK-50). Locking closes every window that shows entries (HK-48).
/// </summary>
/// <remarks>
/// Inactivity is system-wide, like in other password managers: typing in another app keeps the vault open,
/// leaving the computer locks it. The idle time is checked every <see cref="CheckInterval"/>, so the vault
/// locks at most that much later than the timeout.
/// </remarks>
/// <param name="idleTimeout">Read at every check, so a change in Settings applies without a restart (HK-51).</param>
public sealed class AutoLockService(
    IVaultSession session,
    IIdleTimeSource idleTime,
    ISystemLockEvents systemEvents,
    Func<TimeSpan> idleTimeout,
    TimeProvider timeProvider) : IDisposable
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);

    private SynchronizationContext? _uiContext;
    private ITimer? _timer;
    private bool _started;

    /// <summary>Starts watching. Call once, on the UI thread: locks are then raised on that thread.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _uiContext = SynchronizationContext.Current;
        systemEvents.LockRequested += OnLockRequested;

        // Always running: the timeout may be turned on later in Settings.
        _timer = timeProvider.CreateTimer(_ => CheckIdle(), null, CheckInterval, CheckInterval);
    }

    /// <summary>Locks the vault if it is unlocked and the user has been idle for the timeout.</summary>
    /// <returns>Whether this check locked the vault.</returns>
    internal bool CheckIdle()
    {
        var timeout = idleTimeout();
        if (timeout <= TimeSpan.Zero || !session.IsUnlocked)
        {
            return false;
        }

        if (idleTime.GetIdleTime() < timeout)
        {
            return false;
        }

        LockOnUiThread();
        return true;
    }

    public void Dispose()
    {
        systemEvents.LockRequested -= OnLockRequested;
        _timer?.Dispose();
        _timer = null;
    }

    private void OnLockRequested(object? sender, SystemLockReason reason) => LockOnUiThread();

    private void LockOnUiThread()
    {
        if (_uiContext is null)
        {
            session.Lock();
        }
        else
        {
            // Send, not Post: the Vault Key must be cleared before Windows finishes locking or suspending.
            _uiContext.Send(_ => session.Lock(), null);
        }
    }
}
