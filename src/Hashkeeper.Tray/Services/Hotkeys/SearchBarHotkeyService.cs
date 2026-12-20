using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Settings;

namespace Hashkeeper.Tray.Services.Hotkeys;

/// <summary>
/// Opens and closes the search bar with the global shortcut from the settings (HK-19, HK-51),
/// and switches to a new combination without a restart.
/// </summary>
public sealed class SearchBarHotkeyService(IGlobalHotkey hotkey, ISearchBarWindowService searchBar, ISettingsService settings)
{
    private bool _started;
    private HotkeyGesture? _suspended;

    /// <summary>The combination that currently opens the search bar, or <see langword="null"/> if none could be registered.</summary>
    public HotkeyGesture? Active => hotkey.Registered;

    /// <summary>Registers the saved combination. Call once, on the UI thread.</summary>
    /// <returns><see langword="false"/> if another app already uses it; the rest of Hashkeeper keeps working.</returns>
    public bool Start()
    {
        if (!_started)
        {
            _started = true;
            hotkey.Pressed += (_, _) => searchBar.Toggle();
        }

        return hotkey.TryRegister(settings.Current.Hotkey);
    }

    /// <summary>
    /// Releases the shortcut while the user types a new one in Settings; otherwise pressing the current
    /// combination would open the search bar instead of reaching the field.
    /// </summary>
    public void Suspend()
    {
        if (hotkey.Registered is { } active)
        {
            _suspended = active;
            hotkey.Unregister();
        }
    }

    /// <summary>Takes the shortcut back after <see cref="Suspend"/>, unless another one was registered meanwhile.</summary>
    public void Resume()
    {
        if (_suspended is { } suspended && hotkey.Registered is null)
        {
            hotkey.TryRegister(suspended);
        }

        _suspended = null;
    }

    /// <summary>Switches to <paramref name="gesture"/>, keeping the old combination if Windows refuses the new one.</summary>
    /// <returns><see langword="false"/> if another app already uses <paramref name="gesture"/>.</returns>
    public bool TryChange(HotkeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);

        var previous = hotkey.Registered ?? _suspended;
        if (gesture == previous)
        {
            return true;
        }

        if (hotkey.TryRegister(gesture))
        {
            return true;
        }

        // TryRegister released the old combination first; take it back.
        if (previous is not null)
        {
            hotkey.TryRegister(previous);
        }

        return false;
    }
}
