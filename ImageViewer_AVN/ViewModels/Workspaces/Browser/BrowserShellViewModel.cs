using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.DownloadManager;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.Steam;
using ImageViewer_AVN.View;
using ImageViewer_AVN.ViewModels.Workspaces.Library;
using Commands_RelayCommand = ImageViewer_AVN.Commands.RelayCommand;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

public class BrowserShellViewModel : WorkspaceViewModel
{
    // One BrowserTab (the tab's history) per entry in Tabs, at the same index.
    private readonly List<BrowserTab> _browserTabs;
    private readonly IMessenger _messenger;
    private readonly DownloadRepo _downloadRepo;
    private readonly GalleryFactory? _galleryFactory;

    private ObservableCollection<WorkspaceViewModel>? _tabs; // _tabs = workspaces (content within each tab)
    private WorkspaceViewModel? _selectedWorkspace;
    private bool _isDownloadPanelVisible;
    private string? _urlInput;
    private int _downloadBadgeCount;

    private DispatcherTimer? _indeterminateTimer;

    public ICommand BackCommand { get; }
    public ICommand ForwardCommand { get; }
    public ICommand RefreshCommand { get; }

    public ICommand HomeCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand NewTabCommand { get; }
    public ICommand OnBrowserShellSearchCommand { get; }

    public bool IsDownloadBadgeVisible => DownloadBadgeCount > 0;

    public string? UrlInput
    {
        get => _urlInput;
        set
        {
            _urlInput = value;
            OnPropertyChanged(nameof(UrlInput));
        }
    }

    public ObservableCollection<WorkspaceViewModel> Tabs
    {
        get
        {
            if (_tabs == null)
            {
                _tabs = (ObservableCollection<WorkspaceViewModel>)[];
                _tabs.CollectionChanged += OnWorkspacesChanged;
            }

            if (_tabs.Count == 0)
                _tabs.Add(new HomePageViewModel { DisplayName = "Home" }); // the browser's first tab

            return _tabs;
        }

        set
        {
            if (value != _tabs)
            {
                _tabs = value;
                OnPropertyChanged(nameof(Tabs));
            }
        }
    }

    public WorkspaceViewModel? SelectedWorkspace
    {
        get => _selectedWorkspace;
        set
        {
            if (_selectedWorkspace == value) return;
            _selectedWorkspace = value;
            UrlInput = _selectedWorkspace?.SearchString;
            OnPropertyChanged(nameof(SelectedWorkspace));
        }
    }

    public ImportPanelViewModel ImportPanelViewModel { get; }

    public DownloadPanelViewModel DownloadPanelVm { get; }

    public int DownloadBadgeCount
    {
        get => _downloadBadgeCount;
        set
        {
            if (_downloadBadgeCount == value) return;
            _downloadBadgeCount = value;
            OnPropertyChanged(nameof(DownloadBadgeCount));
        }
    }

    /// <summary>Something is downloading (a browser download or a Steam install): the panel's active list isn't empty.</summary>
    public bool HasActiveDownloads => DownloadPanelVm.HasDownloads;

    public bool IsDownloadPanelVisible
    {
        get => _isDownloadPanelVisible;
        set
        {
            if (_isDownloadPanelVisible == value) return;
            _isDownloadPanelVisible = value;
            OnPropertyChanged(nameof(IsDownloadPanelVisible));
        }
    }

    // Bound to ProgressBar
    private double _loaderProgress;

    public double LoaderProgress
    {
        get => _loaderProgress;
        set
        {
            _loaderProgress = value;
            OnPropertyChanged(nameof(LoaderProgress));
        }
    }

