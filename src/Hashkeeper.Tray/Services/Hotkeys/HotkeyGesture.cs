using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Windows.Input;

namespace Hashkeeper.Tray.Services.Hotkeys;

/// <summary>A key combination for a global hotkey, e.g. Ctrl+Shift+Space.</summary>
public sealed record HotkeyGesture
{
    /// <summary>Opens the search bar (HK-19) until the user picks another combination in Settings (HK-51).</summary>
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

        parts.Add(KeyName(Key));
        return string.Join('+', parts);
    }

    /// <summary>Whether the combination uses Ctrl+Alt, which is AltGr on many layouts (e.g. Polish ą, ś).</summary>
    public bool UsesAltGr =>
        Modifiers.HasFlag(ModifierKeys.Control) && Modifiers.HasFlag(ModifierKeys.Alt);

    /// <summary>Reads the text written by <see cref="ToString"/>, e.g. "Ctrl+Shift+Space" or "Alt+Win+1".</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                    modifiers |= ModifierKeys.Control;
                    break;
                case "ALT":
                    modifiers |= ModifierKeys.Alt;
                    break;
                case "SHIFT":
                    modifiers |= ModifierKeys.Shift;
                    break;
                case "WIN":
                    modifiers |= ModifierKeys.Windows;
                    break;
                default:
                    return false;
            }
        }

        if (!TryParseKey(parts[^1], out var key)
            || (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == ModifierKeys.None)
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, key);
        return true;
    }

    /// <summary>Whether <paramref name="key"/> is a modifier itself, i.e. not a key a hotkey can end with.</summary>
    public static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.None;

    // Digits read as "1", not WPF's "D1".
    private static string KeyName(Key key) =>
        key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString(CultureInfo.InvariantCulture) : key.ToString();

    private static bool TryParseKey(string text, out Key key)
    {
        if (text.Length == 1 && char.IsAsciiDigit(text[0]))
        {
            key = Key.D0 + (text[0] - '0');
            return true;
        }

        return Enum.TryParse(text, ignoreCase: true, out key) && !int.TryParse(text, out _) && !IsModifierKey(key);
    }
}
