using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ImageViewer.ViewModels.Workspaces.Library;

namespace ImageViewer.View.LocalLibrary;

public partial class Gallery : UserControl
{
    public Gallery()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            LoaderHeader.Visibility = Visibility.Collapsed;
            ParentScrollViewer.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteAsync($"BoltImageGallery.xaml.cs > OnLoaded() :: {ex.Message}");
        }
    }

    private void Card_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var border = (Border)sender;
        var r = border.CornerRadius.TopLeft; // assuming uniform radius
        border.Clip = new RectangleGeometry(
            new Rect(0, 0, border.ActualWidth, border.ActualHeight),
            r, r);
    }
}