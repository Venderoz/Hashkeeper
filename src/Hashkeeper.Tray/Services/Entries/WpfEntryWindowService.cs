using System.Windows;
using System.Windows.Threading;
using Hashkeeper.Tray.Services.Vault;
using Hashkeeper.Tray.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Services.Entries;

/// <summary>
/// Keeps at most one <see cref="QuickAddWindow"/> and one <see cref="VaultManagerWindow"/>, and closes
/// both when the vault locks, so no decrypted data stays on screen (HK-48).
/// </summary>
public sealed class WpfEntryWindowService : IEntryWindowService, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly IVaultSession _session;
    private readonly IVaultWindowService _vaultWindows;
    private QuickAddWindow? _quickAdd;
    private VaultManagerWindow? _vaultManager;

    public WpfEntryWindowService(IServiceProvider services, IVaultSession session, IVaultWindowService vaultWindows)
    {
        _services = services;
        _session = session;
        _vaultWindows = vaultWindows;
        _session.LockStateChanged += OnLockStateChanged;
    }

    public void ShowQuickAdd(string? name = null)
    {
        if (!_session.IsUnlocked)
        {
            _vaultWindows.ShowCreateOrUnlock();
            return;
        }

        if (_quickAdd is null)
        {
            var window = _services.GetRequiredService<QuickAddWindow>();
            window.Closed += (_, _) => _quickAdd = ReferenceEquals(_quickAdd, window) ? null : _quickAdd;
            _quickAdd = window;
        }

        _quickAdd.Prefill(name);
        Activate(_quickAdd);
    }

    public void ShowVaultManager(Guid? entryId = null)
    {
        if (!_session.IsUnlocked)
        {
            _vaultWindows.ShowCreateOrUnlock();
            return;
        }

        if (_vaultManager is null)
        {
            var window = _services.GetRequiredService<VaultManagerWindow>();
            window.Closed += (_, _) => _vaultManager = ReferenceEquals(_vaultManager, window) ? null : _vaultManager;
            _vaultManager = window;
        }

        _vaultManager.ShowEntry(entryId);
        Activate(_vaultManager);
    }

    public void Dispose() => _session.LockStateChanged -= OnLockStateChanged;

    private static void Activate(Window window)
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    // May be raised on a background thread (unlock and lock run off the UI thread).
    private void OnLockStateChanged(object? sender, EventArgs e)
    {
        if (_session.IsUnlocked)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (dispatcher.CheckAccess())
        {
            CloseAll();
        }
        else
        {
            dispatcher.BeginInvoke(CloseAll, DispatcherPriority.Normal);
        }
    }

    private void CloseAll()
    {
        _quickAdd?.Close();
        _vaultManager?.Close();
    }
}
