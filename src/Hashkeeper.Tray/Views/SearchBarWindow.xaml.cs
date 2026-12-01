using System.Windows;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Views;

public partial class SearchBarWindow : Window
{
    public SearchBarWindow(SearchBarViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Place the popup in the lower-right corner of the current work area.
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - ActualWidth - 16;
        Top = workArea.Bottom - ActualHeight - 16;

        SearchTextBox.Focus();

        if (DataContext is SearchBarViewModel viewModel)
        {
            await viewModel.InitializeAsync();
        }
    }
}
