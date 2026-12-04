using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace ImageViewer_AVN.View.Components;

/// <summary>
/// A left-to-right wrap panel that shows at most <see cref="MaxLines"/> lines. When children don't fit,
/// the extra ones are hidden and an ellipsis ("…") is drawn at the end of the last line. Clicking the
/// ellipsis runs <see cref="EllipsisCommand"/> (e.g. to show everything in a popup).
/// </summary>
public class LineLimitedWrapPanel : Panel
{
    private const string Ellipsis = "…";

    // Extra clickable area around the small "…" glyph.
    private const double HitPadding = 6;

    public static readonly DependencyProperty MaxLinesProperty = DependencyProperty.Register(
        nameof(MaxLines), typeof(int), typeof(LineLimitedWrapPanel),
        new FrameworkPropertyMetadata(int.MaxValue,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EllipsisBrushProperty = DependencyProperty.Register(
        nameof(EllipsisBrush), typeof(Brush), typeof(LineLimitedWrapPanel),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EllipsisHoverBrushProperty = DependencyProperty.Register(
        nameof(EllipsisHoverBrush), typeof(Brush), typeof(LineLimitedWrapPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EllipsisCommandProperty = DependencyProperty.Register(
        nameof(EllipsisCommand), typeof(ICommand), typeof(LineLimitedWrapPanel));

    public static readonly DependencyProperty EllipsisCommandParameterProperty = DependencyProperty.Register(
        nameof(EllipsisCommandParameter), typeof(object), typeof(LineLimitedWrapPanel));

    public static readonly DependencyProperty EllipsisToolTipProperty = DependencyProperty.Register(
        nameof(EllipsisToolTip), typeof(object), typeof(LineLimitedWrapPanel));

    private static readonly DependencyPropertyKey HasOverflowPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(HasOverflow), typeof(bool), typeof(LineLimitedWrapPanel), new PropertyMetadata(false));

    public static readonly DependencyProperty HasOverflowProperty = HasOverflowPropertyKey.DependencyProperty;

    /// <summary>Most lines to show (default: unlimited).</summary>
    public int MaxLines
    {
        get => (int)GetValue(MaxLinesProperty);
        set => SetValue(MaxLinesProperty, value);
    }

    /// <summary>Color of the overflow ellipsis.</summary>
    public Brush EllipsisBrush
    {
        get => (Brush)GetValue(EllipsisBrushProperty);
        set => SetValue(EllipsisBrushProperty, value);
    }

    /// <summary>Color of the ellipsis while the mouse is over it (null = <see cref="EllipsisBrush"/>).</summary>
    public Brush? EllipsisHoverBrush
    {
        get => (Brush?)GetValue(EllipsisHoverBrushProperty);
        set => SetValue(EllipsisHoverBrushProperty, value);
    }

    /// <summary>Runs when the ellipsis is clicked.</summary>
    public ICommand? EllipsisCommand
    {
        get => (ICommand?)GetValue(EllipsisCommandProperty);
        set => SetValue(EllipsisCommandProperty, value);
    }

    public object? EllipsisCommandParameter
    {
        get => GetValue(EllipsisCommandParameterProperty);
        set => SetValue(EllipsisCommandParameterProperty, value);
    }

    /// <summary>Tooltip shown while hovering the ellipsis.</summary>
    public object? EllipsisToolTip
    {
        get => GetValue(EllipsisToolTipProperty);
        set => SetValue(EllipsisToolTipProperty, value);
    }

    /// <summary>True when some children are hidden because they don't fit in <see cref="MaxLines"/>.</summary>
    public bool HasOverflow
    {
        get => (bool)GetValue(HasOverflowProperty);
        private set => SetValue(HasOverflowPropertyKey, value);
    }

    private Rect[] _slots = [];
    private Point? _ellipsisAt;
    private Rect _ellipsisHitRect = Rect.Empty;
    private bool _ellipsisHovered;

    protected override Size MeasureOverride(Size availableSize)
    {
        var childConstraint = new Size(availableSize.Width, double.PositiveInfinity);
        foreach (UIElement child in InternalChildren)
            child.Measure(childConstraint);

        return Layout(availableSize.Width, availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Layout(finalSize.Width, finalSize.Height);
        for (var i = 0; i < InternalChildren.Count; i++)
            InternalChildren[i].Arrange(_slots[i]);
        return finalSize;
    }

    // Places children line by line; hidden children get an empty slot. Returns the size used.
    // Shows at most MaxLines lines, and only as many whole lines as fit in a finite height.
    private Size Layout(double width, double height)
    {
        var children = InternalChildren;
        _slots = new Rect[children.Count];
        _ellipsisAt = null;
        _ellipsisHitRect = Rect.Empty;
        if (double.IsInfinity(width) || double.IsNaN(width)) width = double.MaxValue;

        var ellipsis = CreateEllipsisText(EllipsisBrush);
        var maxLines = Math.Max(1, MaxLines);

        // First pass: break into lines.
        var lines = new List<List<int>> { new() };
        double x = 0;
        foreach (var i in Enumerable.Range(0, children.Count))
        {
            var w = children[i].DesiredSize.Width;
            if (x > 0 && x + w > width)
            {
                lines.Add([]);
                x = 0;
            }
            lines[^1].Add(i);
            x += w;
        }

        // A finite height (e.g. a height-capped popup) can allow fewer lines than MaxLines.
        if (!double.IsInfinity(height) && !double.IsNaN(height))
        {
            double used = 0;
            var fit = 0;
            foreach (var line in lines.Take(maxLines))
            {
                used += line.Count == 0 ? 0 : line.Max(i => children[i].DesiredSize.Height);
                if (used > height + 0.5) break;
                fit++;
            }
            maxLines = Math.Max(1, fit);
        }

        var overflow = lines.Count > maxLines;
        var shown = overflow ? lines.Take(maxLines).ToList() : lines;

        // On overflow, drop items from the last shown line until the ellipsis fits after it.
        if (overflow)
        {
            var last = shown[^1];
            while (last.Count > 1 &&
                   last.Sum(i => children[i].DesiredSize.Width) + ellipsis.Width + HitPadding * 2 > width)
                last.RemoveAt(last.Count - 1);
        }

        double y = 0, usedWidth = 0;
        var visible = new HashSet<int>();
        for (var l = 0; l < shown.Count; l++)
        {
            x = 0;
            double lineHeight = 0;
            foreach (var i in shown[l])
            {
                var size = children[i].DesiredSize;
                _slots[i] = new Rect(x, y, size.Width, size.Height);
                visible.Add(i);
                x += size.Width;
                lineHeight = Math.Max(lineHeight, size.Height);
            }

            if (overflow && l == shown.Count - 1)
            {
                // Centered on the chips (ignores their bottom margin roughly by using the text height).
                var at = new Point(x + HitPadding, y + Math.Max(0, (lineHeight - ellipsis.Height) / 2 - 2));
                _ellipsisAt = at;
                _ellipsisHitRect = new Rect(x, y, ellipsis.Width + HitPadding * 2, Math.Max(lineHeight, ellipsis.Height));
                x += ellipsis.Width + HitPadding * 2;
            }

            usedWidth = Math.Max(usedWidth, x);
            y += lineHeight;
        }

        for (var i = 0; i < children.Count; i++)
            if (!visible.Contains(i))
                _slots[i] = new Rect(0, 0, 0, 0);

        HasOverflow = overflow;
        if (!overflow) SetEllipsisHovered(false);
        return new Size(Math.Min(usedWidth, width), y);
    }

    private FormattedText CreateEllipsisText(Brush brush) => new(
        Ellipsis,
        CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        14,
        brush,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_ellipsisAt is not { } at) return;

        // Transparent fill so the whole padded area around the glyph is clickable.
        dc.DrawRectangle(Brushes.Transparent, null, _ellipsisHitRect);
        var brush = _ellipsisHovered && EllipsisHoverBrush != null ? EllipsisHoverBrush : EllipsisBrush;
        dc.DrawText(CreateEllipsisText(brush), at);
    }

    private bool IsOverEllipsis(MouseEventArgs e) =>
        _ellipsisAt != null && _ellipsisHitRect.Contains(e.GetPosition(this));

    private void SetEllipsisHovered(bool hovered)
    {
        if (_ellipsisHovered == hovered) return;
        _ellipsisHovered = hovered;
        ToolTip = hovered ? EllipsisToolTip : null;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetEllipsisHovered(IsOverEllipsis(e));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetEllipsisHovered(false);
    }

    // Handled here so the click doesn't also reach the card / row underneath (which opens the store page).
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsOverEllipsis(e)) return;

        e.Handled = true;
        var command = EllipsisCommand;
        var parameter = EllipsisCommandParameter;
        if (command?.CanExecute(parameter) == true)
            command.Execute(parameter);
    }
}
