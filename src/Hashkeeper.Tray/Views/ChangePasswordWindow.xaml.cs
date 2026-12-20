using System.Windows;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Changes the Master Password (HK-53).</summary>
public partial class ChangePasswordWindow : Window
{
    private readonly ChangePasswordViewModel _viewModel;

    public ChangePasswordWindow(ChangePasswordViewModel viewModel)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.Completed += (_, _) => Close();
        viewModel.CurrentPasswordRejected += (_, _) =>
        {
            CurrentInput.Clear();
            CurrentInput.FocusInput();
        };
        Loaded += (_, _) => CurrentInput.FocusInput();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    // Passwords cannot be data-bound in WPF, so the view copies them into the view model.
    private void OnCurrentChanged(object sender, RoutedEventArgs e) => _viewModel.CurrentPassword = CurrentInput.Password;

    private void OnNewChanged(object sender, RoutedEventArgs e) => _viewModel.NewPassword = NewInput.Password;

    private void OnConfirmationChanged(object sender, RoutedEventArgs e) => _viewModel.Confirmation = ConfirmationInput.Password;
}
