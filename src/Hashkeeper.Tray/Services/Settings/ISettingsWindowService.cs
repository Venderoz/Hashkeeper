using Hashkeeper.Tray.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Services.Settings;

/// <summary>Opens the Settings window (HK-51).</summary>
public interface ISettingsWindowService
{
    /// <summary>Shows the window, or brings the open one to the front. Works while the vault is locked too.</summary>
    void Show();
}

/// <summary>Keeps one <see cref="SettingsWindow"/> at a time.</summary>
public sealed class WpfSettingsWindowService(IServiceProvider services) : ISettingsWindowService
{
    private SettingsWindow? _window;

    public void Show()
    {
        if (_window is null)
        {
            _window = services.GetRequiredService<SettingsWindow>();
            _window.Closed += (_, _) => _window = null;
        }

        _window.Show();
        _window.Activate();
    }
}
