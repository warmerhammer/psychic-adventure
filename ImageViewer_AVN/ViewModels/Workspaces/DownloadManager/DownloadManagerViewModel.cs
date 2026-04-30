using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.DownloadManager;
using ImageViewer_AVN.Repos;
using ImageViewer_AVN.Services.ScrapingEngine;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Commands_RelayCommand = ImageViewer_AVN.Commands.RelayCommand;
using RelayCommand = ImageViewer_AVN.Commands.RelayCommand;

namespace ImageViewer_AVN.ViewModels.Workspaces.DownloadManager;

public class DownloadManagerViewModel : WorkspaceViewModel
{
    private readonly ImportRepo _importRepo;
    private readonly ScrapingEngine _scrapingEngine;
    private readonly GlobalContext _globalContext;

    public ObservableCollection<DownloadManagerTab> Tabs { get; private set; } = [];
    private ObservableCollection<ImportIntent> Imports { get; } = [];
    public ICollectionView FilteredDownloads { get; }

    public int TotalCount => Imports.Count;

    private string _defaultDownloadDirectory;

    public string DefaultDownloadDirectory
    {
        get => _defaultDownloadDirectory;
        set
        {
            _defaultDownloadDirectory = value;
            OnPropertyChanged(nameof(DefaultDownloadDirectory));
        }
    }

    private DownloadManagerTab? _selectedTab;

