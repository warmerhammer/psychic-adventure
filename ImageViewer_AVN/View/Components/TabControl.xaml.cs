using System.Collections;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.ViewModels;

namespace ImageViewer_AVN.View.Components;

public partial class TabControl : UserControl
{
    public TabControl()
    {
        InitializeComponent();
    }

    // SelectedItem
    public object SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.Register(
            nameof(SelectedItem),
            typeof(object),
            typeof(TabControl),
            new FrameworkPropertyMetadata(
                null,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    // ItemsSource
    public IEnumerable ItemsSource
    {
        get => (IEnumerable)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(
            nameof(ItemsSource),
            typeof(IEnumerable),
            typeof(TabControl),
            new PropertyMetadata(null));

    // Header template (tab headers)
    public DataTemplate ItemHeaderTemplate
    {
        get => (DataTemplate)GetValue(ItemHeaderTemplateProperty);
        set => SetValue(ItemHeaderTemplateProperty, value);
    }

    public static readonly DependencyProperty ItemHeaderTemplateProperty =
        DependencyProperty.Register(
            nameof(ItemHeaderTemplate),
            typeof(DataTemplate),
            typeof(TabControl),
            new PropertyMetadata(null));

    // Content template (tab content)
    public DataTemplate ItemContentTemplate
    {
        get => (DataTemplate)GetValue(ItemContentTemplateProperty);
        set => SetValue(ItemContentTemplateProperty, value);
    }

    public static readonly DependencyProperty ItemContentTemplateProperty =
        DependencyProperty.Register(
            nameof(ItemContentTemplate),
            typeof(DataTemplate),
            typeof(TabControl),
            new PropertyMetadata(null));
}