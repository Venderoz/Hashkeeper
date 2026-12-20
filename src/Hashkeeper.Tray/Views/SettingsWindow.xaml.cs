using System.Windows;
using System.Windows.Input;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Settings (HK-51). The shortcut field records the keys pressed instead of typing them.</summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.Completed += (_, _) => Close();

        // Never leave the global shortcut released, whichever way the window closes.
        Closed += (_, _) => _viewModel.EndHotkeyCapture();
    }

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        // With Alt held, WPF reports Key.System and puts the real key in SystemKey.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = _viewModel.CaptureHotkey(Keyboard.Modifiers, key);
    }

    private void OnHotkeyFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        HotkeyHint.Visibility = Visibility.Visible;
        _viewModel.BeginHotkeyCapture();
    }

    private void OnHotkeyBlur(object sender, KeyboardFocusChangedEventArgs e)
    {
        HotkeyHint.Visibility = Visibility.Collapsed;
        _viewModel.EndHotkeyCapture();
    }

    // IsCancel only closes dialogs shown with ShowDialog; this window is shown with Show().
    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
