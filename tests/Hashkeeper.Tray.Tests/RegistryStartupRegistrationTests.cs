using Hashkeeper.Tray.Services.Startup;
using Microsoft.Win32;

namespace Hashkeeper.Tray.Tests;

/// <summary>"Start with Windows": writes to a test key under HKCU, never to the real Run key.</summary>
public sealed class RegistryStartupRegistrationTests : IDisposable
{
    private readonly string _keyPath = $@"Software\Hashkeeper.Tests\{Guid.NewGuid():N}";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);

    [Fact]
    public void EnableAndDisable_WriteAndRemoveTheRunValue()
    {
        var registration = new RegistryStartupRegistration(_keyPath, "Hashkeeper", @"""C:\Apps\Hashkeeper.Tray.exe"" --autostart");
        Assert.False(registration.IsEnabled);

        registration.SetEnabled(true);

        Assert.True(registration.IsEnabled);
        using (var key = Registry.CurrentUser.OpenSubKey(_keyPath))
        {
            Assert.Equal(@"""C:\Apps\Hashkeeper.Tray.exe"" --autostart", key?.GetValue("Hashkeeper"));
        }

        registration.SetEnabled(false);

        Assert.False(registration.IsEnabled);
    }

    [Fact]
    public void Disable_WhenNeverEnabled_DoesNotThrow()
    {
        var registration = new RegistryStartupRegistration(_keyPath, "Hashkeeper", "x");

        registration.SetEnabled(false);

        Assert.False(registration.IsEnabled);
    }

    [Fact]
    public void BuildCommand_QuotesThePathAndAddsTheAutostartArgument()
    {
        Assert.Equal(
            @"""C:\Program Files\Hashkeeper\Hashkeeper.Tray.exe"" --autostart",
            RegistryStartupRegistration.BuildCommand(@"C:\Program Files\Hashkeeper\Hashkeeper.Tray.exe"));
        Assert.Throws<InvalidOperationException>(() => RegistryStartupRegistration.BuildCommand(null));
    }
}
