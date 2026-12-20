using System.Windows.Input;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

public class TrayIconViewModelTests
{
    private readonly FakeShutdownService _shutdown = new();
    private readonly FakeSettingsService _settings = new();
    private readonly FakeSettingsWindowService _settingsWindow = new();
    private readonly FakeSyncService _sync = new();
    private readonly FakeNotificationService _notifications = new();
    private readonly FakeSearchBarWindowService _searchBar = new();
    private readonly FakeSearchIndexService _searchIndex = new();
    private readonly FakeEntryWindowService _entryWindows = new();
    private readonly FakeVaultWindowService _vaultWindows = new();

    [Fact]
    public void ExitCommand_ShutsTheAppDown()
    {
        var viewModel = NewViewModel(new FakeVaultSession());

        viewModel.ExitCommand.Execute(null);

        Assert.Equal(1, _shutdown.ShutdownCalls);
    }

    [Fact]
    public void OpenVaultCommand_ShowsTheSearchBarOrUnlockWindow()
    {
        var viewModel = NewViewModel(new FakeVaultSession());

        viewModel.OpenVaultCommand.Execute(null);

        Assert.Equal(1, _searchBar.ShowCalls);
        Assert.Equal(0, _searchBar.ToggleCalls);
    }

    [Fact]
    public void LockVaultCommand_LocksTheSession()
    {
        var session = FakeVaultSession.WithVault("password1234");
        session.TryUnlock("password1234");
        var viewModel = NewViewModel(session);

        viewModel.LockVaultCommand.Execute(null);

        Assert.False(session.IsUnlocked);
        Assert.True(viewModel.IsLocked);
    }

    [Fact]
    public void OpenVaultHeader_DependsOnWhetherAVaultExists()
    {
        Assert.Equal("Create vault…", NewViewModel(new FakeVaultSession()).OpenVaultHeader);
        Assert.Equal("Unlock vault…", NewViewModel(FakeVaultSession.WithVault("password1234")).OpenVaultHeader);
    }

    [Fact]
    public void LockStateChange_UpdatesStateAndToolTip()
    {
        var session = FakeVaultSession.WithVault("password1234");
        var viewModel = NewViewModel(session);
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal("Hashkeeper – locked", viewModel.ToolTipText);

        session.TryUnlock("password1234");

        Assert.True(viewModel.IsUnlocked);
        Assert.False(viewModel.IsLocked);
        Assert.Equal("Hashkeeper – unlocked", viewModel.ToolTipText);
        Assert.Contains(nameof(TrayIconViewModel.IsUnlocked), changed);
        Assert.Contains(nameof(TrayIconViewModel.IsLocked), changed);
        Assert.Contains(nameof(TrayIconViewModel.ToolTipText), changed);
    }

    [Fact]
    public void Dispose_StopsReactingToLockStateChanges()
    {
        var session = FakeVaultSession.WithVault("password1234");
        session.TryUnlock("password1234");
        var viewModel = NewViewModel(session);
        var changes = 0;
        viewModel.PropertyChanged += (_, _) => changes++;

        viewModel.Dispose();
        session.Lock();

        Assert.Equal(0, changes);
    }

    [Fact]
    public void AddEntryAndVaultManagerCommands_OpenTheEntryWindows()
    {
        var viewModel = NewViewModel(FakeVaultSession.CreateUnlocked());

        viewModel.AddEntryCommand.Execute(null);
        viewModel.OpenVaultManagerCommand.Execute(null);

        Assert.Equal([null], _entryWindows.QuickAddNames);
        Assert.Equal([null], _entryWindows.VaultManagerEntries);
    }

    [Fact]
    public void OpenSettingsCommand_OpensTheSettingsWindow()
    {
        var viewModel = NewViewModel(new FakeVaultSession());

        viewModel.OpenSettingsCommand.Execute(null);

        Assert.Equal(1, _settingsWindow.ShowCalls);
    }

    [Fact]
    public void SearchHotkeyText_FollowsTheSettings()
    {
        var viewModel = NewViewModel(new FakeVaultSession());
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal("Ctrl+Shift+Space", viewModel.SearchHotkeyText);

        _settings.Save(_settings.Current with { Hotkey = new HotkeyGesture(ModifierKeys.Alt, Key.K) });

        Assert.Equal("Alt+K", viewModel.SearchHotkeyText);
        Assert.Contains(nameof(TrayIconViewModel.SearchHotkeyText), changed);
    }

    [Fact]
    public async Task SyncNow_RunsSyncAndShowsTheResult()
    {
        var viewModel = NewViewModel(FakeVaultSession.CreateUnlocked());

        await viewModel.SyncNowCommand.ExecuteAsync(null);

        Assert.Equal(1, _sync.SyncCalls);
        Assert.Equal([(FakeSyncService.Message, true)], _notifications.Shown);
    }

    private TrayIconViewModel NewViewModel(FakeVaultSession session) =>
        new(_shutdown, _settingsWindow, _settings, _sync, _notifications, session, _searchBar, _searchIndex, _entryWindows, _vaultWindows);
}
