using Hashkeeper.Tray.Services.SearchBar;

namespace Hashkeeper.Tray.Tests;

public class WpfSearchBarWindowServiceTests
{
    [Fact]
    public void Toggle_WhileLocked_OpensTheUnlockWindowInsteadOfTheSearchBar()
    {
        var vaultWindows = new FakeVaultWindowService();
        using var service = new WpfSearchBarWindowService(
            new NoWindowsServiceProvider(), FakeVaultSession.WithVault("password1234"), vaultWindows);

        service.Toggle();

        Assert.Equal(1, vaultWindows.ShowCalls);
    }

    [Fact]
    public void Show_WhileLocked_OpensTheUnlockWindowInsteadOfTheSearchBar()
    {
        var vaultWindows = new FakeVaultWindowService();
        using var service = new WpfSearchBarWindowService(
            new NoWindowsServiceProvider(), new FakeVaultSession(), vaultWindows);

        service.Show();

        Assert.Equal(1, vaultWindows.ShowCalls);
    }

    // Fails the test if the service tries to create the search bar window while the vault is locked.
    private sealed class NoWindowsServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            throw new InvalidOperationException($"No window should be created, but {serviceType.Name} was requested.");
    }
}
