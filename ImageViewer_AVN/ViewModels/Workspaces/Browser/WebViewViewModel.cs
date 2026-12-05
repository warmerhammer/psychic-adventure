using System.IO;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.DownloadManager;
using ImageViewer_AVN.Interfaces;
using ImageViewer_AVN.Services.Import;
using Microsoft.Web.WebView2.Core;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

public delegate void RegisterDownloadEvent(DownloadIntent intent);

public delegate void RegisterImportIntent(ImportIntent intent);

public delegate void SourceChangeEvent(Uri navigateUrl);

public class WebViewViewModel : WorkspaceViewModel
{
    private readonly IMessenger _messenger = null!;

    private readonly string _downloadFolder =
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads";

    private IWebBrowser? _browser;

    public event RegisterDownloadEvent? RegisterDownloadEvent;
    public event RegisterImportIntent? RegisterImportIntent;
    public event SourceChangeEvent? SourceChangeEvent;

    private Uri? _navigateUrl;

    public Uri? NavigateUrl
    {
        get => _navigateUrl;
        set
        {
            if (value == _navigateUrl) return;
            _navigateUrl = value ?? new Uri("about:blank");
            SourceChangeEvent?.Invoke(_navigateUrl);
            OnPropertyChanged(nameof(NavigateUrl));
        }
    }

    public WebViewViewModel()
    {
    }

    public WebViewViewModel(string navigateUrl, IMessenger messenger)
    {
        DisplayName = navigateUrl;

        _messenger = messenger;
        _navigateUrl = Uri.TryCreate(navigateUrl, UriKind.Absolute, out var uri)
            ? uri
            : new Uri("about:blank");
    }

    public void AttachBrowser(IWebBrowser browser)
    {
        _browser = browser;
    }

    public bool GoBack()
    {
        if (_browser is not { CanGoBack: true }) return false;
        _browser.GoBack();
        return true;
    }

    public bool GoForward()
    {
        if (_browser is not { CanGoForward: true }) return false;
        _browser.GoForward();
        return true;
    }

    public void Refresh()
    {
        _browser?.Reload();
    }

    /// <summary>A link on the page asked for a new window: open it in a new tab of this browser.</summary>
    public void OnNewWindowRequested(string url, bool background) =>
        RequestOpen(OpenRequest.ForUrl(url, background ? OpenTarget.NewTab : OpenTarget.NewTabForeground));

    public void OnNavigationStarting()
    {
        // -1 signals indeterminate to the shell
        _messenger.Send(new BrowserLoadingState(true, -1, BrowserLoadSource.WebView, this));
    }

    public void OnNavigationCompleted(bool isSuccess)
    {
        _messenger.Send(new BrowserLoadingState(false, 100, BrowserLoadSource.WebView, this));
    }

    public void OnHandleDownload(
        object? sender,
        CoreWebView2DownloadStartingEventArgs e)
    {
        var download = e.DownloadOperation;

        var originalSuggested = e.ResultFilePath;
        var fileName = Path.GetFileName(originalSuggested);
        var ext = Path.GetExtension(fileName);

        // Only visual novel archives (see ImportFiles.IsAllowedDownload). Reject early, before touching paths.
        if (!ImportFiles.IsAllowedDownload(fileName))
        {
            e.Cancel = true;
            return;
        }

        var intentId = Guid.NewGuid();
        var sourceUrl = (sender as CoreWebView2)?.Source ?? string.Empty;
        var sanitizedFileName = SanitizeFileName(fileName);
        var targetPath = Path.Combine(_downloadFolder, sanitizedFileName);
        e.ResultFilePath = targetPath;

        var downloadIntent = GetDownloadIntent(intentId, sourceUrl, fileName);
        downloadIntent.AttachOperation(download);

        RegisterDownloadEvent?.Invoke(downloadIntent); // Send to DownloadPanelViewModel

        var importIntent = GetImportIntent(intentId, sourceUrl, sanitizedFileName, targetPath);
        RegisterImportIntent?.Invoke(importIntent);
    }

    private static DownloadIntent
        GetDownloadIntent(Guid intentId, string? sourceUrl, string fileName) => new()
    {
        IntentId = intentId,
        FileName = fileName,
        SourceUrl = sourceUrl
    };

    private static ImportIntent GetImportIntent(Guid intentId, string? sourceUrl, string fileName, string targetPath)
    {
        var comicId = Guid.NewGuid();
        // construct path
        var basePath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var comicFolder = Path.Combine(basePath, comicId.ToString());
        var targetOriginalFolder = Path.Combine(comicFolder, "Original"); // ...\Library\{ComicId}\Original\
        Directory.CreateDirectory(targetOriginalFolder);

        // Create import intent
        return new ImportIntent
        {
            IntentId = intentId,
            AvnId = comicId,
            SourceUrl = sourceUrl,
            TargetOriginalFolder = targetOriginalFolder,
            Status = ImportStatus.PendingImport,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            TotalPages = 0,
            TotalBytesReceived = 0L,
            FileName = fileName,
            DownloadedFilePath = targetPath
        };
    }

    private static string SanitizeFileName(string fileName)
    {
        return Path.GetInvalidFileNameChars().Aggregate(fileName, (current, c) => current.Replace(c, '_'));
    }
}