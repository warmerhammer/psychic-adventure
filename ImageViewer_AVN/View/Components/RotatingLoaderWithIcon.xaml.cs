using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FluentIcons.Common;
using FluentIcons.Wpf;

namespace ImageViewer_AVN.View.Components;

public partial class RotatingLoaderWithIcon : UserControl
{
    public RotatingLoaderWithIcon()
    {
        InitializeComponent();
    }

    public static readonly DependencyProperty IsRotatingActiveProperty = DependencyProperty.Register(
        nameof(AnimationType), typeof(string),
        typeof(RotatingLoaderWithIcon),
        new PropertyMetadata("None")
    );

    public string AnimationType
    {
        get => (string)GetValue(IsRotatingActiveProperty);
        set => SetValue(IsRotatingActiveProperty, value);
    }


    public static readonly DependencyProperty SymbolIconProperty = DependencyProperty.Register(
        nameof(SymbolIcon), typeof(Symbol), typeof(RotatingLoaderWithIcon), new PropertyMetadata()
    );


    public static readonly DependencyProperty SymbolIconVariantProperty = DependencyProperty.Register(
        nameof(SymbolIconVariant), typeof(IconVariant), typeof(RotatingLoaderWithIcon),
        new PropertyMetadata(IconVariant.Regular)
    );

    public IconVariant SymbolIconVariant
    {
        get => (IconVariant)GetValue(SymbolIconVariantProperty);
        set => SetValue(SymbolIconVariantProperty, value);
    }

    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
        nameof(IconSize), typeof(double), typeof(RotatingLoaderWithIcon), new PropertyMetadata(25d)
    );

    public double IconSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }


    public Symbol SymbolIcon
    {
        get => (Symbol)GetValue(SymbolIconProperty);
        set => SetValue(SymbolIconProperty, value);
    }

    public static readonly DependencyProperty SymbolIconColorProperty = DependencyProperty.Register(
        nameof(SymbolIconColor), typeof(SolidColorBrush), typeof(RotatingLoaderWithIcon), new PropertyMetadata()
    );

    public SolidColorBrush SymbolIconColor
    {
        get => (SolidColorBrush)GetValue(SymbolIconColorProperty);
        set => SetValue(SymbolIconColorProperty, value);
    }
}