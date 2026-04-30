using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ImageViewer_AVN.ViewModels.Workspaces.Library;

namespace ImageViewer_AVN.View.LocalLibrary;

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
        border.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            var r = border.CornerRadius.TopLeft;
            border.Clip = new RectangleGeometry(
                new Rect(0, 0, border.ActualWidth, border.ActualHeight),
                r, r);
        });
    }
}