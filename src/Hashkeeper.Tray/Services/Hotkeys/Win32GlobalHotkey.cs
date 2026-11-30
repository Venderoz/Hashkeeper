using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Hashkeeper.Tray.Services.Hotkeys;

/// <summary>
/// Global hotkey based on Win32 <c>RegisterHotKey</c>. The app has no main window, so the hotkey
/// messages go to a hidden message-only window created on the first registration.
/// </summary>
/// <remarks>Disposing unregisters the hotkey and destroys the window; the container does this on shutdown.</remarks>
public sealed class Win32GlobalHotkey : IGlobalHotkey, IDisposable
{
    private const int WmHotkey = 0x0312;

    // Identifies the hotkey within the message window; any value in 0x0000–0xBFFF.
    private const int HotkeyId = 0x0001;

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;

    // Holding the keys down does not repeat the hotkey (no flickering open/close).
    private const uint ModNoRepeat = 0x4000;

    // Parent handle that makes a window message-only: never visible, receives messages only.
    private static readonly IntPtr HwndMessage = new(-3);

    private HwndSource? _window;

    public event EventHandler? Pressed;

    public HotkeyGesture? Registered { get; private set; }

    public bool TryRegister(HotkeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);

        Unregister();
        _window ??= CreateMessageWindow();

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(gesture.Key);
        if (!RegisterHotKey(_window.Handle, HotkeyId, ToNativeModifiers(gesture.Modifiers) | ModNoRepeat, virtualKey))
        {
            return false;
        }

        Registered = gesture;
        return true;
    }

    public void Unregister()
    {
        if (Registered is null || _window is null)
        {
            return;
        }

        _ = UnregisterHotKey(_window.Handle, HotkeyId);
        Registered = null;
    }

    public void Dispose()
    {
        Unregister();
        _window?.Dispose();
        _window = null;
    }

    private HwndSource CreateMessageWindow()
    {
        var parameters = new HwndSourceParameters("Hashkeeper global hotkey")
        {
            ParentWindow = HwndMessage,
            WindowStyle = 0,
        };
        var window = new HwndSource(parameters);
        window.AddHook(OnMessage);
        return window;
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    private static uint ToNativeModifiers(ModifierKeys modifiers)
    {
        uint result = 0;
        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            result |= ModAlt;
        }

        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            result |= ModControl;
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            result |= ModShift;
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            result |= ModWin;
        }

        return result;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
