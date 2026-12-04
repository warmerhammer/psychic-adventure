using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ImageViewer_AVN.Services;

/// <summary>Thrown when F95zone can't be reached through <see cref="F95WebSession"/> (e.g. the user closed the sign-in window).</summary>
public class F95AccessException(string message) : Exception(message);

/// <summary>
/// Fetches F95zone JSON through a real browser. F95zone sits behind Cloudflare, which answers plain
/// <c>HttpClient</c> requests with 403 because they can't pass its JavaScript check (the <c>cf_clearance</c>
/// cookie is bound to the browser that earned it). This keeps one WebView2 on an F95zone page in a window
/// parked off-screen and runs <c>fetch()</c> inside that page, so requests carry the browser's own cookies
/// and fingerprint.
/// </summary>
/// <remarks>
/// The WebView2 uses the default profile, the same one as the app's browser tab, so a Cloudflare check
/// passed or an F95zone login made in either one counts for both. When the check can't pass on its own
/// (or the site wants a login), the window moves on-screen so the user can finish it; it goes back
/// off-screen by itself as soon as a request succeeds.
/// </remarks>
public sealed class F95WebSession
{
    private const string SessionPage = "https://f95zone.to/sam/latest_alpha/";
    private static readonly TimeSpan NavigationTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HiddenRetryWindow = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);

    public static F95WebSession Instance { get; } = new();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Window? _window;
    private WebView2? _webView;
    private bool _ownerClosing;
    private TaskCompletionSource? _userClosed;

    private F95WebSession() { }

    /// <summary>GETs an F95zone JSON URL and returns the body once the response is <c>{"status":"ok"}</c>.</summary>
    /// <param name="interactive">
    /// False for background work: when the hidden retries fail, throw <see cref="F95AccessException"/> instead of
    /// showing the verification window to the user.
    /// </param>
    public Task<string> FetchJsonAsync(string url, CancellationToken ct = default, bool interactive = true) =>
        Application.Current.Dispatcher.InvokeAsync(() => FetchOnUiThreadAsync(url, interactive, ct)).Task.Unwrap();

    private async Task<string> FetchOnUiThreadAsync(string url, bool interactive, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_webView == null)
                await InitializeAsync(ct);

            var result = await TryFetchAsync(url, ct);
            if (result.Ok) return result.Body;

            // Usually the page's Cloudflare clearance expired: reload it and give the check a few
            // seconds to pass on its own before asking the user.
            await NavigateAsync(SessionPage, ct);
            var deadline = DateTime.UtcNow + HiddenRetryWindow;
            while (true)
            {
                result = await TryFetchAsync(url, ct);
                if (result.Ok) return result.Body;
                if (DateTime.UtcNow >= deadline) break;
                await Task.Delay(RetryInterval, ct);
            }

            if (!interactive)
                throw new F95AccessException("F95zone needs its security check (or a login) finished first.");

            return await FetchWithUserAsync(url, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Shows the window so the user can solve the check or log in, retrying until a request succeeds.
    private async Task<string> FetchWithUserAsync(string url, CancellationToken ct)
    {
        _userClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MoveOnScreen();
        try
        {
            while (true)
            {
                var delay = Task.Delay(RetryInterval, ct);
                if (await Task.WhenAny(delay, _userClosed.Task) == _userClosed.Task)
                    throw new F95AccessException(
                        "F95zone wasn't verified. Reopen this page and finish the check (or log in) in the window that appears.");
                await delay; // surfaces cancellation

                var result = await TryFetchAsync(url, ct);
                if (result.Ok) return result.Body;
            }
        }
        finally
        {
            _userClosed = null;
            MoveOffScreen();
        }
    }

    private async Task<FetchResult> TryFetchAsync(string url, CancellationToken ct)
    {
        // Runtime.evaluate (unlike ExecuteScriptAsync) awaits the promise and hands back its value.
        var script = $$"""
            (async () => {
              try {
                const r = await fetch({{JsonConvert.SerializeObject(url)}}, {
                  credentials: 'include',
                  headers: { 'Accept': 'application/json, text/javascript, */*; q=0.01', 'X-Requested-With': 'XMLHttpRequest' }
                });
                return JSON.stringify({ status: r.status, body: await r.text() });
              } catch (e) {
                return JSON.stringify({ status: 0, body: String(e) });
              }
            })()
            """;
        var args = new JObject { ["expression"] = script, ["awaitPromise"] = true, ["returnByValue"] = true };

        string raw;
        try
        {
            raw = await _webView!.CoreWebView2
                .CallDevToolsProtocolMethodAsync("Runtime.evaluate", args.ToString(Formatting.None))
                .WaitAsync(ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new FetchResult(false, ex.Message); // e.g. page mid-navigation
        }

        var value = JObject.Parse(raw).SelectToken("result.value")?.Value<string>();
        if (value == null) return new FetchResult(false, raw);

        var envelope = JObject.Parse(value);
        var status = envelope.Value<int>("status");
        var body = envelope.Value<string>("body") ?? "";
        return new FetchResult(status == 200 && IsOkJson(body), body);
    }

    // The endpoint returns {"status":"ok",...}; a challenge page, login page or error JSON means "not yet".
    private static bool IsOkJson(string body)
    {
        if (!body.TrimStart().StartsWith('{')) return false;
        try
        {
            return JObject.Parse(body).Value<string>("status") == "ok";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task InitializeAsync(CancellationToken ct)
    {
        _webView = new WebView2();
        var banner = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x22, 0x10)),
            Padding = new Thickness(14, 10, 14, 10),
            Child = new TextBlock
            {
                Text = "F95zone needs you to finish its security check (or log in) before visual novels can load. " +
                       "This window hides itself as soon as it works.",
                Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 14
            }
        };
        DockPanel.SetDock(banner, Dock.Top);

        _window = new Window
        {
            Title = "F95zone verification",
            Width = 1000,
            Height = 760,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            ShowInTaskbar = false,
            Content = new DockPanel { LastChildFill = true, Children = { banner, _webView } }
        };

        var owner = Application.Current.MainWindow;
        if (owner != null && !ReferenceEquals(owner, _window))
        {
            // Owned, so it closes with the main window instead of keeping the app alive.
            _window.Owner = owner;
            owner.Closing += (_, _) => _ownerClosing = true;
        }
        _window.Closing += (_, e) =>
        {
            if (_ownerClosing || Application.Current.Dispatcher.HasShutdownStarted) return;
            e.Cancel = true; // keep the WebView (and its session) alive; just put it away
            MoveOffScreen();
            _userClosed?.TrySetResult();
        };
        _window.Closed += (_, _) => { _window = null; _webView = null; };

        MoveOffScreen();
        _window.Show(); // WebView2 needs a real HWND to initialize

        // No environment argument = default profile, shared with the app's browser tab.
        await _webView.EnsureCoreWebView2Async().WaitAsync(ct);
        _webView.CoreWebView2.NewWindowRequested += (_, e) =>
        {
            // Keep login / OAuth popups inside this window.
            e.Handled = true;
            _webView.CoreWebView2.Navigate(e.Uri);
        };
        await NavigateAsync(SessionPage, ct);
    }

    private async Task NavigateAsync(string url, CancellationToken ct)
    {
        var core = _webView!.CoreWebView2;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnCompleted(object? s, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult();

        core.NavigationCompleted += OnCompleted;
        try
        {
            core.Navigate(url);
            // A failed or slow load isn't fatal: the fetch retries decide whether the page is usable.
            await Task.WhenAny(done.Task, Task.Delay(NavigationTimeout, ct));
            ct.ThrowIfCancellationRequested();
        }
        finally
        {
            core.NavigationCompleted -= OnCompleted;
        }
    }

    private void MoveOnScreen()
    {
        if (_window == null) return;
        var area = SystemParameters.WorkArea;
        var owner = _window.Owner;
        var cx = owner is { WindowState: not WindowState.Minimized } ? owner.Left + owner.ActualWidth / 2 : area.Left + area.Width / 2;
        var cy = owner is { WindowState: not WindowState.Minimized } ? owner.Top + owner.ActualHeight / 2 : area.Top + area.Height / 2;
        _window.Left = Math.Max(area.Left, cx - _window.Width / 2);
        _window.Top = Math.Max(area.Top, cy - _window.Height / 2);
        _window.Activate();
    }

    private void MoveOffScreen()
    {
        if (_window == null) return;
        // Off-screen rather than hidden: a hidden WebView2 is throttled, which can stall Cloudflare's check.
        _window.Left = -32000;
        _window.Top = -32000;
    }

    private readonly record struct FetchResult(bool Ok, string Body);
}
