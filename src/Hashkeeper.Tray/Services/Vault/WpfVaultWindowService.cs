
using System;
using System.Windows;
using System.Windows.Threading;
using Hashkeeper.Tray.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Services.Vault;

/// <summary>
/// Manages CreateVaultWindow, UnlockWindow and SearchBarWindow.
/// Only one instance of each window is maintained at a time.
/// </summary>
public sealed class WpfVaultWindowService : IVaultWindowService, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly IVaultSession _session;

    private Window? _vaultWindow;
    private SearchBarWindow? _searchBarWindow;
    private bool _allowSearchBarClose;

    public WpfVaultWindowService(
        IServiceProvider services,
        IVaultSession session)
    {
        _services = services;
        _session = session;

        session.LockStateChanged += OnLockStateChanged;
    }

    /// <summary>
    /// Opens SearchBar if unlocked; otherwise opens Create/Unlock.
    /// </summary>
    public void ShowCreateOrUnlock()
    {
        if (_session.IsUnlocked)
        {
            ShowSearchBar();
            return;
        }

        // Bring an existing Create/Unlock window to the foreground.
        if (_vaultWindow is not null)
        {
            ShowAndActivate(_vaultWindow);
            return;
        }

        Window window = _session.VaultExists
            ? _services.GetRequiredService<UnlockWindow>()
            : _services.GetRequiredService<CreateVaultWindow>();

        _vaultWindow = window;

        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_vaultWindow, window))
            {
                _vaultWindow = null;
            }
        };

        ShowAndActivate(window);
    }

    /// <summary>
    /// Shows the existing SearchBar or creates a new instance.
    /// </summary>
    private void ShowSearchBar()
    {
        // Protect against the vault being locked immediately before opening.
        if (!_session.IsUnlocked)
        {
            ShowCreateOrUnlock();
            return;
        }

        if (_searchBarWindow is not null)
        {
            ShowAndActivate(_searchBarWindow);
            return;
        }

        var window = _services.GetRequiredService<SearchBarWindow>();

        // Clicking X hides the window instead of closing it.
        window.Closing += (_, e) =>
        {
            if (!_allowSearchBarClose)
            {
                e.Cancel = true;
                window.Hide();
            }
        };

        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_searchBarWindow, window))
            {
                _searchBarWindow = null;
            }
        };

        _searchBarWindow = window;

        ShowAndActivate(window);
    }

    /// <summary>
    /// Shows and activates a window, restoring it if minimized.
    /// </summary>
    private static void ShowAndActivate(Window window)
    {
        if (!window.IsVisible)
        {
            window.Show();
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        window.Focus();
    }

    /// <summary>
    /// Responds to vault locking.
    /// SearchBar must not remain accessible after the vault is locked.
    /// </summary>
    private void OnLockStateChanged(object? sender, EventArgs e)
    {
        if (_session.IsUnlocked)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;

        if (dispatcher is null ||
            dispatcher.HasShutdownStarted ||
            dispatcher.HasShutdownFinished)
        {
            return;
        }

        if (dispatcher.CheckAccess())
        {
            CloseSearchBar();
        }
        else
        {
            dispatcher.BeginInvoke(
                new Action(CloseSearchBar),
                DispatcherPriority.Normal);
        }
    }

    /// <summary>
    /// Permanently closes SearchBar and disposes its ViewModel.
    /// Used when locking the vault.
    /// </summary>
    private void CloseSearchBar()
    {
        var window = _searchBarWindow;

        if (window is null)
        {
            return;
        }

        _allowSearchBarClose = true;

        try
        {
            if (window.DataContext is IDisposable disposable)
            {
                disposable.Dispose();
            }

            window.Close();
        }
        finally
        {
            _searchBarWindow = null;
            _allowSearchBarClose = false;
        }
    }

    /// <summary>
    /// Permanently closes all managed windows before application shutdown.
    /// </summary>
    public void CloseForShutdown()
    {
        _allowSearchBarClose = true;

        try
        {
            if (_searchBarWindow?.DataContext is IDisposable disposable)
            {
                disposable.Dispose();
            }

            _searchBarWindow?.Close();
            _vaultWindow?.Close();
        }
        finally
        {
            _searchBarWindow = null;
            _vaultWindow = null;
            _allowSearchBarClose = false;
        }
    }

    public void Dispose()
    {
        _session.LockStateChanged -= OnLockStateChanged;
    }
}
