using System.IO;
using Hashkeeper.Tray.Services;
using Hashkeeper.Tray.Services.AutoLock;
using Hashkeeper.Tray.Services.ExportImport;
using Hashkeeper.Tray.Services.Clipboard;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.Services.Passwords;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Startup;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Sync;
using Hashkeeper.Tray.Services.Vault;
using Hashkeeper.Tray.ViewModels;
using Hashkeeper.Tray.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray;

/// <summary>Registers the Tray app's services, view models and windows.</summary>
public static class ServiceCollectionExtensions
{
    /// <param name="services">The service collection.</param>
    /// <param name="vaultFilePath">
    /// Vault file to use instead of <see cref="LocalVaultStore.DefaultFilePath"/>, e.g. for manual testing
    /// (<c>--VaultPath=C:\temp\test.db</c> on the command line).
    /// </param>
    public static IServiceCollection AddTrayServices(this IServiceCollection services, string? vaultFilePath = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var vaultPath = string.IsNullOrWhiteSpace(vaultFilePath)
            ? LocalVaultStore.DefaultFilePath
            : vaultFilePath;

        // Core services
        services.AddSingleton<IShutdownService, WpfShutdownService>();
        services.AddSingleton<ILocalVaultStore>(_ => new LocalVaultStore(vaultPath));

        // Holds the Vault Key while unlocked; the container disposes it on shutdown, which clears the key.
        services.AddSingleton<IVaultSession, VaultSession>();
        services.AddSingleton<IVaultWindowService, WpfVaultWindowService>();

        // Settings (HK-51): settings.json next to the vault, so a test vault (--VaultPath) has its own.
        var settingsPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(vaultPath)) ?? ".", "settings.json");
        services.AddSingleton<ISettingsService>(_ => new JsonSettingsService(settingsPath));
        services.AddSingleton<ISettingsWindowService, WpfSettingsWindowService>();

        // Auto-lock after inactivity (HK-49) and on Windows lock, sign-out and sleep (HK-50).
        // The idle time comes from Settings; --AutoLock:IdleMinutes=5 on the command line overrides it (tests).
        services.AddSingleton<IIdleTimeSource, Win32IdleTimeSource>();
        services.AddSingleton<ISystemLockEvents, WindowsSystemLockEvents>();
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<ISettingsService>();
            var overrideMinutes = sp.GetService<IConfiguration>()?.GetValue<double?>("AutoLock:IdleMinutes");
            Func<TimeSpan> timeout = overrideMinutes is null
                ? () => settings.Current.AutoLockTimeout
                : () => AutoLockOptions.FromMinutes(overrideMinutes).IdleTimeout;
            return new AutoLockService(
                sp.GetRequiredService<IVaultSession>(),
                sp.GetRequiredService<IIdleTimeSource>(),
                sp.GetRequiredService<ISystemLockEvents>(),
                timeout,
                sp.GetRequiredService<TimeProvider>());
        });

        // Entries (HK-39): the only place that encrypts, decrypts and parses entries.
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IVaultEntryService, VaultEntryService>();
        services.AddSingleton<IPasswordGenerator, PasswordGenerator>();

        // Cloud sync: a placeholder until the sync client exists; swap UnavailableSyncService for it here.
        services.AddSingleton<ISyncService, UnavailableSyncService>();
        services.AddSingleton<TrayNotificationService>();
        services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<TrayNotificationService>());

        // Encrypted export and import (HK-52).
        services.AddSingleton<IVaultBackupService, VaultBackupService>();
        services.AddSingleton<IFileDialogService, WpfFileDialogService>();
        services.AddSingleton<IBackupWindowService, WpfBackupWindowService>();

        // Quick Add and Vault Manager: one window each, closed when the vault locks (HK-48).
        services.AddSingleton<IEntryWindowService, WpfEntryWindowService>();

        // Search bar: the hotkey (HK-19) opens it, the search and clipboard services (HK-40, HK-41) fill it.
        // The hotkey owns a hidden message window; disposing it on shutdown unregisters the hotkey.
        services.AddSingleton<IGlobalHotkey, Win32GlobalHotkey>();
        services.AddSingleton<ISearchBarWindowService, WpfSearchBarWindowService>();
        services.AddSingleton<ISearchIndexService, SearchIndexService>();
        services.AddSingleton<ISearchBarVaultService, SearchBarVaultService>();
        services.AddSingleton<SearchBarHotkeyService>();

        // Clears copies after the delay from Settings, read at each copy (HK-42, HK-51).
        services.AddSingleton<IClipboardService>(sp =>
        {
            var settings = sp.GetRequiredService<ISettingsService>();
            return new WpfClipboardService(
                System.Windows.Application.Current?.Dispatcher ?? System.Windows.Threading.Dispatcher.CurrentDispatcher,
                () => settings.Current.ClipboardClearDelay);
        });

        // "Start with Windows" in the tray menu.
        services.AddSingleton<IStartupRegistration, RegistryStartupRegistration>();

        // View models
        services.AddSingleton<TrayIconViewModel>();
        services.AddTransient<CreateVaultViewModel>();
        services.AddTransient<UnlockViewModel>();
        services.AddTransient<SearchBarViewModel>();
        services.AddTransient<QuickAddViewModel>();
        services.AddTransient<VaultManagerViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<ChangePasswordViewModel>();
        services.AddTransient<ExportViewModel>();
        services.AddTransient<ImportViewModel>();
        services.AddTransient<DeleteVaultViewModel>();

        // Windows: the create and unlock windows are new each time; the search bar service keeps
        // one SearchBarWindow, hides it instead of closing it, and replaces it after the vault locks.
        services.AddTransient<CreateVaultWindow>();
        services.AddTransient<UnlockWindow>();
        services.AddTransient<SearchBarWindow>();
        services.AddTransient<QuickAddWindow>();
        services.AddTransient<VaultManagerWindow>();
        services.AddTransient<SettingsWindow>();
        services.AddTransient<ChangePasswordWindow>();
        services.AddTransient<ExportWindow>();
        services.AddTransient<ImportWindow>();
        services.AddTransient<DeleteVaultWindow>();

        return services;
    }
}
