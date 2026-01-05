using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FluentIcons.Common;
using FluentIcons.Wpf;

namespace ImageViewer.View.Components;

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