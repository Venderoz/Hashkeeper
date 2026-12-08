using System.Windows;
using System.Windows.Threading;
using Hashkeeper.Tray.Services.Vault;
using Hashkeeper.Tray.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Services.SearchBar;

/// <summary>
/// Keeps one <see cref="SearchBarWindow"/> and hides it instead of closing it, so the bar opens
/// instantly on the next hotkey press.
/// </summary>
/// <remarks>
/// While the vault is locked the bar is never shown: the create or unlock window opens instead.
/// When the vault locks, the bar is closed and its view model disposed, so the search results
/// (entry names and URLs) do not stay in memory; the next unlock gets a fresh window.
/// </remarks>
public sealed class WpfSearchBarWindowService : ISearchBarWindowService, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly IVaultSession _session;
    private readonly IVaultWindowService _vaultWindows;
    private SearchBarWindow? _window;

    public WpfSearchBarWindowService(IServiceProvider services, IVaultSession session, IVaultWindowService vaultWindows)
    {
        _services = services;
        _session = session;
        _vaultWindows = vaultWindows;
        _session.LockStateChanged += OnLockStateChanged;
    }

    public void Toggle()
    {
        if (_window is { IsVisible: true })
        {
            _window.Hide();
            return;
        }

        Show();
    }

    public void Show()
    {
        if (!_session.IsUnlocked)
        {
            _vaultWindows.ShowCreateOrUnlock();
            return;
        }

        if (_window is null)
        {
            // Normally the window is only hidden; it is closed on lock, on exit or with Alt+F4.
            var window = _services.GetRequiredService<SearchBarWindow>();
            window.Closed += (_, _) =>
            {
                (window.DataContext as IDisposable)?.Dispose();
                if (ReferenceEquals(_window, window))
                {
                    _window = null;
                }
            };
            _window = window;
        }

        _window.ShowAndFocus();
    }

    public void Dispose() => _session.LockStateChanged -= OnLockStateChanged;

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
            CloseWindow();
        }
        else
        {
            dispatcher.BeginInvoke(CloseWindow, DispatcherPriority.Normal);
        }
    }

    private void CloseWindow() => _window?.Close();
}
