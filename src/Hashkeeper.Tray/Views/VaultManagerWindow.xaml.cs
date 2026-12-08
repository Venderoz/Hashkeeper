using System.Windows;
using System.Windows.Input;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Vault Manager: list, search, edit and delete entries (HK-45, HK-46, HK-47).</summary>
public partial class VaultManagerWindow : Window
{
    private readonly VaultManagerViewModel _viewModel;

    public VaultManagerWindow(VaultManagerViewModel viewModel)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.PasswordReplaced += (_, _) => PasswordInput.SetPassword(_viewModel.EditPassword);
        Closed += (_, _) => viewModel.Dispose();
    }

    /// <summary>Loads the list and selects <paramref name="entryId"/> if given.</summary>
    public void ShowEntry(Guid? entryId) => _ = _viewModel.LoadAsync(entryId);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // Ctrl+S saves, Esc closes the window.
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && _viewModel.SaveCommand.CanExecute(null))
        {
            _viewModel.SaveCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    // A password cannot be data-bound in WPF, so the view copies it into the view model.
    private void OnPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.EditPassword = PasswordInput.Password;
}
