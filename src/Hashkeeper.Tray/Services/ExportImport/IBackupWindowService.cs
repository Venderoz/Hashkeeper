using System.Windows;
using Hashkeeper.Tray.Services.Vault;
using Hashkeeper.Tray.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Services.ExportImport;

/// <summary>Opens the export and import windows (HK-52); both need the vault unlocked.</summary>
public interface IBackupWindowService
{
    void ShowExport();

    void ShowImport();
}

/// <summary>One export and one import window at a time; nothing opens while the vault is locked.</summary>
public sealed class WpfBackupWindowService(IServiceProvider services, IVaultSession session) : IBackupWindowService
{
    private Window? _export;
    private Window? _import;

    public void ShowExport() => Show<ExportWindow>(ref _export);

    public void ShowImport() => Show<ImportWindow>(ref _import);

    private void Show<TWindow>(ref Window? field)
        where TWindow : Window
    {
        if (field is not null)
        {
            field.Activate();
            return;
        }

        if (!session.IsUnlocked)
        {
            return;
        }

        var window = services.GetRequiredService<TWindow>();
        if (typeof(TWindow) == typeof(ExportWindow))
        {
            window.Closed += (_, _) => _export = null;
        }
        else
        {
            window.Closed += (_, _) => _import = null;
        }

        field = window;
        window.Show();
        window.Activate();
    }
}
