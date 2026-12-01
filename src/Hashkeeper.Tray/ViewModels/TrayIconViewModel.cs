using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>State and commands of the tray icon and its context menu.</summary>
/// <remarks>
/// Resolving ISearchIndexService here creates its singleton at application startup,
/// before the user unlocks the vault. The service can therefore observe the unlock
/// event and build the index immediately, rather than waiting for the popup to open.
/// </remarks>
public sealed partial class TrayIconViewModel : ObservableObject, IDisposable
{
    private readonly IShutdownService _shutdownService;
    private readonly IVaultSession _session;
    private readonly IVaultWindowService _windows;
    private readonly ISearchIndexService _searchIndex;

    public TrayIconViewModel(
        IShutdownService shutdownService,
        IVaultSession session,
        IVaultWindowService windows,
        ISearchIndexService searchIndex)
    {
        _shutdownService = shutdownService;
        _session = session;
        _windows = windows;
        _searchIndex = searchIndex;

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

    /// <summary>Opens SearchBar if unlocked; otherwise opens the create or unlock window.</summary>
    [RelayCommand]
    private void OpenVault()
    {
        _searchIndex.EnsureBuildStarted();
        _windows.ShowCreateOrUnlock();
    }

    [RelayCommand]
    private void LockVault() => _session.Lock();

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
