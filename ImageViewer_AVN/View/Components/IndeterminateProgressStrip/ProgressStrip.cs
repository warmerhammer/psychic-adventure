using System.Windows;
using System.Windows.Media;

namespace ImageViewer_AVN.View.Components.IndeterminateProgressStrip;

public class ProgressStrip : System.Windows.Controls.Border
{
    static ProgressStrip()
    {
        HeightProperty.OverrideMetadata(
            typeof(ProgressStrip),
            new FrameworkPropertyMetadata(4.0));
    }

    public static readonly DependencyProperty ChildProperty =
        DependencyProperty.Register(
            nameof(Child),
            typeof(UIElement),
            typeof(ProgressStrip),
            new PropertyMetadata(null));

    public new UIElement? Child
    {
        get => (UIElement?)GetValue(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    public static readonly DependencyProperty ProgressColorProperty = DependencyProperty.Register(
        nameof(ProgressColor),
        typeof(SolidColorBrush),
        typeof(ProgressStrip),
        new PropertyMetadata(new SolidColorBrush(Colors.Blue)) //blue-500 
    );

    public SolidColorBrush ProgressColor
    {
        get => (SolidColorBrush)GetValue(ProgressColorProperty);
        set => SetValue(ProgressColorProperty, value);
    }

    public static readonly DependencyProperty BackgroundColorProperty = DependencyProperty.Register(
        nameof(BackgroundColor),
        typeof(Brush),
        typeof(ProgressStrip),
        new PropertyMetadata(new SolidColorBrush(Colors.WhiteSmoke))
    );

    public Brush BackgroundColor
    {
        get => (Brush)GetValue(BackgroundColorProperty);
        set => SetValue(BackgroundColorProperty, value);
    }

    public new double BorderThickness
    {
        get => (double)GetValue(BorderThicknessProperty);
        set => SetValue(BorderThicknessProperty, value);
    }

    public new static readonly DependencyProperty IsVisibleProperty = DependencyProperty.Register(
        nameof(IsVisible),
        typeof(bool),
        typeof(ProgressStrip),
        new PropertyMetadata(false)
    );

    public new bool IsVisible
    {
        get => (bool)GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }
}