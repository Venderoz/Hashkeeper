using System.IO;
using System.Windows.Input;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

/// <summary>HK-51: the settings file, the shortcut switch and the Settings window.</summary>
public sealed class SettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "hashkeeper-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeGlobalHotkey _hotkey = new();
    private readonly FakeSearchBarWindowService _searchBar = new();
    private readonly FakeSettingsService _settings = new();
    private readonly FakeStartupRegistration _startup = new();
    private readonly FakeVaultSession _session = FakeVaultSession.CreateUnlocked("correct horse battery");
    private readonly FakeVaultWindowService _vaultWindows = new();
    private readonly FakeBackupWindowService _backupWindows = new();
    private readonly FakeSyncService _sync = new();

    public void Dispose()
    {
        _session.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string SettingsPath => Path.Combine(_directory, "settings.json");

    // ---- settings file ----

    [Fact]
    public void NoFile_GivesTheDefaults()
    {
        Assert.Equal(AppSettings.Default, new JsonSettingsService(SettingsPath).Current);
    }

    [Fact]
    public void Save_SurvivesARestart_AndRaisesChanged()
    {
        var service = new JsonSettingsService(SettingsPath);
        var changed = 0;
        service.Changed += (_, _) => changed++;
        var saved = new AppSettings(new HotkeyGesture(ModifierKeys.Alt | ModifierKeys.Shift, Key.D1), 30, 5);

        service.Save(saved);

        Assert.Equal(1, changed);
        Assert.Equal(saved, service.Current);
        Assert.Equal(saved, new JsonSettingsService(SettingsPath).Current);
        Assert.Contains("\"hotkey\": \"Alt+Shift+1\"", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void DamagedFile_GivesTheDefaults()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SettingsPath, "{ not json");

        Assert.Equal(AppSettings.Default, new JsonSettingsService(SettingsPath).Current);
    }

    [Fact]
    public void OutOfRangeValuesAndBadHotkey_FallBackToDefaultsOneByOne()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SettingsPath, """{ "hotkey": "Shift+Q", "clipboardClearSeconds": 1, "autoLockMinutes": 30 }""");

        var current = new JsonSettingsService(SettingsPath).Current;

        Assert.Equal(HotkeyGesture.Default, current.Hotkey);
        Assert.Equal(15, current.ClipboardClearSeconds);
        Assert.Equal(30, current.AutoLockMinutes);
    }

    [Fact]
    public void AutoLockZero_MeansNever()
    {
        Assert.Equal(TimeSpan.Zero, (AppSettings.Default with { AutoLockMinutes = 0 }).AutoLockTimeout);
    }

    // ---- hotkey text ----

    [Theory]
    [InlineData("Ctrl+Shift+Space")]
    [InlineData("Alt+Win+1")]
    [InlineData("Ctrl+Alt+Shift+F12")]
    public void Hotkey_TextRoundTrips(string text)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(text, gesture.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Space")]
    [InlineData("Shift+A")]
    [InlineData("Ctrl+Banana")]
    [InlineData("Ctrl+LeftShift")]
    public void Hotkey_RejectsInvalidText(string? text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out _));
    }

    // ---- shortcut switch ----

    [Fact]
    public void Start_RegistersTheSavedShortcut_AndPressTogglesTheBar()
    {
        var gesture = new HotkeyGesture(ModifierKeys.Alt, Key.K);
        _settings.Save(_settings.Current with { Hotkey = gesture });
        var service = NewHotkeyService();

        Assert.True(service.Start());
        _hotkey.Press();

        Assert.Equal(gesture, _hotkey.Registered);
        Assert.Equal(1, _searchBar.ToggleCalls);
    }

    [Fact]
    public void TryChange_TakenShortcut_KeepsTheOldOne()
    {
        var service = NewHotkeyService();
        service.Start();
        var taken = new HotkeyGesture(ModifierKeys.Control, Key.K);
        _hotkey.Taken.Add(taken);

        Assert.False(service.TryChange(taken));

        Assert.Equal(HotkeyGesture.Default, _hotkey.Registered);
    }

    [Fact]
    public void SuspendAndResume_ReleaseAndTakeBackTheShortcut()
    {
        var service = NewHotkeyService();
        service.Start();

        service.Suspend();
        Assert.Null(_hotkey.Registered);

        service.Resume();
        Assert.Equal(HotkeyGesture.Default, _hotkey.Registered);
    }

    // ---- Settings window ----

    [Fact]
    public void ViewModel_StartsFromTheCurrentSettings()
    {
        _settings.Save(new AppSettings(new HotkeyGesture(ModifierKeys.Alt, Key.K), 30, 5));
        _startup.IsEnabled = true;

        var viewModel = NewViewModel();

        Assert.Equal("Alt+K", viewModel.HotkeyText);
        Assert.Equal(30, viewModel.ClipboardClearSeconds);
        Assert.Equal(5, viewModel.AutoLockMinutes);
        Assert.True(viewModel.StartWithWindows);
    }

    [Fact]
    public void CaptureHotkey_WithoutCtrlAltOrWin_IsRejected()
    {
        var viewModel = NewViewModel();

        Assert.True(viewModel.CaptureHotkey(ModifierKeys.Shift, Key.A));

        Assert.Equal("Ctrl+Shift+Space", viewModel.HotkeyText);
        Assert.Equal(SettingsViewModel.NeedsModifierMessage, viewModel.HotkeyMessage);
        Assert.True(viewModel.HotkeyMessageIsError);
    }

    [Fact]
    public void CaptureHotkey_OnlyModifiersHeld_WaitsForTheKey()
    {
        var viewModel = NewViewModel();

        Assert.True(viewModel.CaptureHotkey(ModifierKeys.Control, Key.LeftCtrl));

        Assert.Equal("Ctrl+Shift+Space", viewModel.HotkeyText);
        Assert.Null(viewModel.HotkeyMessage);
    }

    [Fact]
    public void CaptureHotkey_Tab_StillMovesTheFocus()
    {
        Assert.False(NewViewModel().CaptureHotkey(ModifierKeys.None, Key.Tab));
    }

    [Fact]
    public void CaptureHotkey_CtrlAlt_WarnsAboutAltGr()
    {
        var viewModel = NewViewModel();

        viewModel.CaptureHotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.P);

        Assert.Equal("Ctrl+Alt+P", viewModel.HotkeyText);
        Assert.Equal(SettingsViewModel.AltGrWarning, viewModel.HotkeyMessage);
        Assert.False(viewModel.HotkeyMessageIsError);
    }

    [Fact]
    public void Save_AppliesEverythingAtOnce()
    {
        var hotkeys = NewHotkeyService();
        hotkeys.Start();
        var viewModel = new SettingsViewModel(_settings, hotkeys, _startup, _session, _vaultWindows, _backupWindows, _sync);
        var completed = false;
        viewModel.Completed += (_, _) => completed = true;

        viewModel.CaptureHotkey(ModifierKeys.Alt | ModifierKeys.Shift, Key.H);
        viewModel.ClipboardClearSeconds = 60;
        viewModel.AutoLockMinutes = 0;
        viewModel.StartWithWindows = true;
        viewModel.SaveCommand.Execute(null);

        Assert.True(completed);
        Assert.Equal(new HotkeyGesture(ModifierKeys.Alt | ModifierKeys.Shift, Key.H), _hotkey.Registered);
        Assert.Equal(new AppSettings(new HotkeyGesture(ModifierKeys.Alt | ModifierKeys.Shift, Key.H), 60, 0), _settings.Current);
        Assert.True(_startup.IsEnabled);
    }

    [Fact]
    public void Save_TakenShortcut_ShowsAnErrorAndSavesNothing()
    {
        var hotkeys = NewHotkeyService();
        hotkeys.Start();
        var taken = new HotkeyGesture(ModifierKeys.Control, Key.K);
        _hotkey.Taken.Add(taken);
        var viewModel = new SettingsViewModel(_settings, hotkeys, _startup, _session, _vaultWindows, _backupWindows, _sync);

        viewModel.CaptureHotkey(ModifierKeys.Control, Key.K);
        viewModel.SaveCommand.Execute(null);

        Assert.Contains("already used by another app", viewModel.ErrorMessage);
        Assert.Equal(0, _settings.SaveCalls);
        Assert.Equal(HotkeyGesture.Default, _hotkey.Registered);
    }

    [Fact]
    public void Save_WindowsRefusesStartup_ShowsAnError()
    {
        _startup.FailWith = new UnauthorizedAccessException("blocked by policy");
        var viewModel = NewViewModel();

        viewModel.StartWithWindows = true;
        viewModel.SaveCommand.Execute(null);

        Assert.Contains("blocked by policy", viewModel.ErrorMessage);
        Assert.Equal(0, _settings.SaveCalls);
    }

    [Fact]
    public void ResetHotkey_GoesBackToTheDefault()
    {
        var viewModel = NewViewModel();
        viewModel.CaptureHotkey(ModifierKeys.Alt, Key.K);

        viewModel.ResetHotkeyCommand.Execute(null);

        Assert.Equal("Ctrl+Shift+Space", viewModel.HotkeyText);
    }

    [Fact]
    public void ChangePassword_OpensTheWindow_OnlyWhileUnlocked()
    {
        var viewModel = NewViewModel();
        Assert.True(viewModel.ChangePasswordCommand.CanExecute(null));
        viewModel.ChangePasswordCommand.Execute(null);
        Assert.Equal(1, _vaultWindows.ChangePasswordCalls);

        _session.Lock();

        Assert.False(NewViewModel().ChangePasswordCommand.CanExecute(null));
    }

    [Fact]
    public void ExportAndImport_OpenTheirWindows_OnlyWhileUnlocked()
    {
        var viewModel = NewViewModel();
        viewModel.ExportCommand.Execute(null);
        viewModel.ImportCommand.Execute(null);
        Assert.Equal(1, _backupWindows.ExportCalls);
        Assert.Equal(1, _backupWindows.ImportCalls);

        _session.Lock();
        var locked = NewViewModel();

        Assert.False(locked.ExportCommand.CanExecute(null));
        Assert.False(locked.ImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task SyncNow_ShowsTheStatusAndTheResult()
    {
        var viewModel = NewViewModel();
        Assert.Equal(FakeSyncService.Status, viewModel.SyncStatus);

        await viewModel.SyncNowCommand.ExecuteAsync(null);

        Assert.Equal(1, _sync.SyncCalls);
        Assert.Equal(FakeSyncService.Message, viewModel.SyncMessage);
        Assert.False(viewModel.IsSyncing);
    }

    [Fact]
    public void SyncNow_NeedsTheVaultUnlocked()
    {
        _session.Lock();

        Assert.False(NewViewModel().SyncNowCommand.CanExecute(null));
    }

    [Fact]
    public async Task UnavailableSyncService_SaysSyncIsComingSoon()
    {
        var service = new Hashkeeper.Tray.Services.Sync.UnavailableSyncService();

        var result = await service.SyncNowAsync();

        Assert.False(service.IsAvailable);
        Assert.False(result.Succeeded);
        Assert.Contains("coming soon", result.Message);
    }

    private SearchBarHotkeyService NewHotkeyService() => new(_hotkey, _searchBar, _settings);

    private SettingsViewModel NewViewModel() => new(_settings, NewHotkeyService(), _startup, _session, _vaultWindows, _backupWindows, _sync);
}
