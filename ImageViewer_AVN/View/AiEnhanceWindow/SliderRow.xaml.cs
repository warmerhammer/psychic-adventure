using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ImageViewer_AVN.View.AiEnhanceWindow;

public partial class SliderRow : UserControl
{
    // ── Dependency Properties ────────────────────────────────

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(
            nameof(Label),
            typeof(string),
            typeof(SliderRow),
            new PropertyMetadata(string.Empty));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(
            nameof(Value),
            typeof(double),
            typeof(SliderRow),
            new PropertyMetadata(50.0, OnValueChanged));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, Math.Clamp(value, 0, 100));
    }

    // ── Calculated layout properties (read-only, driven by Value) ──

    public static readonly DependencyProperty FilledWidthProperty =
        DependencyProperty.Register(
            nameof(FilledWidth),
            typeof(double),
            typeof(SliderRow),
            new PropertyMetadata(0.0));

    public double FilledWidth
    {
        get => (double)GetValue(FilledWidthProperty);
        private set => SetValue(FilledWidthProperty, value);
    }

    public static readonly DependencyProperty ThumbMarginProperty =
        DependencyProperty.Register(
            nameof(ThumbMargin),
            typeof(Thickness),
            typeof(SliderRow),
            new PropertyMetadata(new Thickness(0)));

    public Thickness ThumbMargin
    {
        get => (Thickness)GetValue(ThumbMarginProperty);
        private set => SetValue(ThumbMarginProperty, value);
    }

    // ── State ────────────────────────────────────────────────

    private bool _isDragging;
    private const double ThumbRadius = 7.0; // half of 14px thumb

    // ── Constructor ──────────────────────────────────────────

    public SliderRow()
    {
        InitializeComponent();
        // Defer layout until the control has measured itself
        Loaded += (_, _) => RefreshLayout();
        SizeChanged += (_, _) => RefreshLayout();
    }

    // ── Value changed callback ───────────────────────────────

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SliderRow row)
            row.RefreshLayout();
    }

    /// <summary>
    /// Recalculates FilledWidth and ThumbMargin from the current Value
    /// and the control's actual rendered width.
    /// </summary>
    private void RefreshLayout()
    {
        var trackWidth = ActualWidth;
        if (trackWidth <= 0) return;

        var ratio = Value / 100.0;
        var filled = ratio * trackWidth;
        var thumbLeft = filled - ThumbRadius;

        FilledWidth = Math.Max(0, filled);
        ThumbMargin = new Thickness(Math.Max(0, thumbLeft), 0, 0, 0);
    }

    // ── Mouse interaction ────────────────────────────────────

    private void Track_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        ((UIElement)sender).CaptureMouse();
        UpdateValueFromMouse(e);
    }

    private void Track_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isDragging = false;
        ((UIElement)sender).ReleaseMouseCapture();
    }

    private void Track_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        UpdateValueFromMouse(e);
    }

    private void UpdateValueFromMouse(MouseEventArgs e)
    {
        var trackWidth = ActualWidth;
        if (trackWidth <= 0) return;

        var x = e.GetPosition(this).X;
        var ratio = Math.Clamp(x / trackWidth, 0.0, 1.0);

        // Round to whole numbers to avoid jitter
        Value = Math.Round(ratio * 100.0);
    }
}