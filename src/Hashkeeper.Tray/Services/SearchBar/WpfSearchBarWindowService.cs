using Hashkeeper.Tray.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hashkeeper.Tray.Services.SearchBar;

/// <summary>
/// Keeps one <see cref="SearchBarWindow"/> and hides it instead of closing it, so the bar opens
/// instantly on the next hotkey press.
/// </summary>
public sealed class WpfSearchBarWindowService(IServiceProvider services) : ISearchBarWindowService
{
    private SearchBarWindow? _window;

    public void Toggle()
    {
        if (_window is { IsVisible: true })
        {
            _window.Hide();
            return;
        }

        if (_window is null)
        {
            // Normally the window is only hidden; it is closed only on exit or with Alt+F4.
            _window = services.GetRequiredService<SearchBarWindow>();
            _window.Closed += (_, _) => _window = null;
        }

        _window.ShowAndFocus();
    }
}
