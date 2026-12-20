using Hashkeeper.Tray.Services.AutoLock;

namespace Hashkeeper.Tray.Tests;

/// <summary>HK-49 (idle lock) and HK-50 (lock on Windows lock, sign-out and sleep).</summary>
public sealed class AutoLockServiceTests : IDisposable
{
    private readonly FakeVaultSession _session = FakeVaultSession.CreateUnlocked();
    private readonly FakeIdleTime _idle = new();
    private readonly FakeSystemLockEvents _systemEvents = new();

    public void Dispose() => _session.Dispose();

    [Fact]
    public void Idle_ShorterThanTimeout_KeepsTheVaultUnlocked()
    {
        using var service = NewService(TimeSpan.FromMinutes(15));
        _idle.Value = TimeSpan.FromMinutes(14);

        Assert.False(service.CheckIdle());
        Assert.True(_session.IsUnlocked);
    }

    [Fact]
    public void Idle_ReachingTimeout_LocksTheVault()
    {
        using var service = NewService(TimeSpan.FromMinutes(15));
        _idle.Value = TimeSpan.FromMinutes(15);

        Assert.True(service.CheckIdle());
        Assert.False(_session.IsUnlocked);
    }

    [Fact]
    public void Idle_WhileLocked_DoesNothing()
    {
        using var service = NewService(TimeSpan.FromMinutes(1));
        _session.Lock();
        _idle.Value = TimeSpan.FromHours(1);

        Assert.False(service.CheckIdle());
    }

    [Fact]
    public void ZeroTimeout_TurnsTheIdleLockOff()
    {
        using var service = NewService(TimeSpan.Zero);
        _idle.Value = TimeSpan.FromDays(1);

        Assert.False(service.CheckIdle());
        Assert.True(_session.IsUnlocked);
    }

    [Theory]
    [InlineData(SystemLockReason.SessionLocked)]
    [InlineData(SystemLockReason.SessionEnding)]
    [InlineData(SystemLockReason.Suspend)]
    public void WindowsLockSignOutOrSleep_LocksTheVault(SystemLockReason reason)
    {
        using var service = NewService(TimeSpan.Zero);
        service.Start();

        _systemEvents.Raise(reason);

        Assert.False(_session.IsUnlocked);
    }

    [Fact]
    public void BeforeStart_SystemEventsAreIgnored()
    {
        using var service = NewService(TimeSpan.Zero);

        _systemEvents.Raise(SystemLockReason.SessionLocked);

        Assert.True(_session.IsUnlocked);
    }

    [Fact]
    public void Dispose_StopsListeningToSystemEvents()
    {
        var service = NewService(TimeSpan.Zero);
        service.Start();
        service.Dispose();

        _systemEvents.Raise(SystemLockReason.SessionLocked);

        Assert.True(_session.IsUnlocked);
    }

    [Fact]
    public void TimeoutChangedLater_AppliesAtTheNextCheck()
    {
        var timeout = TimeSpan.Zero;
        using var service = new AutoLockService(_session, _idle, _systemEvents, () => timeout, TimeProvider.System);
        _idle.Value = TimeSpan.FromMinutes(10);
        Assert.False(service.CheckIdle());

        timeout = TimeSpan.FromMinutes(5);

        Assert.True(service.CheckIdle());
        Assert.False(_session.IsUnlocked);
    }

    [Theory]
    [InlineData(null, 15)]
    [InlineData(5.0, 5)]
    [InlineData(0.0, 0)]
    [InlineData(-3.0, 0)]
    public void FromMinutes_UsesTheDefaultAndTurnsOffAtZero(double? minutes, int expectedMinutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), AutoLockOptions.FromMinutes(minutes).IdleTimeout);
    }

    private AutoLockService NewService(TimeSpan timeout) =>
        new(_session, _idle, _systemEvents, () => timeout, TimeProvider.System);

    private sealed class FakeIdleTime : IIdleTimeSource
    {
        public TimeSpan Value { get; set; }

        public TimeSpan GetIdleTime() => Value;
    }

    private sealed class FakeSystemLockEvents : ISystemLockEvents
    {
        public event EventHandler<SystemLockReason>? LockRequested;

        public void Raise(SystemLockReason reason) => LockRequested?.Invoke(this, reason);
    }
}
