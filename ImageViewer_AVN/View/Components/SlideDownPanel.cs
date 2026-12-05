using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace ImageViewer_AVN.View.Components;

/// <summary>
/// Shows its child by sliding it down from under its top edge, and hides it by sliding it back up. Its height follows
/// the child (<see cref="Progress"/> × the child's height), so the content below moves with it, and the child keeps
/// resizing normally while shown (a collection expanding inside it, for one).
/// <code>&lt;comp:SlideDownPanel IsExpanded="{Binding IsExpanded}"&gt; ... &lt;/comp:SlideDownPanel&gt;</code>
/// </summary>
public class SlideDownPanel : Decorator
{
    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(SlideDownPanel),
        new PropertyMetadata(false, OnIsExpandedChanged));

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>0 = hidden, 1 = fully shown. Animated by <see cref="IsExpanded"/>.</summary>
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(SlideDownPanel),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public static readonly DependencyProperty DurationProperty = DependencyProperty.Register(
        nameof(Duration), typeof(Duration), typeof(SlideDownPanel),
        new PropertyMetadata(new Duration(TimeSpan.FromMilliseconds(200))));

    public Duration Duration
    {
        get => (Duration)GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    public SlideDownPanel()
    {
        ClipToBounds = true;
        Loaded += (_, _) =>
        {
            // Start in place, without animating, when first shown.
            BeginAnimation(ProgressProperty, null);
            Progress = IsExpanded ? 1 : 0;
            UpdateChildVisibility();
        };
    }

    private static void OnIsExpandedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var panel = (SlideDownPanel)d;
        if (!panel.IsLoaded)
        {
            panel.Progress = (bool)e.NewValue ? 1 : 0;
            panel.UpdateChildVisibility();
            return;
        }

        var expanding = (bool)e.NewValue;
        if (expanding) panel.UpdateChildVisibility();

        var animation = new DoubleAnimation(expanding ? 1 : 0, panel.Duration)
        {
            EasingFunction = new CubicEase { EasingMode = expanding ? EasingMode.EaseOut : EasingMode.EaseIn }
        };
        // Collapsed only once it has slid up, so its rows can't take focus or drops while hidden.
        if (!expanding) animation.Completed += (_, _) => panel.UpdateChildVisibility();
        panel.BeginAnimation(ProgressProperty, animation);
    }

    private void UpdateChildVisibility()
    {
        if (Child != null) Child.Visibility = IsExpanded ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child == null) return default;
        Child.Measure(new Size(constraint.Width, double.PositiveInfinity));
        var desired = Child.DesiredSize;
        return new Size(desired.Width, desired.Height * Math.Clamp(Progress, 0, 1));
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child == null) return arrangeSize;
        // The child keeps its full height and is lifted by the part not yet shown, so it slides out from the top.
        var height = Child.DesiredSize.Height;
        Child.Arrange(new Rect(0, arrangeSize.Height - height, arrangeSize.Width, height));
        return arrangeSize;
    }
}