    private bool _isLoading;

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            OnPropertyChanged(nameof(IsLoading));
        }
    }

    // True when WebView2 is loading (no real %)
    private bool _isIndeterminate;

    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        set
        {
            if (_isIndeterminate == value) return;
            _isIndeterminate = value;
            OnPropertyChanged(nameof(IsIndeterminate));
        }
    }

    public BrowserShellViewModel(ImportPanelViewModel importViewModel, IMessenger messenger, DownloadRepo downloadRepo,
        SteamInstallWatcher steamWatcher, GalleryFactory? galleryFactory = null)
    {
        DisplayName = "Browser";

        _messenger = messenger;
        _galleryFactory = galleryFactory;
        _messenger.Register<BrowserLoadingState>(this, (r, msg) =>
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                // Every window has its own shell: only show loading for pages in this one.
                if (msg.Sender != null && !Tabs.Contains(msg.Sender)) return;
                ApplyLoadingState(msg);
            });
        });
        if (Tabs is { Count: > 0 })
            _selectedWorkspace = Tabs[0];
        _browserTabs = [new BrowserTab { BrowserWorkspaces = { Tabs[0] } }];
        _isDownloadPanelVisible = false;
        ImportPanelViewModel = importViewModel;

        _downloadRepo = downloadRepo;
        DownloadPanelVm = new DownloadPanelViewModel();
        DownloadPanelVm.OnDownloadCompleted += OnDownloadCompleted;
        // The toolbar's download arrow turns amber (and its ring spins) while something is downloading.
        DownloadPanelVm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DownloadPanelViewModel.HasDownloads))
                OnPropertyChanged(nameof(HasActiveDownloads));
        };

        // Steam client installs show in the same panel as browser downloads.
        steamWatcher.InstallStarted += (_, install) =>
        {
            DownloadPanelVm.AddExternalDownload(install.Download);
            IsDownloadPanelVisible = true; // confirm the click did something; Steam may open behind the app
        };
        steamWatcher.InstallCompleted += (_, install) => DownloadPanelVm.CompleteExternalDownload(install.Download);
        steamWatcher.InstallFailed += (_, install) => DownloadPanelVm.FailExternalDownload(install.Download);
        DownloadPanelVm.ExternalDownloadCancelled += (sender, _) =>
        {
            if (sender is DownloadIntent di) steamWatcher.StopTracking(di.IntentId, markFailed: true);
        };

        BackCommand = new Commands_RelayCommand(_ => OnBack());
        ForwardCommand = new Commands_RelayCommand(_ => OnForward());
        RefreshCommand = new AsyncRelayCommand(async _ => await OnRefresh());
        HomeCommand = new Commands_RelayCommand(_ => OnHome());
        DownloadCommand = new Commands_RelayCommand(_ => OnDownload());
        NewTabCommand = new Commands_RelayCommand(_ => OnNewTab());
        OnBrowserShellSearchCommand = new Commands_RelayCommand(_ => OnBrowserShellSearch());
    }

    private void ReplaceCurrentWorkspace(WorkspaceViewModel workspace)
    {
        var replaceWorkspaceIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        Tabs[replaceWorkspaceIndex] = workspace;
        SelectedWorkspace = Tabs[replaceWorkspaceIndex];
    }

    private async Task OnSearch(string? searchString)
    {
        if (string.IsNullOrEmpty(searchString))
            searchString = "";
        if (searchString == SearchString)
            return;

        var intent = OmniboxClassifier.Classify(searchString);

        var currTabIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currTabIndex];
        var newIndex = currTab.BrowserWorkspaces.Count; // increments index

        switch (intent.Kind)
        {
            case OmniboxIntentKind.Navigate:
                if (SelectedWorkspace!.SearchString == intent.NavigateUri) break;
                UrlInput = intent?.NavigateUri ?? "";
                var webView = CreateWebView(intent?.NavigateUri ?? "");
                currTab.BrowserWorkspaces.Add(webView);
                currTab.BrowserWorkspaces[newIndex].SearchString = UrlInput;
                ImportPanelViewModel.IsVisible = true;
                ReplaceCurrentWorkspace(webView);
                break;
            case OmniboxIntentKind.Search:
                if (SelectedWorkspace!.SearchString == intent.SearchQuery) break;
                UrlInput = intent.SearchQuery;
                var searchView = new SearchResultsViewModel(intent.SearchQuery, _messenger);
                currTab.BrowserWorkspaces.Add(searchView);
                currTab.BrowserWorkspaces[newIndex].SearchString = UrlInput ?? "";
                ImportPanelViewModel.IsVisible = false;
                ReplaceCurrentWorkspace(searchView);
                // await searchView.ExecuteDuckDuckGoSearch();
                await searchView.ExecuteGoogleSearch();
                break;
            default:
                break;
        }

        currTab.BrowserWorkspaces[newIndex].BackWorkspaceIndex = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = newIndex;
    }

    private WebViewViewModel CreateWebView(string url)
    {
        var webView = new WebViewViewModel(url, _messenger) { SearchString = url };
        webView.RegisterDownloadEvent += OnRegisterDownloadEvent;
        webView.RegisterImportIntent += OnRegisterImportEvent;
        webView.SourceChangeEvent += OnSourceChange;
        return webView;
    }

    // ---------------------------------------------------------------- opening pages in new tabs / windows

    /// <summary>
    /// Opens a page from a workspace in this shell, or another window's request: web pages and library galleries in
    /// new tabs (next to the current one) or the current tab. New windows and the Library go up to the main window.
    /// </summary>
    public void Open(OpenRequest request)
    {
        switch (request.Target)
        {
            case OpenTarget.NewTab or OpenTarget.NewTabForeground:
                var activate = request.Target == OpenTarget.NewTabForeground;
                if (request.Url is { } url)
                    AddTab(CreateWebView(url), activate);
                else if (request.LibraryEntryId is { } id && _galleryFactory?.Create(id) is { } gallery)
                    AddTab(gallery, activate);
                break;
            case OpenTarget.Current when request.Url is { } currentUrl:
                OpenUrlInCurrentTab(currentUrl);
                break;
            case OpenTarget.Current when request.LibraryEntryId is { } entryId:
                if (_galleryFactory?.Create(entryId) is { } currentGallery) OnNavigateToWorkspace(currentGallery);
                break;
            default:
                RequestOpen(request); // new window, Library
                break;
        }
    }

    /// <summary>Shows <paramref name="url"/> in the current tab (the address bar's path, with history).</summary>
    public void OpenUrlInCurrentTab(string url)
    {
        UrlInput = url;
        OnBrowserShellSearch();
    }

    /// <summary>Adds a tab right after the current one; a background tab doesn't change the selection.</summary>
    private void AddTab(WorkspaceViewModel workspace, bool activate)
    {
        var index = SelectedWorkspace == null ? Tabs.Count : Math.Max(0, Tabs.IndexOf(SelectedWorkspace)) + 1;
        _browserTabs.Insert(index, new BrowserTab { BrowserWorkspaces = { workspace } });
        Tabs.Insert(index, workspace);
        if (!activate) return;

        ImportPanelViewModel.IsVisible = workspace is WebViewViewModel;
        SelectedWorkspace = workspace;
    }

    private void OnWorkspaceOpenRequested(OpenRequest request) => Open(request);

    private void OnRegisterDownloadEvent(DownloadIntent downloadIntent)
    {
        DownloadPanelVm.OnAddDownloadIntent(downloadIntent);
        _downloadRepo.AddDownloadIntent(downloadIntent);
    }

    private void OnRegisterImportEvent(ImportIntent intent)
    {
        ImportPanelViewModel.AddImportIntent(intent);
    }

    private void OnBack()
    {
        if (SelectedWorkspace is WebViewViewModel webVm && webVm.GoBack()) return;

        var currTabIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currTabIndex];
        var backIndex = currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].BackWorkspaceIndex;

        if (backIndex == currTab.SelectedWorkspaceIndex) return;
        if (currTab.BrowserWorkspaces.Count <= 1 || currTab.SelectedWorkspaceIndex <= 0) return;
        currTab.BrowserWorkspaces[backIndex].ForwardWorkspaceIndex = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = backIndex;

        // finally replace currently displayed Workspace
        ReplaceCurrentWorkspace(currTab.BrowserWorkspaces[backIndex]);
    }

    private void OnForward()
    {
        if (SelectedWorkspace is WebViewViewModel webVm && webVm.GoForward()) return;

        var currTabIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currTabIndex];
        var forwardIndex = currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].ForwardWorkspaceIndex;

        if (currTab.BrowserWorkspaces.Count <= 1 ||
            currTab.SelectedWorkspaceIndex >= currTab.BrowserWorkspaces.Count - 1) return;
        currTab.BrowserWorkspaces[forwardIndex].BackWorkspaceIndex = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = forwardIndex;

        // finally replace displayed Workspace
        ReplaceCurrentWorkspace(currTab.BrowserWorkspaces[forwardIndex]);
    }

    private void OnSourceChange(Uri navigationUri)
    {
        if (SelectedWorkspace == null) return;
        SelectedWorkspace.SearchString = navigationUri.ToString();

        // finally replace displayed Workspace
        ReplaceCurrentWorkspace(SelectedWorkspace);
    }

    private async Task OnRefresh()
    {
        switch (SelectedWorkspace)
        {
            case WebViewViewModel webVm:
                webVm.Refresh();
                return;
            case SearchResultsViewModel:
                var searchView = new SearchResultsViewModel(UrlInput, _messenger);
                var currIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
                var currTab = _browserTabs[currIndex];

                currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].BackWorkspaceIndex = currIndex;

                currTab.SelectedWorkspaceIndex++;
                ReplaceCurrentWorkspace(searchView);
                currTab.BrowserWorkspaces.Add(searchView);

                // await searchView.ExecuteDuckDuckGoSearch();
                await searchView.ExecuteGoogleSearch();
                return;
            case null:
                return;
        }
    }

    private void OnHome()
    {
        if (SelectedWorkspace is null) return;
        if (SelectedWorkspace.GetType() == typeof(HomePageViewModel)) return;

        PushWorkspace(new HomePageViewModel { DisplayName = "Home" });
    }

    // A workspace asked to show another workspace in this tab.
    private void OnNavigateToWorkspace(WorkspaceViewModel workspace)
    {
        if (workspace is VnStoreBrowserViewModel)
            ImportPanelViewModel.IsVisible = false;

        PushWorkspace(workspace);
        UrlInput = workspace.SearchString;
    }

    // Adds a workspace to the current tab's history and displays it.
    private void PushWorkspace(WorkspaceViewModel workspace)
    {
        var currIndex = (SelectedWorkspace == null) ? 0 : Tabs.IndexOf(SelectedWorkspace);
        var currTab = _browserTabs[currIndex];

        currTab.BrowserWorkspaces.Add(workspace);
        var tmpBackWorkSpaceIdx = currTab.SelectedWorkspaceIndex;
        currTab.SelectedWorkspaceIndex = currTab.BrowserWorkspaces.Count - 1;
        currTab.BrowserWorkspaces[currTab.SelectedWorkspaceIndex].BackWorkspaceIndex = tmpBackWorkSpaceIdx;

        ReplaceCurrentWorkspace(workspace);
    }

    private void OnDownloadCompleted(object? sender, EventArgs e)
    {
        DownloadBadgeCount++;
        OnPropertyChanged(nameof(DownloadBadgeCount));
        OnPropertyChanged(nameof(IsDownloadBadgeVisible));
        try
        {
            // External (Steam) downloads are imported by the Import Manager, not the file-based import queue.
            if (sender is not DownloadIntent { IsExternal: false } di) return;
            if (di.DownloadStatus == DownloadStatus.DownloadCompleted)
                _ = ImportPanelViewModel.EnqueueAsync(di.IntentId);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"BrowserShellViewModel > OnDownloadCompleted() Error :: {ex.Message}");
        }
    }

    private void OnDownload()
    {
        IsDownloadPanelVisible = !_isDownloadPanelVisible;
        if (IsDownloadPanelVisible)
            DownloadPanelVm.CalculateTimeSinceDownload();

        DownloadBadgeCount = 0;
        OnPropertyChanged(nameof(DownloadBadgeCount));
        OnPropertyChanged(nameof(IsDownloadBadgeVisible));

        // ImportPanelViewModel.UpdateImportStatusCommand.Execute(currentEnum);
    }

    private void OnNewTab()
    {
        var newIndex = Tabs.Count;
        Tabs.Add(new HomePageViewModel());
        _browserTabs.Add(new BrowserTab { BrowserWorkspaces = { Tabs[newIndex] } });
        SelectedWorkspace = Tabs[newIndex];
        SelectedWorkspace.SearchQuery = "";
        SelectedWorkspace.SearchString = "";
        UrlInput = SelectedWorkspace.SearchString;
    }

    private void OnWorkspacesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Old items first: replacing a tab's workspace with itself (ReplaceCurrentWorkspace after a page's address
        // changes) lists it as both old and new, and must leave it subscribed.
        if (e.OldItems != null)
            foreach (WorkspaceViewModel workspace in e.OldItems)
            {
                workspace.RequestClose -= OnWorkspaceRequestClose;
                workspace.BrowserSearch -= OnSearch;
                workspace.NavigateToWorkspace -= OnNavigateToWorkspace;
                workspace.OpenRequested -= OnWorkspaceOpenRequested;
            }

        if (e.NewItems != null)
            foreach (WorkspaceViewModel workspace in e.NewItems)
            {
                workspace.RequestClose += OnWorkspaceRequestClose;
                workspace.BrowserSearch += OnSearch;
                workspace.NavigateToWorkspace += OnNavigateToWorkspace;
                workspace.OpenRequested += OnWorkspaceOpenRequested;
            }
    }

    private void OnWorkspaceRequestClose(object? sender, EventArgs e)
    {
        if (sender is not WorkspaceViewModel ws) return;
        ws.RequestClose -= OnWorkspaceRequestClose; // clean up

        var removeIndex = Tabs.IndexOf(ws);
        if (removeIndex < 0) return;
        var wasSelected = ws == SelectedWorkspace;
        Tabs.Remove(ws);

        if (_browserTabs.Count == 1)
            _browserTabs[0] = new BrowserTab { BrowserWorkspaces = { Tabs[0] } }; // Tabs re-adds a home page
        else
            _browserTabs.RemoveAt(removeIndex);

        // Closing a background tab keeps the current one; closing the current one moves to its neighbour.
        if (!wasSelected && SelectedWorkspace != null && Tabs.Contains(SelectedWorkspace)) return;
        var workspaceIndex = removeIndex < Tabs.Count ? removeIndex : removeIndex - 1;
        SelectedWorkspace = Tabs[workspaceIndex];
    }

    private async void OnBrowserShellSearch()
    {
        try
        {
            await OnSearch(UrlInput);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("BrowserShellViewModel.cs > OnBrowserShellSearch() EXCEPTION: " +
                                               ex.Message);
        }
    }

    private void ApplyLoadingState(BrowserLoadingState state)
    {
        if (!state.IsLoading)
        {
            // Snap to 100, then hide after brief delay
            IsIndeterminate = false;
            LoaderProgress = 100;
            StopIndeterminateTimer();

            Task.Delay(400).ContinueWith(_ =>
                App.Current.Dispatcher.Invoke(() =>
                {
                    IsLoading = false;
                    LoaderProgress = 0;
                }));
            return;
        }

        IsLoading = true;

        if (Math.Abs(state.Progress - (-1)) < 2) // indeterminate (WebView2)
        {
            IsIndeterminate = false; // we animate manually
            StartIndeterminateAnimation();
        }
        else // real progress (Search)
        {
            StopIndeterminateTimer();
            IsIndeterminate = false;
            LoaderProgress = state.Progress;
        }
    }

    // Simulated asymptotic crawl for WebView2 (same as browser chrome behavior)
    private void StartIndeterminateAnimation()
    {
        LoaderProgress = 5;
        _indeterminateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _indeterminateTimer.Tick += (_, _) =>
        {
            // Approach 85% asymptotically, never reach it until NavigationCompleted
            LoaderProgress += (85 - LoaderProgress) * 0.04;
        };
        _indeterminateTimer.Start();
    }

    private void StopIndeterminateTimer()
    {
        _indeterminateTimer?.Stop();
        _indeterminateTimer = null;
    }
}