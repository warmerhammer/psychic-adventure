using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ImageViewer_AVN.Interfaces;
using ImageViewer_AVN.ViewModels.Workspaces;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ImageViewer_AVN.View.Browser;

public partial class WebView : IWebBrowser
{
    private bool _wired;
    private int _coverVersion;
    private NavigationSidebarViewModel? _menu;

    /// <summary>How long to wait for the snapshot before hiding the page anyway.</summary>
    private static readonly TimeSpan SnapshotWait = TimeSpan.FromMilliseconds(120);

    // ---------------------------------------------------------------- navigation menu over the page
    // WebView2 is a native child window, which always draws above WPF content ("airspace"): without this the menu
    // would slide out behind the page. While the menu is open over the page (not pinned beside it), the page is
    // replaced by a snapshot of itself and the live browser is hidden.

    /// <summary>Watches the navigation menu of the window this page is in.</summary>
    private void AttachToMenu()
    {
        DetachFromMenu();
        _menu = (Window.GetWindow(this)?.DataContext as MainWindowViewModel)?.NavigationSidebarViewModel;
        if (_menu == null) return;
        _menu.PropertyChanged += OnMenuPropertyChanged;
        if (_menu.IsOverlayOpen) SetCovered(true);
    }

    private void DetachFromMenu()
    {
        if (_menu != null) _menu.PropertyChanged -= OnMenuPropertyChanged;
        _menu = null;
    }

    private void OnMenuPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NavigationSidebarViewModel.IsOverlayOpen))
            SetCovered(_menu?.IsOverlayOpen == true);
    }

    /// <summary>Swaps the live page for a snapshot (covered) or back.</summary>
    private async void SetCovered(bool covered)
    {
        var version = ++_coverVersion;
        if (!covered)
        {
            WebView2.Visibility = Visibility.Visible;
            CoverSnapshot.Visibility = Visibility.Collapsed;
            CoverSnapshot.Source = null;
            return;
        }

        // Capture while the page is still shown, but don't let the menu sit behind it for long: hide the page after
        // a short wait even if the snapshot isn't ready, and show the snapshot when it is.
        var capture = CaptureSnapshotAsync();
        await Task.WhenAny(capture, Task.Delay(SnapshotWait));
        if (version != _coverVersion) return; // uncovered (or covered again) meanwhile

        WebView2.Visibility = Visibility.Hidden; // hides the native window; layout and page state are kept
        CoverSnapshot.Visibility = Visibility.Visible;

        var snapshot = await capture;
        if (version == _coverVersion) CoverSnapshot.Source = snapshot;
    }

    private async Task<BitmapImage?> CaptureSnapshotAsync()
    {
        try
        {
            if (WebView2.CoreWebView2 == null || WebView2.ActualWidth <= 0 || WebView2.ActualHeight <= 0) return null;

            using var stream = new MemoryStream();
            await WebView2.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            stream.Position = 0;
            var snapshot = new BitmapImage();
            snapshot.BeginInit();
            snapshot.CacheOption = BitmapCacheOption.OnLoad;
            snapshot.StreamSource = stream;
            snapshot.EndInit();
            snapshot.Freeze();
            return snapshot;
        }
        catch (Exception ex)
        {
            // No snapshot: the page area stays blank while covered.
            System.Diagnostics.Debug.WriteLine("WebView snapshot failed: " + ex.Message);
            return null;
        }
    }

    public WebView()
    {
        InitializeComponent();
        Loaded += WebView_Loaded;
        Unloaded += WebView_Unloaded;
    }

    private async void WebView_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            // Every time it's shown (switching tabs or pages recreates or reloads it), not only the first.
            AttachToMenu();

            if (_wired) return;
            _wired = true;

            await WebView2.EnsureCoreWebView2Async();

            WebView2.NavigationStarting += (s, e) => (DataContext as WebViewViewModel)?.OnNavigationStarting();
            WebView2.NavigationCompleted +=
                (s, e) => (DataContext as WebViewViewModel)?.OnNavigationCompleted(e.IsSuccess);

            // Wire Core events once
            WebView2.CoreWebView2.DownloadStarting += OnDownloadStarting;
            WebView2.CoreWebView2.NewWindowRequested += OnNewWindowRequested;
            WebView2.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            // When the user clicks into the page, give the WebView keyboard focus first. This has to run
            // on mouse-down (before Chromium handles the click) and only when focus is elsewhere:
            // re-focusing the host on every mouse-up blurred the page and instantly closed dropdowns
            // (<select> lists, JS menus) that had just opened.
            WebView2.PreviewMouseDown += (_, __) =>
            {
                if (!WebView2.IsKeyboardFocusWithin) FocusWebContent();
            };


            if (DataContext is WebViewViewModel vm)
            {
                vm.AttachBrowser(this);
            }

            // Initial focus attempt
            FocusWebContent();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteAsync("WebView_Loaded :: " + ex.Message);
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!WebView2.IsKeyboardFocusWithin) FocusWebContent();
    }

    /// <summary>
    /// Links that open a new window (target="_blank", window.open, Ctrl+click, "Open link in new tab") open in a
    /// new browser tab instead: in the background with Ctrl held, otherwise switched to. Pop-ups a page opens on
    /// its own, without a click (ads), stay blocked.
    /// </summary>
    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true; // never a separate WebView2 pop-up window
        if (!e.IsUserInitiated) return;
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return;

        var background = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        (DataContext as WebViewViewModel)?.OnNewWindowRequested(uri.ToString(), background);
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Handled = true;

        try
        {
            if (DataContext is WebViewViewModel vm)
                vm.OnHandleDownload(sender, e);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("OnDownloadStarting failed: " + ex);
        }
    }

    private void FocusWebContent()
    {
        // Host focus
        WebView2.Focus();
        Keyboard.Focus(WebView2);
    }

    public void Navigate(string url)
    {
        WebView2?.CoreWebView2?.Navigate(url);
    }


    public bool CanGoBack => WebView2?.CoreWebView2?.CanGoBack == true;
    public bool CanGoForward => WebView2?.CoreWebView2?.CanGoForward == true;

    public void GoBack()
    {
        if (WebView2?.CoreWebView2?.CanGoBack == true)
            WebView2.CoreWebView2.GoBack();
    }

    public void GoForward()
    {
        if (WebView2?.CoreWebView2?.CanGoForward == true)
            WebView2.CoreWebView2.GoForward();
    }

    public void Reload()
    {
        WebView2?.CoreWebView2?.Reload();
    }

    private void WebView_Unloaded(object sender, RoutedEventArgs e)
    {
        DetachFromMenu();
        SetCovered(false);

        // Optional but recommended: detach to avoid leaks if you create/destroy tabs
        if (WebView2.CoreWebView2 is null) return;

        WebView2.CoreWebView2.DownloadStarting -= OnDownloadStarting;
        WebView2.CoreWebView2.NewWindowRequested -= OnNewWindowRequested;
        WebView2.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
    }
}