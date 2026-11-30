using System.Windows.Input;
using Hashkeeper.Tray.Services.Hotkeys;

namespace Hashkeeper.Tray.Tests;

public class HotkeyGestureTests
{
    [Fact]
    public void Default_IsCtrlShiftSpace()
    {
        Assert.Equal(ModifierKeys.Control | ModifierKeys.Shift, HotkeyGesture.Default.Modifiers);
        Assert.Equal(Key.Space, HotkeyGesture.Default.Key);
    }

    // Ctrl+Alt is AltGr on e.g. the Polish layout, so a Ctrl+Alt hotkey would block typing letters like ą.
    [Fact]
    public void Default_DoesNotUseCtrlAlt()
    {
        var ctrlAlt = ModifierKeys.Control | ModifierKeys.Alt;

        Assert.NotEqual(ctrlAlt, HotkeyGesture.Default.Modifiers & ctrlAlt);
    }

    [Theory]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, Key.Space, "Ctrl+Shift+Space")]
    [InlineData(ModifierKeys.Alt, Key.K, "Alt+K")]
    [InlineData(ModifierKeys.Windows | ModifierKeys.Shift, Key.H, "Shift+Win+H")]
    [InlineData(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows, Key.F1, "Ctrl+Alt+Shift+Win+F1")]
    public void ToString_ListsModifiersInFixedOrder(ModifierKeys modifiers, Key key, string expected)
    {
        Assert.Equal(expected, new HotkeyGesture(modifiers, key).ToString());
    }

    [Theory]
    [InlineData(ModifierKeys.None)]
    [InlineData(ModifierKeys.Shift)]
    public void Constructor_WithoutCtrlAltOrWin_Throws(ModifierKeys modifiers)
    {
        var exception = Assert.Throws<ArgumentException>(() => new HotkeyGesture(modifiers, Key.Space));

        Assert.Equal("modifiers", exception.ParamName);
    }

    [Fact]
    public void Constructor_WithoutKey_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => new HotkeyGesture(ModifierKeys.Control, Key.None));

        Assert.Equal("key", exception.ParamName);
    }

    [Fact]
    public void Gestures_WithSameKeys_AreEqual()
    {
        Assert.Equal(new HotkeyGesture(ModifierKeys.Control, Key.K), new HotkeyGesture(ModifierKeys.Control, Key.K));
        Assert.NotEqual(new HotkeyGesture(ModifierKeys.Control, Key.K), new HotkeyGesture(ModifierKeys.Alt, Key.K));
    }
}
