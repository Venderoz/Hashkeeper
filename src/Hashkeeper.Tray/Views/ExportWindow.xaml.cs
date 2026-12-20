using System.Windows;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Exports the vault to a password-protected file (HK-52).</summary>
public partial class ExportWindow : Window
{
    private readonly ExportViewModel _viewModel;

    public ExportWindow(ExportViewModel viewModel)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // Passwords cannot be data-bound in WPF, so the view copies them into the view model.
    private void OnPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.Password = PasswordInput.Password;

    private void OnConfirmationChanged(object sender, RoutedEventArgs e) => _viewModel.Confirmation = ConfirmationInput.Password;
}
