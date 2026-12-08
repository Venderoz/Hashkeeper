using System.Windows;
using System.Windows.Input;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>
/// Search bar opened by the global hotkey (HK-19): a search field with matching entries and
/// copy buttons (HK-40, HK-41). Esc or losing focus hides it.
/// </summary>
/// <remarks>
/// Keyboard: ↑/↓ move the highlight, Enter copies the password, Ctrl+Enter the login,
/// Ctrl+N opens Quick Add with the typed text. The bar hides after a successful copy.
/// </remarks>
public partial class SearchBarWindow : Window
{
    private readonly SearchBarViewModel _viewModel;

    public SearchBarWindow(SearchBarViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) => Hide();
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

        // Reloads the entries each time, so entries added since the last time appear.
        // Errors end up in ErrorMessage.
        _ = _viewModel.InitializeAsync();
    }

    protected override async void OnPreviewKeyDown(KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Escape:
                Hide();
                e.Handled = true;
                return;
            case Key.Down:
                _viewModel.MoveSelection(1);
                ScrollToSelection();
                e.Handled = true;
                return;
            case Key.Up:
                _viewModel.MoveSelection(-1);
                ScrollToSelection();
                e.Handled = true;
                return;
            case Key.Enter:
                e.Handled = true;
                if (_viewModel.SelectedEntry is null)
                {
                    _viewModel.AddNewCommand.Execute(null);
                }
                else
                {
                    await _viewModel.CopySelectedAsync(password: !ctrl);
                }

                return;
            case Key.N when ctrl:
                _viewModel.AddNewCommand.Execute(null);
                e.Handled = true;
                return;
        }

        base.OnPreviewKeyDown(e);
    }

    private void ScrollToSelection()
    {
        if (_viewModel.SelectedEntry is { } entry)
        {
            Results.ScrollIntoView(entry);
        }
    }

    private async void OnResultDoubleClick(object sender, MouseButtonEventArgs e) =>
        await _viewModel.CopySelectedAsync(password: true);
}
