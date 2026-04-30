using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ImageViewer_AVN.ViewModels.Workspaces.Library;
using ImageViewer_AVN.ViewModels;
using ImageViewer_AVN.ViewModels.Workspaces;

namespace ImageViewer_AVN.View.LocalLibrary;

public partial class BoltImageGallery : UserControl
{
    private BoltImageGalleryViewModel? _viewModel;

    public BoltImageGallery()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel = DataContext as BoltImageGalleryViewModel;
            await _viewModel?.OnLoaded()!;

            LoaderHeader.Visibility = Visibility.Collapsed;
            ParentScrollViewer.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteAsync($"BoltImageGallery.xaml.cs > OnLoaded() :: {ex.Message}");
        }
    }

    private void OnGridButtonClick(object sender, RoutedEventArgs e)
    {
        GridButton.Content = FindResource("GridIconFilled");
        ListButton.Content = FindResource("ListIconRegular");
    }

    private void OnListButtonClick(object sender, RoutedEventArgs e)
    {
        ListButton.Content = FindResource("ListIconFilled");
        GridButton.Content = FindResource("GridIconRegular");
    }

    private void OnListHeartIconClick(object sender, RoutedEventArgs e)
    {
        var heartButton = (Button)sender;
        heartButton.Content = FindResource(heartButton.Content == FindResource("HeartIconRegular")
            ? "HeartIconFilled"
            : "HeartIconRegular");
    }

    private void Card_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var border = (Border)sender;
        var r = border.CornerRadius.TopLeft; // assuming uniform radius
        border.Clip = new RectangleGeometry(
            new Rect(0, 0, border.ActualWidth, border.ActualHeight),
            r, r);
    }


    // <Rectangle IsHitTestVisible="False">
    //     <Rectangle.Fill>
    // <LinearGradientBrush StartPoint="0,1" EndPoint="0,0">
    // <GradientStop Color="#121d33" Offset="0" />
    // <GradientStop Color="#E60B1220" Offset="0.3" />
    // <GradientStop Color="#04070d" Offset="0.8" />
    // </LinearGradientBrush>
    // </Rectangle.Fill>
    // </Rectangle>
}