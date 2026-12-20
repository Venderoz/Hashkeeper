using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.Services.Sync;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>State and commands of the tray icon and its context menu.</summary>
/// <remarks>
/// Disposing unsubscribes from the vault session. The container disposes this view model before the
/// session (reverse creation order), so locking the vault on exit no longer updates the released tray icon.
///
/// Resolving ISearchIndexService here creates its singleton at application startup,
/// before the user unlocks the vault. The service can therefore observe the unlock
/// event and build the index immediately, rather than waiting for the popup to open.
/// </remarks>
public sealed partial class TrayIconViewModel : ObservableObject, IDisposable
{
    private readonly IShutdownService _shutdownService;
    private readonly ISettingsWindowService _settingsWindow;
    private readonly ISettingsService _settings;
    private readonly ISyncService _sync;
    private readonly INotificationService _notifications;
    private readonly IVaultSession _session;
    private readonly ISearchBarWindowService _searchBar;
    private readonly ISearchIndexService _searchIndex;
    private readonly IEntryWindowService _entryWindows;
    private readonly IVaultWindowService _vaultWindows;

    public TrayIconViewModel(
        IShutdownService shutdownService,
        ISettingsWindowService settingsWindow,
        ISettingsService settings,
        ISyncService sync,
        INotificationService notifications,
        IVaultSession session,
        ISearchBarWindowService searchBar,
        ISearchIndexService searchIndex,
        IEntryWindowService entryWindows,
        IVaultWindowService vaultWindows)
    {
        _shutdownService = shutdownService;
        _settingsWindow = settingsWindow;
        _settings = settings;
        _sync = sync;
        _notifications = notifications;
        _settings.Changed += OnSettingsChanged;
        _session = session;
        _searchBar = searchBar;
        _searchIndex = searchIndex;
        _entryWindows = entryWindows;
        _vaultWindows = vaultWindows;

        // May be raised on a background thread; WPF marshals property-change notifications for bindings.
        _session.LockStateChanged += OnLockStateChanged;

        // Fallback for cases where the tray view model is created after unlocking.
        _searchIndex.EnsureBuildStarted();
    }

    public void Dispose()
    {
        _session.LockStateChanged -= OnLockStateChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(SearchHotkeyText));

    private void OnLockStateChanged(object? sender, EventArgs e) => RefreshLockState();

    public bool IsUnlocked => _session.IsUnlocked;

    public bool IsLocked => !_session.IsUnlocked;

    public string ToolTipText => IsUnlocked ? "Hashkeeper – unlocked" : "Hashkeeper – locked";

    /// <summary>Menu text for opening the vault: create it on first run, otherwise unlock it.</summary>
    public string OpenVaultHeader => _session.VaultExists ? "Unlock vault…" : "Create vault…";

    /// <summary>The search bar shortcut, shown next to "Search…" in the menu (changeable in Settings, HK-51).</summary>
    public string SearchHotkeyText => _settings.Current.Hotkey.ToString();

    [RelayCommand]
    private void OpenSettings() => _settingsWindow.Show();

    /// <summary>"Sync now" in the menu: runs cloud sync and reports the result as a notification.</summary>
    [RelayCommand]
    private async Task SyncNowAsync()
    {
        var result = await _sync.SyncNowAsync();
        _notifications.Show(result.Message, isWarning: !result.Succeeded);
    }

    /// <summary>
    /// Opens the search bar if the vault is unlocked, otherwise the create or unlock window
    /// (also bound to a left click on the icon).
    /// </summary>
    [RelayCommand]
    private void OpenVault()
    {
        _searchIndex.EnsureBuildStarted();
        _searchBar.Show();
    }

    [RelayCommand]
    private void AddEntry() => _entryWindows.ShowQuickAdd();

    [RelayCommand]
    private void OpenVaultManager() => _entryWindows.ShowVaultManager();

    [RelayCommand]
    private void LockVault() => _session.Lock();

    [RelayCommand]
    private void DeleteVault() => _vaultWindows.ShowDeleteVault();

    [RelayCommand]
    private void Exit() => _shutdownService.Shutdown();

    private void RefreshLockState()
    {
        OnPropertyChanged(nameof(IsUnlocked));
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(ToolTipText));
        OnPropertyChanged(nameof(OpenVaultHeader));
    }
}