    public DownloadManagerTab? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (_selectedTab == value) return;
            _selectedTab = value;
            OnSelectedTabChanged(_selectedTab!.Title);
            OnPropertyChanged(nameof(SelectedTab));
        }
    }

    public ICommand RemoveCommand { get; }
    public ICommand RetryCommand { get; }
    public ICommand PlayCommand { get; }
    public ICommand TabCloseCommand { get; }
    public ICommand AddToManagerCommand { get; }
    public ICommand SelectDefaultDirectoryCommand { get; }
    public ICommand ViewInLibraryCommand { get; }

    public ICommand NewTabCommand { get; }

    public DownloadManagerViewModel(ImportRepo importRepo, ScrapingEngine scrapingEngine,
        GlobalContext global)
    {
        DisplayName = "Downloads";

        _importRepo = importRepo;
        _scrapingEngine = scrapingEngine;
        _globalContext = global;
        _defaultDownloadDirectory = _globalContext.GetSetting("DefaultDownloadDirectory");

        BuildTabs();
        _selectedTab = Tabs[0];

        FilteredDownloads = CollectionViewSource.GetDefaultView(Imports);
        FilteredDownloads.Filter = null; // show all by default

        // Observe Events
        _scrapingEngine.ImportStatusUpdated += (_, _) =>
        {
            Application.Current.Dispatcher.Invoke(() => { FilteredDownloads.Refresh(); });
        };

        // Commands
        RemoveCommand = new AsyncRelayCommand<ImportIntent>(OnRemove);
        RetryCommand = new Commands_RelayCommand(p =>
        {
            if (p is ImportIntent d) d.PagesReceived = 0;
        });
        PlayCommand = new AsyncRelayCommand<ImportIntent>(OnPlayCommand);
        TabCloseCommand = new Commands_RelayCommand(_ => { });
        NewTabCommand = new Commands_RelayCommand(_ => { });
        AddToManagerCommand = new Commands_RelayCommand(OnAddFromUrl);
        SelectDefaultDirectoryCommand = new Commands_RelayCommand(OnSelectDirectory);
        ViewInLibraryCommand = new Commands_RelayCommand(_ => { });
    }

    private void OnSelectedTabChanged(string tabTitle)
    {
        FilteredDownloads.Filter = tabTitle switch
        {
            "Completed" => x => ((ImportIntent)x).Status == ImportStatus.Imported,
            "Queued" => x =>
                ((ImportIntent)x).Status == ImportStatus.PendingImport ||
                ((ImportIntent)x).Status == ImportStatus.IsTorrent,
            "Failed" => x => ((ImportIntent)x).Status == ImportStatus.Failed,
            _ => null // "All" - no filter
        };
    }

    public async Task OnUnloadAsync()
    {
        await _importRepo.UpdateImportIntentsOnExit();
    }

    public async Task InitializeAsync()
    {
        await _globalContext.Initialization; // Wait for GlobalContext to finish loading
        _defaultDownloadDirectory = _globalContext.GetSetting("DefaultDownloadDirectory");
        await ReadAllImports();
    }

    private void OnSelectDirectory(object? o)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Default Download Directory",
            InitialDirectory = string.IsNullOrWhiteSpace(DefaultDownloadDirectory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : DefaultDownloadDirectory
        };

        if (dialog.ShowDialog() != true) return;
        DefaultDownloadDirectory = dialog.FolderName;
        _globalContext.SetSetting("DefaultDownloadDirectory", DefaultDownloadDirectory);
    }

    private void OnAddFromUrl(object? o)
    {
        var url = SearchQuery;
        var comicId = Guid.NewGuid();

        var basePath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var comicFolder = Path.Combine(basePath, comicId.ToString());
        var fileName = Path.GetFileName(basePath);
        var targetOriginalFolder = Path.Combine(comicFolder, "Original"); // ...\Library\{ComicId}\Original\
        Directory.CreateDirectory(targetOriginalFolder);


        var ii = new ImportIntent
        {
            IntentId = Guid.NewGuid(),
            ComicId = comicId,
            SourceUrl = url,
            TargetOriginalFolder = targetOriginalFolder,
            Status = ImportStatus.PendingImport,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            TotalPages = 0,
            TotalBytesReceived = 0L,
            FileName = url,
            DownloadedFilePath = DefaultDownloadDirectory
        };

        _importRepo.AddImportIntent(ii);
        InsertImportByDate(ii);
        OnPropertyChanged(nameof(TotalCount));
    }

    private void BuildTabs()
    {
        Tabs =
        [
            new DownloadManagerTab
            {
                Title = "All"
            },

            new DownloadManagerTab
            {
                Title = "Queued",
                FilterByString = "Status =  " + (int)ImportStatus.PendingImport
            },

            new DownloadManagerTab
            {
                Title = "Completed",
                FilterByString = "Status = " + (int)ImportStatus.Imported
            },

            new DownloadManagerTab
            {
                Title = "Failed",
                FilterByString = "Status =  " + (int)ImportStatus.Failed + " OR Status = " +
                                 (int)ImportStatus.Rejected
            }
        ];
    }

    private async Task OnPlayCommand(ImportIntent? ii)
    {
        if (ii is null) return;
        string[] args = [];
        var username = args.Length > 1 ? args[1] : null;
        var password = args.Length > 2 ? args[2] : null;

        ii.Status = ImportStatus.Importing;
        FilteredDownloads.Refresh();
        _ = _importRepo.UpdateImportIntent(ii);
        await Task.Run(() => _scrapingEngine.Run(ii.IntentId, username ?? "", password ?? ""));
    }

    private void UpdateCounts()
    {
        OnPropertyChanged(nameof(TotalCount));
    }

    private async Task OnRemove(object? item)
    {
        if (item is not ImportIntent ii) return;
        Imports.Remove(ii);
        if (_importRepo.ByIntentId.TryGetValue(ii.IntentId, out var importIntent))
            await _importRepo.DeleteImportIntent(importIntent);

        UpdateCounts();
    }

    private void InsertImportByDate(ImportIntent intent)
    {
        // find the first existing item that is older than the new intent
        var olderItem = Imports.FirstOrDefault(d => d.CreatedAtUtc < intent.CreatedAtUtc);

        if (olderItem is null)
            Imports.Add(intent); // oldest, goes to bottom
        else
            Imports.Insert(Imports.IndexOf(olderItem), intent); // insert before the older item
    }

    private async Task ReadAllImports()
    {
        try
        {
            var newIntents = await _importRepo.GetAllImportsByCreatedDate();

            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                foreach (var intent in newIntents)
                {
                    InsertImportByDate(intent);
                }
            });
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync(
                $"DownloadManagerViewModel.cs > ReadImports() Exception :: {e.Message}");
        }
    }
}