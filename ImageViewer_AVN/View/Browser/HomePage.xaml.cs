using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ImageViewer_AVN.View.Browser;

public partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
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