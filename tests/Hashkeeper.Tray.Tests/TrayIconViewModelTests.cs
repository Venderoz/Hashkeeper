using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

public class TrayIconViewModelTests
{
    private readonly FakeShutdownService _shutdown = new();
    private readonly FakeStartupRegistration _startup = new();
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
    public void StartWithWindows_ReadsAndChangesTheRegistration()
    {
        var viewModel = NewViewModel(new FakeVaultSession());
        Assert.False(viewModel.StartWithWindows);

        viewModel.StartWithWindows = true;
        Assert.True(_startup.IsEnabled);
        Assert.True(viewModel.StartWithWindows);

        viewModel.StartWithWindows = false;
        Assert.False(_startup.IsEnabled);
    }

    [Fact]
    public void StartWithWindows_WhenWindowsRefuses_KeepsTheRealStateAndNotifies()
    {
        _startup.FailWith = new UnauthorizedAccessException("blocked by policy");
        var viewModel = NewViewModel(new FakeVaultSession());
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.StartWithWindows = true;

        Assert.False(viewModel.StartWithWindows);
        Assert.Contains(nameof(TrayIconViewModel.StartWithWindows), changed);
    }

    [Fact]
    public void DeleteVaultCommand_OpensTheDeleteWindow()
    {
        var viewModel = NewViewModel(FakeVaultSession.CreateUnlocked());

        viewModel.DeleteVaultCommand.Execute(null);

        Assert.Equal(1, _vaultWindows.DeleteCalls);
    }

    private TrayIconViewModel NewViewModel(FakeVaultSession session) =>
        new(_shutdown, _startup, session, _searchBar, _searchIndex, _entryWindows, _vaultWindows);
}
