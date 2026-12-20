using System.Windows;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Hashkeeper.Tray.Services.AutoLock;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.Services.Sync;
using Hashkeeper.Tray.Services.Startup;
using Hashkeeper.Tray.Services.Vault;
using Hashkeeper.Tray.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Hashkeeper.Tray;

/// <summary>
/// Starts the app in the system tray: there is no main window, only the tray icon.
/// The app runs until it is shut down explicitly (e.g. "Exit" in the context menu).
/// </summary>
public partial class App : Application
{
    private IHost? _host;
    private TaskbarIcon? _trayIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Started by Windows at sign-in ("Start with Windows"): stay in the tray, locked, without a window.
        var autoStarted = e.Args.Any(IsAutoStartArgument);
        var builder = Host.CreateApplicationBuilder(e.Args.Where(a => !IsAutoStartArgument(a)).ToArray());
        builder.Services.AddTrayServices(builder.Configuration["VaultPath"]);
        _host = builder.Build();
        _host.Start();

        // Runs on the UI thread, so auto-locks close the windows from there (HK-49, HK-50).
        _host.Services.GetRequiredService<AutoLockService>().Start();

        _trayIcon = (TaskbarIcon)FindResource("TrayIcon");
        _trayIcon.DataContext = _host.Services.GetRequiredService<TrayIconViewModel>();

        // The icon is defined as a resource, not in a window, so it has to be created explicitly.
        // Efficiency mode stays off so the app reacts immediately to the tray menu and the hotkey.
        _trayIcon.ForceCreate(false);
        _host.Services.GetRequiredService<TrayNotificationService>().Icon = _trayIcon;

        RegisterSearchBarHotkey(_host.Services, _trayIcon);

        // First run: create the vault. Otherwise: ask for the Master Password right away.
        if (!autoStarted)
        {
            _host.Services.GetRequiredService<IVaultWindowService>().ShowCreateOrUnlock();
        }
    }

    private static bool IsAutoStartArgument(string arg) =>
        string.Equals(arg, RegistryStartupRegistration.AutoStartArgument, StringComparison.OrdinalIgnoreCase);

    /// <summary>Opens and closes the search bar with the shortcut from Settings (HK-19, HK-51).</summary>
    private static void RegisterSearchBarHotkey(IServiceProvider services, TaskbarIcon trayIcon)
    {
        var hotkeys = services.GetRequiredService<SearchBarHotkeyService>();
        if (!hotkeys.Start())
        {
            // Another app already uses the combination; the rest of Hashkeeper keeps working.
            var gesture = services.GetRequiredService<ISettingsService>().Current.Hotkey;
            trayIcon.ShowNotification(
                "Hashkeeper",
                $"{gesture} is already used by another app, so it cannot open the search bar. Pick another shortcut in Settings.",
                NotificationIcon.Warning);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Detach the view model first, so nothing can update the icon after it is released.
        if (_trayIcon is not null)
        {
            _trayIcon.DataContext = null;
            _trayIcon.Dispose();
        }

        // Disposing the host locks the vault, which clears the Vault Key from memory.
        if (_host is not null)
        {
            _host.StopAsync().GetAwaiter().GetResult();
            _host.Dispose();
        }

        base.OnExit(e);
    }
}
