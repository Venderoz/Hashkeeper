using System.Windows.Input;

namespace Hashkeeper.Tray.Services.Hotkeys;

/// <summary>A key combination for a global hotkey, e.g. Ctrl+Shift+Space.</summary>
public sealed record HotkeyGesture
{
    /// <summary>Opens the search bar (HK-19). Will become configurable in Settings.</summary>
    /// <remarks>
    /// Ctrl+Alt combinations are avoided on purpose: on many keyboard layouts (e.g. Polish) Ctrl+Alt
    /// is AltGr, which is used to type letters such as ą or ś.
    /// </remarks>
    public static HotkeyGesture Default { get; } = new(ModifierKeys.Control | ModifierKeys.Shift, Key.Space);

    /// <exception cref="ArgumentException">
    /// <paramref name="modifiers"/> has no Ctrl, Alt or Win (the hotkey would block normal typing),
    /// or <paramref name="key"/> is <see cref="Key.None"/>.
    /// </exception>
    public HotkeyGesture(ModifierKeys modifiers, Key key)
    {
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == ModifierKeys.None)
        {
            throw new ArgumentException("A global hotkey needs Ctrl, Alt or Win.", nameof(modifiers));
        }

        if (key == Key.None)
        {
            throw new ArgumentException("A global hotkey needs a key.", nameof(key));
        }

        Modifiers = modifiers;
        Key = key;
    }

    public ModifierKeys Modifiers { get; }

    public Key Key { get; }

    /// <summary>Text shown to the user, e.g. "Ctrl+Shift+Space".</summary>
    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(Key.ToString());
        return string.Join('+', parts);
    }
}
