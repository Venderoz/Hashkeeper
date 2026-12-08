using System.Windows;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

/// <summary>Small window for adding an entry (HK-43), with the password generator (HK-44).</summary>
public partial class QuickAddWindow : Window
{
    private readonly QuickAddViewModel _viewModel;

    public QuickAddWindow(QuickAddViewModel viewModel)
    {
        InitializeComponent();
        WindowTheme.Apply(this);

        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.Completed += (_, _) => Close();
        viewModel.PasswordReplaced += (_, _) => PasswordInput.SetPassword(_viewModel.Password);
    }

    /// <summary>Starts a new entry; the name may come from the search bar.</summary>
    public void Prefill(string? name)
    {
        _viewModel.Prefill(name);
        Dispatcher.BeginInvoke(() =>
        {
            NameInput.Focus();
            NameInput.CaretIndex = NameInput.Text.Length;
        });
    }

    // IsCancel only closes dialogs shown with ShowDialog; this window is shown with Show().
    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    // A password cannot be data-bound in WPF, so the view copies it into the view model.
    private void OnPasswordChanged(object sender, RoutedEventArgs e) => _viewModel.Password = PasswordInput.Password;
}
