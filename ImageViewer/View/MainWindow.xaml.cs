using System.Windows;
using ImageViewer.ViewModels;

namespace ImageViewer;

/// <summary>
///     Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainWindowViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel = new MainWindowViewModel();
    }

    private void OnFilterToggle(object sender, RoutedEventArgs e)
    {
        // FilterToggle.Content =
        //     FindResource(FilterToggle.Content == FindResource("FilterIconFilled")
        //         ? "FilterIconRegular"
        //         : "FilterIconFilled");

        _viewModel?.OnToggleFilters();
    }
}