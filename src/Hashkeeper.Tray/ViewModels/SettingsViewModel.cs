using System.IO;
using System.Security;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services.ExportImport;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.Services.Startup;
using Hashkeeper.Tray.Services.Sync;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>
/// The Settings window (HK-51): search bar shortcut, clipboard timeout, auto-lock timeout and start with Windows.
/// Saving applies everything at once, without a restart.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    internal const string NeedsModifierMessage = "Add Ctrl, Alt or Win, so the shortcut does not block normal typing.";
    internal const string AltGrWarning = "Ctrl+Alt is AltGr on Polish and many other keyboard layouts; it may block letters such as ą or ś.";

    private readonly ISettingsService _settings;
    private readonly SearchBarHotkeyService _hotkeys;
    private readonly IStartupRegistration _startup;
    private readonly IVaultSession _session;
    private readonly IVaultWindowService _vaultWindows;
    private readonly IBackupWindowService _backupWindows;
    private readonly ISyncService _sync;
    private HotkeyGesture _hotkey;

    public SettingsViewModel(
        ISettingsService settings,
        SearchBarHotkeyService hotkeys,
        IStartupRegistration startup,
        IVaultSession session,
        IVaultWindowService vaultWindows,
        IBackupWindowService backupWindows,
        ISyncService sync)
    {
        _settings = settings;
        _hotkeys = hotkeys;
        _startup = startup;
        _session = session;
        _vaultWindows = vaultWindows;
        _backupWindows = backupWindows;
        _sync = sync;

        var current = settings.Current;
        _hotkey = current.Hotkey;
        _clipboardClearSeconds = current.ClipboardClearSeconds;
        _autoLockMinutes = current.AutoLockMinutes;
        _startWithWindows = ReadStartWithWindows();
        UpdateHotkeyMessage();
    }

    /// <summary>Choices shown as chips; a value set elsewhere (e.g. by hand in the file) just shows no chip selected.</summary>
    public static IReadOnlyList<int> ClipboardChoices { get; } = [10, 15, 30, 60, 120];

    /// <summary>Choices in minutes; 0 = never.</summary>
    public static IReadOnlyList<int> AutoLockChoices { get; } = [1, 5, 15, 30, 60, 0];

    /// <summary>The shortcut as typed, e.g. "Ctrl+Shift+Space".</summary>
    public string HotkeyText => _hotkey.ToString();

    public HotkeyGesture Hotkey => _hotkey;

    /// <summary>A hint or a problem with the shortcut just pressed; <see langword="null"/> when it is fine.</summary>
    [ObservableProperty]
    private string? _hotkeyMessage;

    [ObservableProperty]
    private bool _hotkeyMessageIsError;

    [ObservableProperty]
    private int _clipboardClearSeconds;

    [ObservableProperty]
    private int _autoLockMinutes;

    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Raised once the settings are saved and applied.</summary>
    public event EventHandler? Completed;

    /// <summary>Called by the view for every key pressed in the shortcut field.</summary>
    /// <returns>Whether the key press was used (the view then stops it from typing into the field).</returns>
    public bool CaptureHotkey(ModifierKeys modifiers, Key key)
    {
        // Still holding only Ctrl/Alt/Shift/Win: wait for the actual key.
        if (HotkeyGesture.IsModifierKey(key))
        {
            return true;
        }

        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == ModifierKeys.None)
        {
            // Tab still moves the focus on, so the field can be left with the keyboard.
            if (key == Key.Tab)
            {
                return false;
            }

            HotkeyMessage = NeedsModifierMessage;
            HotkeyMessageIsError = true;
            return true;
        }

        _hotkey = new HotkeyGesture(modifiers, key);
        OnPropertyChanged(nameof(HotkeyText));
        OnPropertyChanged(nameof(Hotkey));
        UpdateHotkeyMessage();
        return true;
    }

    /// <summary>The shortcut field got the focus: release the global shortcut so its keys reach the field.</summary>
    public void BeginHotkeyCapture() => _hotkeys.Suspend();

    /// <summary>The shortcut field lost the focus: take the global shortcut back.</summary>
    public void EndHotkeyCapture() => _hotkeys.Resume();

    /// <summary>Vault actions (change password, export, import) need the vault unlocked.</summary>
    public bool IsVaultUnlocked => _session.IsUnlocked;

    /// <summary>Opens the Change Master Password window (HK-53).</summary>
    [RelayCommand(CanExecute = nameof(IsVaultUnlocked))]
    private void ChangePassword() => _vaultWindows.ShowChangePassword();

    /// <summary>Cloud sync status, e.g. "not available yet" or the last sync time.</summary>
    public string SyncStatus => _sync.StatusText;

    /// <summary>Result of the last "Sync now" click in this window.</summary>
    [ObservableProperty]
    private string? _syncMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SyncNowCommand))]
    private bool _isSyncing;

    private bool CanSyncNow() => IsVaultUnlocked && !IsSyncing;

    [RelayCommand(CanExecute = nameof(CanSyncNow))]
    private async Task SyncNowAsync()
    {
        IsSyncing = true;
        try
        {
            SyncMessage = (await _sync.SyncNowAsync()).Message;
            OnPropertyChanged(nameof(SyncStatus));
        }
        finally
        {
            IsSyncing = false;
        }
    }

    /// <summary>Opens the export window (HK-52).</summary>
    [RelayCommand(CanExecute = nameof(IsVaultUnlocked))]
    private void Export() => _backupWindows.ShowExport();

    /// <summary>Opens the import window (HK-52).</summary>
    [RelayCommand(CanExecute = nameof(IsVaultUnlocked))]
    private void Import() => _backupWindows.ShowImport();

    [RelayCommand]
    private void ResetHotkey()
    {
        _hotkey = HotkeyGesture.Default;
        OnPropertyChanged(nameof(HotkeyText));
        OnPropertyChanged(nameof(Hotkey));
        UpdateHotkeyMessage();
    }

    [RelayCommand]
    private void Save()
    {
        ErrorMessage = null;

        if (!_hotkeys.TryChange(_hotkey))
        {
            ErrorMessage = $"{_hotkey} is already used by another app. Pick another shortcut.";
            return;
        }

        if (StartWithWindows != ReadStartWithWindows())
        {
            try
            {
                _startup.SetEnabled(StartWithWindows);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
            {
                ErrorMessage = $"Windows did not allow changing \"Start with Windows\": {ex.Message}";
                return;
            }
        }

        try
        {
            _settings.Save(new AppSettings(_hotkey, ClipboardClearSeconds, AutoLockMinutes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"The settings could not be saved: {ex.Message}";
            return;
        }

        Completed?.Invoke(this, EventArgs.Empty);
    }

    private bool ReadStartWithWindows()
    {
        try
        {
            return _startup.IsEnabled;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }

    private void UpdateHotkeyMessage()
    {
        HotkeyMessage = _hotkey.UsesAltGr ? AltGrWarning : null;
        HotkeyMessageIsError = false;
    }
}
