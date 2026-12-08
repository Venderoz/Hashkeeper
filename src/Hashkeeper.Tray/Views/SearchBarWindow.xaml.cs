using System.Windows;
using System.Windows.Input;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>
/// Search bar opened by the global hotkey (HK-19): a search field with matching entries and
/// copy buttons (HK-40, HK-41). Esc or losing focus hides it.
/// </summary>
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

    /// <summary>Shows the bar with an empty field, moves the keyboard focus into it and loads the entries.</summary>
    /// <remarks>
    /// Called from the hotkey handler: receiving the hotkey message allows the app to take the
    /// foreground from the application the user is currently in.
    /// </remarks>
    public void ShowAndFocus()
    {
        _viewModel.SearchText = "";
        Show();
        Activate();
        QueryInput.Focus();

        // Loads the entries the first time; later calls return at once. Errors end up in ErrorMessage.
        _ = _viewModel.InitializeAsync();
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
