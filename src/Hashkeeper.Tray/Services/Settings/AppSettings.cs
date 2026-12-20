using Hashkeeper.Tray.Services.Hotkeys;

namespace Hashkeeper.Tray.Services.Settings;

/// <summary>User settings of the Tray app (HK-51). Not secret: stored as plain JSON next to the vault.</summary>
/// <param name="Hotkey">Global shortcut that opens the search bar.</param>
/// <param name="ClipboardClearSeconds">Copied passwords and logins are cleared after this many seconds.</param>
/// <param name="AutoLockMinutes">Lock after this many minutes without input; 0 = never (Windows lock and sleep still lock).</param>
/// <remarks>"Start with Windows" is not stored here: the Run key in the registry is its only source of truth.</remarks>
public sealed record AppSettings(HotkeyGesture Hotkey, int ClipboardClearSeconds, int AutoLockMinutes)
{
    public const int MinClipboardClearSeconds = 5;
    public const int MaxClipboardClearSeconds = 600;
    public const int MaxAutoLockMinutes = 1440;

    public static AppSettings Default { get; } = new(HotkeyGesture.Default, 15, 15);

    public TimeSpan ClipboardClearDelay => TimeSpan.FromSeconds(ClipboardClearSeconds);

    public TimeSpan AutoLockTimeout => AutoLockMinutes <= 0 ? TimeSpan.Zero : TimeSpan.FromMinutes(AutoLockMinutes);

    /// <summary>The same settings with out-of-range numbers replaced by the defaults.</summary>
    public AppSettings Normalized() => this with
    {
        ClipboardClearSeconds = ClipboardClearSeconds is >= MinClipboardClearSeconds and <= MaxClipboardClearSeconds
            ? ClipboardClearSeconds
            : Default.ClipboardClearSeconds,
        AutoLockMinutes = AutoLockMinutes is >= 0 and <= MaxAutoLockMinutes ? AutoLockMinutes : Default.AutoLockMinutes,
    };
}
