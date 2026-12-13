using Hashkeeper.Tray.Services;
using Hashkeeper.Tray.Services.AutoLock;
using Hashkeeper.Tray.Services.Clipboard;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.Services.Passwords;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Startup;
using Hashkeeper.Tray.Services.Storage;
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

        // Auto-lock after inactivity (HK-49) and on Windows lock, sign-out and sleep (HK-50).
        // Idle time from configuration (--AutoLock:IdleMinutes=5) until the settings window exists (HK-51).
        services.AddSingleton(sp => AutoLockOptions.FromMinutes(
            sp.GetService<IConfiguration>()?.GetValue<double?>("AutoLock:IdleMinutes")));
        services.AddSingleton<IIdleTimeSource, Win32IdleTimeSource>();
        services.AddSingleton<ISystemLockEvents, WindowsSystemLockEvents>();
        services.AddSingleton<AutoLockService>();

        // Entries (HK-39): the only place that encrypts, decrypts and parses entries.
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IVaultEntryService, VaultEntryService>();
        services.AddSingleton<IPasswordGenerator, PasswordGenerator>();

        // Quick Add and Vault Manager: one window each, closed when the vault locks (HK-48).
        services.AddSingleton<IEntryWindowService, WpfEntryWindowService>();

        // Search bar: the hotkey (HK-19) opens it, the search and clipboard services (HK-40, HK-41) fill it.
        // The hotkey owns a hidden message window; disposing it on shutdown unregisters the hotkey.
        services.AddSingleton<IGlobalHotkey, Win32GlobalHotkey>();
        services.AddSingleton<ISearchBarWindowService, WpfSearchBarWindowService>();
        services.AddSingleton<ISearchIndexService, SearchIndexService>();
        services.AddSingleton<ISearchBarVaultService, SearchBarVaultService>();
        services.AddSingleton<IClipboardService, WpfClipboardService>();

        // "Start with Windows" in the tray menu.
        services.AddSingleton<IStartupRegistration, RegistryStartupRegistration>();

        // View models
        services.AddSingleton<TrayIconViewModel>();
        services.AddTransient<CreateVaultViewModel>();
        services.AddTransient<UnlockViewModel>();
        services.AddTransient<SearchBarViewModel>();
        services.AddTransient<QuickAddViewModel>();
        services.AddTransient<VaultManagerViewModel>();
        services.AddTransient<DeleteVaultViewModel>();

        // Windows: the create and unlock windows are new each time; the search bar service keeps
        // one SearchBarWindow, hides it instead of closing it, and replaces it after the vault locks.
        services.AddTransient<CreateVaultWindow>();
        services.AddTransient<UnlockWindow>();
        services.AddTransient<SearchBarWindow>();
        services.AddTransient<QuickAddWindow>();
        services.AddTransient<VaultManagerWindow>();
        services.AddTransient<DeleteVaultWindow>();

        return services;
    }
}
