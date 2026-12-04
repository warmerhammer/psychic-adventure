using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.View.Browser;

/// <summary>Visual novel browser view (the home page); DataContext is a <see cref="VnStoreBrowserViewModel"/>.</summary>
public partial class VnStoreBrowser : UserControl
{
    // List mode: start fetching more when the user is within this many pixels of the bottom.
    private const double LoadMoreThreshold = 600;

    private ScrollViewer? _hostScroller;
    private VnStoreBrowserViewModel? _vm;

    public VnStoreBrowser()
    {
        InitializeComponent();
        _descriptionCloseTimer.Tick += OnDescriptionCloseTimerTick;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        DataContextChanged += (_, _) => AttachViewModel(DataContext as VnStoreBrowserViewModel);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            // BrowserShell hosts workspaces in a ScrollViewer. The page arrows follow its
            // viewport so they stay at the window's sides while the results scroll.
            _hostScroller = FindAncestor<ScrollViewer>(this);
            if (_hostScroller != null)
            {
                _hostScroller.ScrollChanged += OnHostScrollChanged;
                PinPageArrows(_hostScroller);
            }

            AttachViewModel(DataContext as VnStoreBrowserViewModel);
            if (_vm != null)
                await _vm.EnsureLoadedAsync();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnStoreBrowser.xaml.cs > OnLoaded() :: {ex.Message}");
        }
    }

    // Save-search popup: type the title straight away.
    private void OnSavePopupOpened(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => SaveTitleInput.Focus(), DispatcherPriority.Input);

    private void OnCancelSaveSearch(object sender, RoutedEventArgs e)
    {
        if (DataContext is HomePageViewModel vm) vm.IsSavePopupOpen = false;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_hostScroller != null)
            _hostScroller.ScrollChanged -= OnHostScrollChanged;
        _hostScroller = null;
        InputManager.Current.PostProcessInput -= OnPostProcessInput;
        CloseDescriptionPopup();
        AttachViewModel(null);
    }

    private void AttachViewModel(VnStoreBrowserViewModel? vm)
    {
        if (_vm == vm) return;
        if (_vm != null) _vm.ScrollToTopRequested -= OnScrollToTopRequested;
        _vm = vm;
        if (_vm != null) _vm.ScrollToTopRequested += OnScrollToTopRequested;
    }

    // A new grid page, a reload or a view-mode switch starts at the top.
    private void OnScrollToTopRequested(object? sender, EventArgs e) => _hostScroller?.ScrollToTop();

    // Fires on scrolling, viewport resizes and when content grows (a batch arrived), so in list mode a
    // short batch that doesn't fill the viewport keeps pulling more results.
    private void OnHostScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        PinPageArrows(sv);

        if (_vm is { CanLoadMore: true } &&
            sv.VerticalOffset + sv.ViewportHeight >= sv.ExtentHeight - LoadMoreThreshold &&
            _vm.LoadMoreCommand.CanExecute(null))
            _vm.LoadMoreCommand.Execute(null);
    }

    // Sizes the arrow layer to the visible area and offsets it by the scroll position.
    private void PinPageArrows(ScrollViewer sv)
    {
        var top = Math.Max(0, sv.VerticalOffset - OffsetInScroller(sv));
        PageArrowsLayer.Height = sv.ViewportHeight;
        PageArrowsTransform.Y = Math.Min(top, Math.Max(0, ActualHeight - sv.ViewportHeight));
    }

    // Distance from the top of the scroll content to the top of this view.
    private double OffsetInScroller(ScrollViewer sv)
    {
        if (sv.Content is not Visual content || !content.IsAncestorOf(this)) return 0;
        return TransformToAncestor(content).Transform(new Point(0, 0)).Y;
    }

    // ===== Details popup: open while the left button is held, close on release =====
    // The release can land on the description button (which holds mouse capture from the press), on the
    // popup or anywhere else, so it is watched at the input-manager level instead of via a routed event.

    // Used for the popup's max height when no grid card is on screen (list mode before any grid layout).
    private const double FallbackCardHeight = 480;
    private double _lastCardHeight = FallbackCardHeight;

    private void OnDetailsPopupOpened(object? sender, EventArgs e)
    {
        // The popup is never taller than a grid card. Cards resize with the window, so measure one now.
        DetailsCard.MaxHeight = MeasureGridCardHeight();

        InputManager.Current.PostProcessInput -= OnPostProcessInput;
        InputManager.Current.PostProcessInput += OnPostProcessInput;
    }

    private void OnDetailsPopupClosed(object? sender, EventArgs e) =>
        InputManager.Current.PostProcessInput -= OnPostProcessInput;

    private void OnPostProcessInput(object sender, ProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is not MouseButtonEventArgs
            {
                ChangedButton: MouseButton.Left, ButtonState: MouseButtonState.Released
            })
            return;

        InputManager.Current.PostProcessInput -= OnPostProcessInput;
        if (_vm != null) _vm.IsDetailsOpen = false;
        else DetailsPopup.IsOpen = false;
    }

    // Height of the first laid-out grid card (its border, without the 10px margin). In list mode the grid
    // is collapsed, so this falls back to the last height measured in grid mode.
    private double MeasureGridCardHeight()
    {
        if (GridResults.IsVisible &&
            GridResults.ItemContainerGenerator.ContainerFromIndex(0) is ContentPresenter presenter &&
            presenter.ContentTemplate?.FindName("Card", presenter) is FrameworkElement { ActualHeight: > 0 } card)
            _lastCardHeight = card.ActualHeight;
        return _lastCardHeight;
    }

    // ===== Description popup: open while hovering a card's description or the popup itself =====
    // Leaving the description starts a short grace period, so the mouse can cross the gap into the popup
    // (to use its scroll bar). The popup closes when the period ends with the mouse over neither.

    private static readonly TimeSpan DescriptionCloseDelay = TimeSpan.FromMilliseconds(200);
    private const double DescriptionPopupMinWidth = 360;

    private readonly DispatcherTimer _descriptionCloseTimer = new() { Interval = DescriptionCloseDelay };
    private FrameworkElement? _descriptionAnchor;

    private void OnDescriptionMouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VnStoreItem item } anchor ||
            string.IsNullOrWhiteSpace(item.Description))
            return;

        _descriptionCloseTimer.Stop();
        if (!ReferenceEquals(_descriptionAnchor, anchor) || !DescriptionPopup.IsOpen)
        {
            DescriptionPopup.IsOpen = false;
            _descriptionAnchor = anchor;
            DescriptionPopup.DataContext = item;
            DescriptionPopup.PlacementTarget = anchor;
            DescriptionCard.Width = Math.Max(anchor.ActualWidth, DescriptionPopupMinWidth);
            DescriptionScroll.ScrollToTop();
            DescriptionPopup.IsOpen = true;
        }
    }

    private void OnDescriptionMouseLeave(object sender, MouseEventArgs e) => _descriptionCloseTimer.Start();

    private void OnDescriptionPopupMouseEnter(object sender, MouseEventArgs e) => _descriptionCloseTimer.Stop();

    private void OnDescriptionPopupMouseLeave(object sender, MouseEventArgs e) => _descriptionCloseTimer.Start();

    private void OnDescriptionCloseTimerTick(object? sender, EventArgs e)
    {
        // Back over the description or the popup (e.g. scrolling with the bar held): keep it open.
        if (DescriptionCard.IsMouseOver || _descriptionAnchor?.IsMouseOver == true) return;
        CloseDescriptionPopup();
    }

    private void CloseDescriptionPopup()
    {
        _descriptionCloseTimer.Stop();
        DescriptionPopup.IsOpen = false;
        _descriptionAnchor = null;
    }

    // ===== Source links ("F95zone · Steam · …"): open that site's page for the card's title =====

    private void OnSourceLinkClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // don't also open the card's page
        if (sender is not FrameworkElement { DataContext: SourceLink link } button || _vm == null) return;

        // The card's item is the DataContext of the ItemsControl that lists its sources.
        if (FindAncestor<ItemsControl>(button) is not { DataContext: VnStoreItem item }) return;

        var request = new SourceLinkRequest(item, link);
        if (_vm.OpenSourceCommand.CanExecute(request)) _vm.OpenSourceCommand.Execute(request);
    }

    // Hovering a source link: look up the site's main image for the popup, if the catalog doesn't have it.
    private void OnSourceLinkToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SourceLink link } button || _vm == null) return;
        if (FindAncestor<ItemsControl>(button) is not { DataContext: VnStoreItem item }) return;
        _ = _vm.LoadSourceImageAsync(item, link);
    }

    private static T? FindAncestor<T>(DependencyObject child) where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(child);
        while (parent != null && parent is not T)
            parent = VisualTreeHelper.GetParent(parent);
        return parent as T;
    }
}
