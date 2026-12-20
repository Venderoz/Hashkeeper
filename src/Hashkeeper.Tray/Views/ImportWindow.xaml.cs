using System.Windows;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Imports entries from a password-protected export file (HK-52).</summary>
public partial class ImportWindow : Window
{
    private readonly ImportViewModel _viewModel;

    public ImportWindow(ImportViewModel viewModel)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.PasswordRejected += (_, _) =>
        {
            PasswordInput.Clear();
            PasswordInput.FocusInput();
        };
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // A password cannot be data-bound in WPF, so the view copies it into the view model.
    private void OnPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.Password = PasswordInput.Password;
}
