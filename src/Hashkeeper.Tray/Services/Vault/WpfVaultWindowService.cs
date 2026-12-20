using System.Windows;
using Hashkeeper.Tray.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Services.Vault;

/// <summary>
/// Shows <see cref="CreateVaultWindow"/> or <see cref="UnlockWindow"/>, one at a time,
/// and <see cref="DeleteVaultWindow"/> (HK-73).
/// </summary>
public sealed class WpfVaultWindowService(IServiceProvider services, IVaultSession session) : IVaultWindowService
{
    private Window? _openWindow;
    private DeleteVaultWindow? _deleteWindow;
    private ChangePasswordWindow? _changePasswordWindow;

    public void ShowCreateOrUnlock()
    {
        if (_openWindow is not null)
        {
            _openWindow.Activate();
            return;
        }

        if (session.IsUnlocked)
        {
            return;
        }

        Window window = session.VaultExists
            ? services.GetRequiredService<UnlockWindow>()
            : services.GetRequiredService<CreateVaultWindow>();

        window.Closed += (_, _) => _openWindow = null;
        _openWindow = window;
        window.Show();
        window.Activate();
    }

    public void ShowChangePassword()
    {
        if (_changePasswordWindow is not null)
        {
            _changePasswordWindow.Activate();
            return;
        }

        if (!session.IsUnlocked)
        {
            return;
        }

        var window = services.GetRequiredService<ChangePasswordWindow>();
        window.Closed += (_, _) => _changePasswordWindow = null;
        _changePasswordWindow = window;
        window.Show();
        window.Activate();
    }

    public void ShowDeleteVault()
    {
        if (_deleteWindow is not null)
        {
            _deleteWindow.Activate();
            return;
        }

        if (!session.IsUnlocked)
        {
            return;
        }

        var window = services.GetRequiredService<DeleteVaultWindow>();
        window.Closed += (_, _) =>
        {
            _deleteWindow = null;

            // The vault is gone: offer to start over, as on first run.
            if (window.Deleted)
            {
                ShowCreateOrUnlock();
            }
        };
        _deleteWindow = window;
        window.Show();
        window.Activate();
    }
}
