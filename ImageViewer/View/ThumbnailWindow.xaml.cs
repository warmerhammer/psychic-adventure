using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using ImageViewer.ViewModels;

namespace ImageViewer.View;

public partial class ThumbnailWindow : UserControl
{
    private const double MinTileWidth = 300; // minimum target width for a tile
    private const double Spacing = 12;
    private const double MaxCols = 6;

    public ThumbnailWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as GalleryViewModel)?.OnLoaded();
    }

    private void OnHostSizeChanged(object sender, SizeChangedEventArgs e) => RecomputeTileWidth();

    private void RecomputeTileWidth()
    {
        // Available width is the interior width of the ScrollViewer content
        var available = ActualWidth;


        // choose how many columns fit given a minimum target width and spacing
        // formula: cols = floor((available + spacing) / (minWidth + spacing))
        var computedCols = Math.Max(1, (int)Math.Floor((available + Spacing) / (MinTileWidth + Spacing)));
        var cols = (computedCols <= MaxCols) ? computedCols : MaxCols;

        // compute the actual tile width so they exactly fill the row with equal spacing
        // width = (available - spacing*(cols+1)) / cols  if you include outer gutters,
        // but since Border has its own Margin=Spacing, we can use a simpler approximation:
        var tileWidth = Math.Floor((available - (cols - 1) * Spacing) / cols);

        // update the dynamic resource used by the template
        Resources["ComputedItemWidth"] = Math.Max(120, tileWidth);
    }
}