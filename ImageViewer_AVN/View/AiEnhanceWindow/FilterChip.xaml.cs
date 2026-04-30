using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ImageViewer_AVN.View.AiEnhanceWindow;

public partial class FilterChip : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(
            nameof(Label),
            typeof(string),
            typeof(FilterChip),
            new PropertyMetadata(string.Empty));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public static readonly DependencyProperty IsSelectedProperty =
        DependencyProperty.Register(
            nameof(IsSelected),
            typeof(bool),
            typeof(FilterChip),
            new FrameworkPropertyMetadata(
                false,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnIsSelectedChanged));

    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    // ── Routed event so parent panels can observe chip toggles ──

    public static readonly RoutedEvent SelectedChangedEvent =
        EventManager.RegisterRoutedEvent(
            nameof(SelectedChanged),
            RoutingStrategy.Bubble,
            typeof(RoutedEventHandler),
            typeof(FilterChip));

    public event RoutedEventHandler SelectedChanged
    {
        add => AddHandler(SelectedChangedEvent, value);
        remove => RemoveHandler(SelectedChangedEvent, value);
    }

    // ── Constructor ──────────────────────────────────────────

    public FilterChip()
    {
        InitializeComponent();
    }

    // ── Interaction ──────────────────────────────────────────

    private void Chip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        IsSelected = !IsSelected;
        e.Handled = true;
    }

    // ── Visual update ────────────────────────────────────────

    private static void OnIsSelectedChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e)
    {
        if (d is FilterChip chip)
            chip.ApplySelectedState((bool)e.NewValue);
    }

    private void ApplySelectedState(bool selected)
    {
        if (selected)
        {
            ChipBorder.Background = (Brush)FindResource("Red50ColorBrush");
            ChipBorder.BorderBrush = (Brush)FindResource("Red500ColorBrush");
            ChipLabel.Foreground = (Brush)FindResource("Red600ColorBrush");
            CheckMark.Visibility = Visibility.Visible;
        }
        else
        {
            ChipBorder.Background = (Brush)FindResource("Gray50ColorBrush");
            ChipBorder.BorderBrush = (Brush)FindResource("Gray200ColorBrush");
            ChipLabel.Foreground = (Brush)FindResource("Gray600ColorBrush");
            CheckMark.Visibility = Visibility.Collapsed;
        }

        // Bubble the change up so parent containers can react if needed
        RaiseEvent(new RoutedEventArgs(SelectedChangedEvent, this));
    }
}