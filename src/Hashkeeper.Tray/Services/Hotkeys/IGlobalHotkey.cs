namespace Hashkeeper.Tray.Services.Hotkeys;

/// <summary>A system-wide hotkey that works while any other application is in the foreground.</summary>
/// <remarks>Keeps view models and services free of Win32 calls, so they can be unit-tested.</remarks>
public interface IGlobalHotkey
{
    /// <summary>Raised on the UI thread when the registered hotkey is pressed.</summary>
    event EventHandler? Pressed;

    /// <summary>The currently registered combination, or <see langword="null"/> if none is registered.</summary>
    HotkeyGesture? Registered { get; }

    /// <summary>Registers <paramref name="gesture"/>, replacing the previously registered combination.</summary>
    /// <returns><see langword="false"/> if another application already uses the combination.</returns>
    /// <remarks>Call on the UI thread.</remarks>
    bool TryRegister(HotkeyGesture gesture);

    /// <summary>Unregisters the current combination. Does nothing if none is registered.</summary>
    void Unregister();
}
