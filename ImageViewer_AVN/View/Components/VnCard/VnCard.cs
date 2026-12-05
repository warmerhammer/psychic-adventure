using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using RelayCommand = ImageViewer_AVN.Commands.RelayCommand;

namespace ImageViewer_AVN.View.Components.VnCard;

/// <summary>How a <see cref="VnCard"/> is laid out.</summary>
public enum VnCardLayout
{
    /// <summary>A 16:9 cover on top, details below (the grid view and "Similar visual novels").</summary>
    Grid,

    /// <summary>A wide row: the cover on the left, details on the right (the list view).</summary>
    Row
}

/// <summary>
/// The one visual novel card used everywhere a visual novel is listed: the home page catalog, "Similar visual novels" on
/// the details page, and later the wishlist and search pickers. Its DataContext is a <see cref="VnStoreItem"/>; the page
/// passes itself as <see cref="Host"/> for what the card's clicks do. The card shows the ownership badge (live), a
/// wishlist badge and toggle, and "Get ↗". Styles and templates are in VnCard.xaml.
/// </summary>
/// <example><c>&lt;card:VnCard Host="{Binding DataContext, RelativeSource={RelativeSource AncestorType=ItemsControl}}" /&gt;</c></example>
public class VnCard : Control
{
    static VnCard()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(VnCard), new FrameworkPropertyMetadata(typeof(VnCard)));
    }

    public VnCard()
    {
        OpenSourceLinkCommand = new RelayCommand(OnOpenSourceLink);
    }

    public static readonly DependencyProperty HostProperty = DependencyProperty.Register(
        nameof(Host), typeof(IVnCardHost), typeof(VnCard), new PropertyMetadata(null));

    /// <summary>The page showing the card; its commands handle the card's clicks.</summary>
    public IVnCardHost? Host
    {
        get => (IVnCardHost?)GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
        nameof(Layout), typeof(VnCardLayout), typeof(VnCard), new PropertyMetadata(VnCardLayout.Grid));

    public VnCardLayout Layout
    {
        get => (VnCardLayout)GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    /// <summary>A click on one of the card's site links (its parameter is the <see cref="SourceLink"/>).</summary>
    public ICommand OpenSourceLinkCommand { get; }

    private void OnOpenSourceLink(object? parameter)
    {
        if (parameter is not SourceLink link || DataContext is not VnStoreItem item || Host == null) return;
        var request = new SourceLinkRequest(item, link);
        if (Host.OpenSourceCommand.CanExecute(request)) Host.OpenSourceCommand.Execute(request);
    }

    // ---- The mouse entering / leaving the card's description (the store browser shows the full text in a popup)

    public static readonly RoutedEvent DescriptionHoverStartedEvent = EventManager.RegisterRoutedEvent(
        nameof(DescriptionHoverStarted), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(VnCard));

    /// <summary>Bubbles from the description area; the event's source is that area (DataContext: the item).</summary>
    public event RoutedEventHandler DescriptionHoverStarted
    {
        add => AddHandler(DescriptionHoverStartedEvent, value);
        remove => RemoveHandler(DescriptionHoverStartedEvent, value);
    }

    public static readonly RoutedEvent DescriptionHoverEndedEvent = EventManager.RegisterRoutedEvent(
        nameof(DescriptionHoverEnded), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(VnCard));

    public event RoutedEventHandler DescriptionHoverEnded
    {
        add => AddHandler(DescriptionHoverEndedEvent, value);
        remove => RemoveHandler(DescriptionHoverEndedEvent, value);
    }
}

/// <summary>A card's site link ("F95zone"). Hovering it asks the card's host for that site's image, for its popup.</summary>
public class VnCardSourceLinkButton : Button
{
    protected override void OnToolTipOpening(ToolTipEventArgs e)
    {
        base.OnToolTipOpening(e);
        if (DataContext is not SourceLink link) return;
        DependencyObject? node = this;
        while (node != null && node is not VnCard) node = System.Windows.Media.VisualTreeHelper.GetParent(node);
        if (node is VnCard { DataContext: VnStoreItem item, Host: { } host }) _ = host.LoadSourceImageAsync(item, link);
    }
}

/// <summary>A card's two-line description. Raises <see cref="VnCard.DescriptionHoverStartedEvent"/> / Ended.</summary>
public class VnCardDescription : Border
{
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        RaiseEvent(new RoutedEventArgs(VnCard.DescriptionHoverStartedEvent, this));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        RaiseEvent(new RoutedEventArgs(VnCard.DescriptionHoverEndedEvent, this));
    }
}
