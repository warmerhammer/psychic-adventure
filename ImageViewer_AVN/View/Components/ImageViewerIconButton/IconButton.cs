using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FluentIcons.Common;
using Wpf.Ui.Controls;

namespace ImageViewer_AVN.View.Components.ImageViewerIconButton;

public class IconButton : Button
{
    public static readonly DependencyProperty FluentSymbolIconProperty =
        DependencyProperty.Register(
            nameof(FluentSymbolIcon), typeof(Symbol), typeof(IconButton)
        );

    public Symbol FluentSymbolIcon
    {
        get => (Symbol)GetValue(FluentSymbolIconProperty);
        set => SetValue(FluentSymbolIconProperty, value);
    }

    public static readonly DependencyProperty FluentIconVariantProperty =
        DependencyProperty.Register(
            nameof(FluentIconVariant), typeof(IconVariant), typeof(IconButton),
            new PropertyMetadata(IconVariant.Regular)
        );

    public IconVariant FluentIconVariant
    {
        get => (IconVariant)GetValue(FluentIconVariantProperty);
        set => SetValue(FluentIconVariantProperty, value);
    }

    public static readonly DependencyProperty ButtonForegroundProperty =
        DependencyProperty.Register(
            nameof(ButtonForeground),
            typeof(SolidColorBrush),
            typeof(IconButton),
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
            typeof(IconButton),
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
            typeof(IconButton),
            new PropertyMetadata(Brushes.Gray));

    public SolidColorBrush ButtonBackgroundHover
    {
        get => (SolidColorBrush)GetValue(ButtonBackgroundHoverProperty);
        set => SetValue(ButtonBackgroundHoverProperty, value);
    }

    public static readonly DependencyProperty ButtonBackgroundProperty = DependencyProperty.Register(
        nameof(ButtonBackground),
        typeof(SolidColorBrush),
        typeof(IconButton),
        new PropertyMetadata(Brushes.Transparent)
    );

    public SolidColorBrush ButtonBackground
    {
        get => (SolidColorBrush)GetValue(ButtonBackgroundProperty);
        set => SetValue(ButtonBackgroundProperty, value);
    }

    public static readonly DependencyProperty ButtonSizeProperty = DependencyProperty.Register(
        nameof(ButtonSize), typeof(double), typeof(IconButton), new PropertyMetadata(30.0d)
    );

    public double ButtonSize
    {
        get => (double)GetValue(ButtonSizeProperty);
        set => SetValue(ButtonSizeProperty, value);
    }

    public static readonly DependencyProperty HoverCursorProperty = DependencyProperty.Register(
        nameof(HoverCursor), typeof(Cursor), typeof(IconButton),
        new PropertyMetadata(Cursors.Arrow)
    );

    public Cursor HoverCursor
    {
        get => (Cursor)GetValue(HoverCursorProperty);
        set => SetValue(HoverCursorProperty, value);
    }

    /// <summary>Rotates the glyph (not the button or its hover background) around its center, in degrees.</summary>
    public static readonly DependencyProperty IconAngleProperty = DependencyProperty.Register(
        nameof(IconAngle), typeof(double), typeof(IconButton), new PropertyMetadata(0.0d)
    );

    public double IconAngle
    {
        get => (double)GetValue(IconAngleProperty);
        set => SetValue(IconAngleProperty, value);
    }

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(IconButton), new PropertyMetadata(1.1)
    );

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }
}