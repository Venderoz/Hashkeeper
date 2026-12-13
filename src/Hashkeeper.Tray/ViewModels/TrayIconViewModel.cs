using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Startup;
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
    private readonly IStartupRegistration _startup;
    private readonly IVaultSession _session;
    private readonly ISearchBarWindowService _searchBar;
    private readonly ISearchIndexService _searchIndex;
    private readonly IEntryWindowService _entryWindows;
    private readonly IVaultWindowService _vaultWindows;

    public TrayIconViewModel(
        IShutdownService shutdownService,
        IStartupRegistration startup,
        IVaultSession session,
        ISearchBarWindowService searchBar,
        ISearchIndexService searchIndex,
        IEntryWindowService entryWindows,
        IVaultWindowService vaultWindows)
    {
        _shutdownService = shutdownService;
        _startup = startup;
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

    public void Dispose() => _session.LockStateChanged -= OnLockStateChanged;

    private void OnLockStateChanged(object? sender, EventArgs e) => RefreshLockState();

    public bool IsUnlocked => _session.IsUnlocked;

    public bool IsLocked => !_session.IsUnlocked;

    public string ToolTipText => IsUnlocked ? "Hashkeeper – unlocked" : "Hashkeeper – locked";

    /// <summary>Menu text for opening the vault: create it on first run, otherwise unlock it.</summary>
    public string OpenVaultHeader => _session.VaultExists ? "Unlock vault…" : "Create vault…";

    /// <summary>"Start with Windows" in the menu: registers the app to start at sign-in, locked in the tray.</summary>
    public bool StartWithWindows
    {
        get => _startup.IsEnabled;
        set
        {
            if (value == _startup.IsEnabled)
            {
                return;
            }

            try
            {
                _startup.SetEnabled(value);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
            {
                // Windows refused the change; the check mark below shows the real state again.
            }

            OnPropertyChanged();
        }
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
