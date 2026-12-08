using System.IO;
using Hashkeeper.Tray.Services;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Vault;
using Hashkeeper.Tray.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Tests;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddTrayServices_ResolvesTrayIconViewModel()
    {
        using var provider = BuildProvider();

        Assert.NotNull(provider.GetRequiredService<TrayIconViewModel>());
    }

    [Fact]
    public void AddTrayServices_RegistersWpfShutdownService()
    {
        using var provider = BuildProvider();

        Assert.IsType<WpfShutdownService>(provider.GetRequiredService<IShutdownService>());
    }

    [Fact]
    public void AddTrayServices_TrayIconViewModelIsSingleton()
    {
        using var provider = BuildProvider();

        Assert.Same(
            provider.GetRequiredService<TrayIconViewModel>(),
            provider.GetRequiredService<TrayIconViewModel>());
    }

    [Fact]
    public void AddTrayServices_UsesDefaultVaultPath()
    {
        using var provider = BuildProvider();

        Assert.Equal(LocalVaultStore.DefaultFilePath, provider.GetRequiredService<ILocalVaultStore>().FilePath);
    }

    [Fact]
    public void AddTrayServices_CanOverrideVaultPath()
    {
        var path = Path.Combine(Path.GetTempPath(), "hashkeeper-tests", "override.db");
        using var provider = new ServiceCollection().AddTrayServices(path).BuildServiceProvider();

        Assert.Equal(path, provider.GetRequiredService<ILocalVaultStore>().FilePath);
    }

    [Fact]
    public void AddTrayServices_VaultSessionIsSingleton_WindowViewModelsAreTransient()
    {
        using var provider = BuildProvider();

        Assert.Same(provider.GetRequiredService<IVaultSession>(), provider.GetRequiredService<IVaultSession>());
        Assert.NotSame(provider.GetRequiredService<UnlockViewModel>(), provider.GetRequiredService<UnlockViewModel>());
        Assert.NotSame(provider.GetRequiredService<CreateVaultViewModel>(), provider.GetRequiredService<CreateVaultViewModel>());
    }

    [Fact]
    public void AddTrayServices_RegistersWin32GlobalHotkey_AsSingleton()
    {
        using var provider = BuildProvider();

        var hotkey = provider.GetRequiredService<IGlobalHotkey>();

        Assert.IsType<Win32GlobalHotkey>(hotkey);
        Assert.Same(hotkey, provider.GetRequiredService<IGlobalHotkey>());
        Assert.Null(hotkey.Registered);
    }

    [Fact]
    public void AddTrayServices_SearchBarServiceIsSingleton_ViewModelIsTransient()
    {
        using var provider = BuildProvider();

        Assert.IsType<WpfSearchBarWindowService>(provider.GetRequiredService<ISearchBarWindowService>());
        Assert.Same(provider.GetRequiredService<ISearchBarWindowService>(), provider.GetRequiredService<ISearchBarWindowService>());
        Assert.NotSame(provider.GetRequiredService<SearchBarViewModel>(), provider.GetRequiredService<SearchBarViewModel>());
    }

    // Regression: exiting while unlocked locked the vault during disposal, and the tray view model then
    // updated the already released tray icon (ObjectDisposedException "TrayIcon is disposed").
    [Fact]
    public async Task DisposingTheContainer_WhileUnlocked_DoesNotNotifyTheTrayIcon()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "hashkeeper-tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(directory);

        IVaultSession session;

        try
        {
            using (var provider = new ServiceCollection()
                .AddTrayServices(Path.Combine(directory, "vault.db"))
                .BuildServiceProvider())
            {
                var viewModel = provider.GetRequiredService<TrayIconViewModel>();
                session = provider.GetRequiredService<IVaultSession>();

                var searchIndex = provider.GetRequiredService<ISearchIndexService>();

                // Unlock the vault.
                session.CreateVault("correct horse battery");
                Assert.True(session.IsUnlocked);

                // Wait until background indexing has completed.
                await searchIndex.EnsureReadyAsync();

                // Any notification after disposal should fail the test.
                viewModel.PropertyChanged += (_, _) =>
                    throw new ObjectDisposedException("TrayIcon");
            }

            // The container has been disposed.
            Assert.False(session.IsUnlocked);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    // ValidateOnBuild catches missing registrations for every service, not only the ones resolved here.
    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddTrayServices()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
}
