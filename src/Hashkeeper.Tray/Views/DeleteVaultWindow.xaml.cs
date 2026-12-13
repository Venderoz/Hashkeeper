using System.Windows;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Confirms deleting the vault with the Master Password (HK-73).</summary>
public partial class DeleteVaultWindow : Window
{
    private readonly DeleteVaultViewModel _viewModel;

    public DeleteVaultWindow(DeleteVaultViewModel viewModel)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.Completed += (_, _) =>
        {
            Deleted = true;
            Close();
        };
        viewModel.PasswordRejected += (_, _) =>
        {
            PasswordInput.Clear();
            PasswordInput.FocusInput();
        };
        Loaded += (_, _) => PasswordInput.FocusInput();
    }

    /// <summary>Whether the vault was deleted before the window closed.</summary>
    public bool Deleted { get; private set; }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    // A password cannot be data-bound in WPF, so the view copies it into the view model.
    private void OnPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.Password = PasswordInput.Password;
}
