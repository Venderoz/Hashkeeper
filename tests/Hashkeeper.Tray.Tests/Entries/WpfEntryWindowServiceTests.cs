using Hashkeeper.Tray.Services.Entries;

namespace Hashkeeper.Tray.Tests.Entries;

public class WpfEntryWindowServiceTests
{
    [Fact]
    public void WhileLocked_QuickAddAndVaultManagerOpenTheUnlockWindowInstead()
    {
        var vaultWindows = new FakeVaultWindowService();
        using var service = new WpfEntryWindowService(
            new NoWindowsServiceProvider(), FakeVaultSession.WithVault("password1234"), vaultWindows);

        service.ShowQuickAdd("Netflix");
        service.ShowVaultManager(Guid.NewGuid());

        Assert.Equal(2, vaultWindows.ShowCalls);
    }

    // Fails the test if the service tries to create a window while the vault is locked.
    private sealed class NoWindowsServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            throw new InvalidOperationException($"No window should be created, but {serviceType.Name} was requested.");
    }
}
