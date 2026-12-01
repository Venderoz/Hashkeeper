using System.Windows;
using System.Windows.Input;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Slim search field opened by the global hotkey (HK-19). Esc or losing focus hides it.</summary>
public partial class SearchBarWindow : Window
{
    private readonly SearchBarViewModel _viewModel;

    public SearchBarWindow(SearchBarViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;
        Deactivated += (_, _) => Hide();
    }

    /// <summary>Shows the bar with an empty field and moves the keyboard focus into it.</summary>
    /// <remarks>
    /// Called from the hotkey handler: receiving the hotkey message allows the app to take the
    /// foreground from the application the user is currently in.
    /// </remarks>
    public void ShowAndFocus()
    {
        _viewModel.Reset();
        Show();
        Activate();
        QueryInput.Focus();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }
}
