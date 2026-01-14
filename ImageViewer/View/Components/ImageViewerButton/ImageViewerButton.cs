using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Button = Wpf.Ui.Controls.Button;

namespace ImageViewer.View.Components.ImageViewerButton;

public class ImageViewerButton : Button
{
    public static readonly DependencyProperty ButtonForegroundProperty =
        DependencyProperty.Register(
            nameof(ButtonForeground),
            typeof(SolidColorBrush),
            typeof(ImageViewerButton),
            new PropertyMetadata(Brushes.Gray));

    public SolidColorBrush ButtonForeground
    {
        get => (SolidColorBrush)GetValue(ButtonForegroundProperty);
        set => SetValue(ButtonForegroundProperty, value);
    }

    public static readonly DependencyProperty ButtonForegroundHoverProperty =
        DependencyProperty.Register(
            nameof(ButtonForegroundHover),
            typeof(SolidColorBrush),
            typeof(ImageViewerButton),
            new PropertyMetadata(Brushes.Black));

    public SolidColorBrush ButtonForegroundHover
    {
        get => (SolidColorBrush)GetValue(ButtonForegroundHoverProperty);
        set => SetValue(ButtonForegroundHoverProperty, value);
    }


    public static readonly DependencyProperty ButtonBackgroundHoverProperty =
        DependencyProperty.Register(
            nameof(ButtonBackgroundHover),
            typeof(SolidColorBrush),
            typeof(ImageViewerButton),
            new PropertyMetadata(Brushes.Gray));

    public SolidColorBrush ButtonBackgroundHover
    {
        get => (SolidColorBrush)GetValue(ButtonBackgroundHoverProperty);
        set => SetValue(ButtonBackgroundHoverProperty, value);
    }

    public static readonly DependencyProperty ButtonBackgroundProperty = DependencyProperty.Register(
        nameof(ButtonBackground),
        typeof(SolidColorBrush),
        typeof(ImageViewerButton),
        new PropertyMetadata(Brushes.Transparent)
    );

    public SolidColorBrush ButtonBackground
    {
        get => (SolidColorBrush)GetValue(ButtonBackgroundProperty);
        set => SetValue(ButtonBackgroundProperty, value);
    }

    public static readonly DependencyProperty ButtonSizeProperty = DependencyProperty.Register(
        nameof(ButtonSize), typeof(double), typeof(ImageViewerButton), new PropertyMetadata(30.0d)
    );

    public double ButtonSize
    {
        get => (double)GetValue(ButtonSizeProperty);
        set => SetValue(ButtonSizeProperty, value);
    }

    public static readonly DependencyProperty ButtonIconDataProperty = DependencyProperty.Register(
        nameof(ButtonIconData), typeof(Geometry), typeof(ImageViewerButton), new FrameworkPropertyMetadata(null)
    );

    public Geometry ButtonIconData
    {
        get => (Geometry)GetValue(ButtonIconDataProperty);
        set => SetValue(ButtonIconDataProperty, value);
    }

    public static readonly DependencyProperty HoverCursorProperty = DependencyProperty.Register(
        nameof(HoverCursor), typeof(Cursor), typeof(ImageViewerButton), new PropertyMetadata(Cursors.Arrow)
    );

    public Cursor HoverCursor
    {
        get => (Cursor)GetValue(HoverCursorProperty);
        set => SetValue(HoverCursorProperty, value);
    }

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(ImageViewerButton), new PropertyMetadata(1.1)
    );

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }
}