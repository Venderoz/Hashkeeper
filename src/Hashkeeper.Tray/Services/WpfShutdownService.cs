using System.Windows;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Services;

public sealed class WpfShutdownService : IShutdownService
{
    private readonly IVaultWindowService _windows;

    public WpfShutdownService(IVaultWindowService windows)
    {
        _windows = windows;
    }

    public void Shutdown()
    {
        _windows.CloseForShutdown();
        Application.Current.Shutdown();
    }
}
