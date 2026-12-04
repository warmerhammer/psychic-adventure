using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;

namespace ImageViewer_AVN.View.Browser;

public partial class BrowserShell : UserControl
{
    private Window? _window;
    private BrowserShellViewModel? _viewModel;

    public BrowserShell()
    {
        InitializeComponent();
        DownloadsPopup.CustomPopupPlacementCallback = OnPlaceDownloadsPopup;

        // A popup doesn't follow its window: move it along when the window moves or the page area resizes.
        ContentHost.SizeChanged += (_, _) => RepositionDownloadsPopup();

        // Open while the panel is wanted and this page is on screen: leaving the browser page hides it, coming back
        // shows it again.
        DataContextChanged += (_, _) =>
        {
            if (_viewModel != null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = DataContext as BrowserShellViewModel;
            if (_viewModel != null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            UpdateDownloadsPopup();
        };
        IsVisibleChanged += (_, _) => UpdateDownloadsPopup();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window != null) _window.LocationChanged += OnWindowLocationChanged;
        };
        Unloaded += (_, _) =>
        {
            if (_window != null) _window.LocationChanged -= OnWindowLocationChanged;
            _window = null;
        };
    }

    // ---------------------------------------------------------------- downloads popup

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BrowserShellViewModel.IsDownloadPanelVisible)) UpdateDownloadsPopup();
    }

    private void UpdateDownloadsPopup() =>
        DownloadsPopup.IsOpen = IsVisible && _viewModel?.IsDownloadPanelVisible == true;

    /// <summary>The panel's top right corner at the page area's top right corner (where it used to sit).</summary>
    private static CustomPopupPlacement[] OnPlaceDownloadsPopup(Size popupSize, Size targetSize, Point offset) =>
        [new CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, 0), PopupPrimaryAxis.None)];

    private void OnWindowLocationChanged(object? sender, EventArgs e) => RepositionDownloadsPopup();

    private void RepositionDownloadsPopup()
    {
        if (!DownloadsPopup.IsOpen) return;
        // Changing an offset makes the popup place itself again.
        var offset = DownloadsPopup.HorizontalOffset;
        DownloadsPopup.HorizontalOffset = offset + 1;
        DownloadsPopup.HorizontalOffset = offset;
    }

    /// <summary>
    /// WPF popups are topmost windows, so the panel would stay above other apps when switching away. Made an ordinary
    /// window, it still stays above this one (which owns it) and its web page.
    /// </summary>
    private void OnDownloadsPopupOpened(object? sender, EventArgs e)
    {
        if (DownloadsPopup.Child is not { } child || PresentationSource.FromVisual(child) is not HwndSource source) return;
        SetWindowPos(source.Handle, HwndNoTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    private static readonly IntPtr HwndNoTopmost = new(-2);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
