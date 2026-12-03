using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.ImportManager;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services;
using ImageViewer_AVN.Services.ScrapingEngine;
using ImageViewer_AVN.Services.Steam;
using ImageViewer_AVN.Services.VNEngineServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using RelayCommand = ImageViewer_AVN.Commands.RelayCommand;
using RenpyService = ImageViewer_AVN.Services.VNEngineServices.RenpyService;

namespace ImageViewer_AVN.ViewModels.Workspaces.ImportManager;

public class ImportManagerViewModel : WorkspaceViewModel
{
    private readonly ImportRepo _importRepo;
    private readonly ScrapingEngine _scrapingEngine;
    private readonly GlobalContext _globalContext;
    private readonly RenpyService _renpyService;
    private readonly ExtractZipService _extractZipService;
    private readonly TyranoService _tyranoService;
    private readonly ILogger<ImportManagerViewModel> _logger;
    private readonly EngineDetectorService _engineDetectorService;
    private readonly SteamInstallWatcher _steamWatcher;

    public ObservableCollection<ImportManagerTab> Tabs { get; private set; } = [];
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

    private ImportManagerTab? _selectedTab;

    public ImportManagerTab? SelectedTab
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

    public ImportManagerViewModel(ImportRepo importRepo, ScrapingEngine scrapingEngine,
        GlobalContext global, RenpyService renpyService, TyranoService tyranoService,
        ExtractZipService extractZipService,
        EngineDetectorService engineDetectorService,
        SteamInstallWatcher steamWatcher,
        ILogger<ImportManagerViewModel> logger)
    {
        DisplayName = "Import Manager";

        _logger = logger;
        _importRepo = importRepo;
        _scrapingEngine = scrapingEngine;
        _globalContext = global;
        _extractZipService = extractZipService;
        _defaultDownloadDirectory = _globalContext.GetSetting(SettingsIv.DefaultDownloadDirectory);
        _renpyService = renpyService;
        _tyranoService = tyranoService;
        _engineDetectorService = engineDetectorService;
        _steamWatcher = steamWatcher;

        BuildTabs();
        _selectedTab = Tabs[0];

        FilteredDownloads = CollectionViewSource.GetDefaultView(Imports);
        FilteredDownloads.Filter = null; // show all by default

        // Observe Events
        _scrapingEngine.ImportStatusUpdated += (_, _) =>
        {
            Application.Current.Dispatcher.Invoke(() => { FilteredDownloads.Refresh(); });
        };

        // Steam client installs: listed while downloading, imported automatically once Steam finishes.
        _steamWatcher.InstallStarted += (_, install) =>
        {
            if (!Imports.Any(i => i.IntentId == install.Import.IntentId))
                InsertImportByDate(install.Import);
            FilteredDownloads.Refresh();
            UpdateCounts();
        };
        _steamWatcher.InstallCompleted += (_, install) =>
        {
            FilteredDownloads.Refresh();
            _ = OnPlayCommand(install.Import);
        };
        _steamWatcher.InstallFailed += (_, _) => FilteredDownloads.Refresh();

        // Commands
        RemoveCommand = new RelayCommand(param =>
        {
            if (param is not ImportIntent intent) return;
            _ = OnRemove(intent);
        });

        RetryCommand = new RelayCommand(param =>
        {
            if (param is not ImportIntent intent) return;
            // A Steam install that failed before Steam finished has no folder yet: ask Steam again.
            if (intent.GameFolder is null && SteamInstallWatcher.AppIdFrom(intent) != null)
            {
                _steamWatcher.Retry(intent);
                FilteredDownloads.Refresh();
                return;
            }

            intent.PagesReceived = 0;
            _ = OnPlayCommand(intent);
        });

        PlayCommand = new RelayCommand(param =>
        {
            if (param is not ImportIntent intent) return;
            _ = OnPlayCommand(intent);
        });

        TabCloseCommand = new RelayCommand(_ => { });
        NewTabCommand = new RelayCommand(_ => { });
        AddToManagerCommand = new RelayCommand(OnAddFromDevice);
        SelectDefaultDirectoryCommand = new RelayCommand(OnSelectDirectory);

        ViewInLibraryCommand = new RelayCommand(param =>
        {
            if (param is not ImportIntent intent) return;
            // todo
        });
    }

    private void OnSelectedTabChanged(string tabTitle)
    {
        FilteredDownloads.Filter = tabTitle switch
        {
            "Completed" => x => ((ImportIntent)x).Status == ImportStatus.Imported,
            "Queued" => x =>
                ((ImportIntent)x).Status == ImportStatus.Downloading ||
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
        _defaultDownloadDirectory = _globalContext.GetSetting(SettingsIv.DefaultDownloadDirectory);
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

    private void OnAddFromDevice(object? o)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Game To Add To Import Manager",
            InitialDirectory = string.IsNullOrWhiteSpace(DefaultDownloadDirectory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : DefaultDownloadDirectory
        };

        if (dialog.ShowDialog() != true) return;

        var gameFolder = dialog.FolderName;
        var avnId = Guid.NewGuid();
        var fileName = Path.GetFileName(gameFolder);
        var totalBytes = Directory
            .GetFiles(gameFolder, "*", SearchOption.AllDirectories)
            .Sum(f => new FileInfo(f).Length);

        var ii = new ImportIntent
        {
            IntentId = Guid.NewGuid(),
            AvnId = avnId,
            SourceUrl = "Device",
            Status = ImportStatus.PendingImport,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            TotalPages = 0,
            TotalBytesReceived = 0L,
            FileName = fileName,
            DownloadedFilePath = null,
            TotalBytes = totalBytes,
            GameFolder = gameFolder
        };

        _importRepo.AddImportIntent(ii);
        InsertImportByDate(ii);
        OnPropertyChanged(nameof(TotalCount));
    }

    private void BuildTabs()
    {
        Tabs =
        [
            new ImportManagerTab
            {
                Title = "All"
            },

            new ImportManagerTab
            {
                Title = "Queued",
                FilterByString = "Status =  " + (int)ImportStatus.PendingImport
            },

            new ImportManagerTab
            {
                Title = "Completed",
                FilterByString = "Status = " + (int)ImportStatus.Imported
            },

            new ImportManagerTab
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
        ii.ExtractProgress = new Progress<double>(value => { ii.ExtractProgressValue = value * 100.0; });
        ii.Status = ImportStatus.Importing;

        try
        {
            switch (ii.FileType)
            {
                case FileTypes.Torrent:
                    string[] args = [];
                    var username = args.Length > 1 ? args[1] : null;
                    var password = args.Length > 2 ? args[2] : null;

                    ii.Status = ImportStatus.Importing;
                    FilteredDownloads.Refresh();
                    _ = _importRepo.UpdateImportIntent(ii);
                    await Task.Run(() => _scrapingEngine.Run(ii.IntentId, username ?? "", password ?? ""));
                    break;
                case FileTypes.Zip:
                    ii.StatusLabel = "Unzipping";
                    // 'unzipping' phase
                    await _extractZipService.UnzipAsync(ii);
                    break;
            }

            // extracting phase   
            if (ii.GameFolder is null)
                throw new Exception("GameFolder is null");

            ii.StatusLabel = "Extracting";

            var engine = _engineDetectorService.Detect(ii);
            VnEngineService engineService;
            switch (engine)
            {
                case VNEngine.RenPy:
                    engineService = _renpyService;
                    await _renpyService.EnsureUnrpaInstalledAsync();
                    break;
                case VNEngine.TyranoBuilder:
                    engineService = _tyranoService;
                    break;
                case VNEngine.Godot:
                    throw new Exception("Godot is an unsupported Game Engine");
                case VNEngine.Unknown:
                default:
                    throw new Exception("Unknown VNEngine");
            }

            await engineService.ExtractGameAsync(ii);
        }
        catch (Exception exc)
        {
            ii.Status = ImportStatus.Failed;
            ii.StatusLabel = "Error Saving to Directory";
            ii.FailureReason = exc.Message;
            _logger.LogError(exc, "ImportManagerViewModel.cs > OnPlayCommand()");
            await Console.Error.WriteLineAsync("ImportManagerViewModel.cs > OnPlayCommand() :: " + exc.Message);
        }
    }

    private void UpdateCounts()
    {
        OnPropertyChanged(nameof(TotalCount));
    }

    private async Task OnRemove(object? item)
    {
        if (item is not ImportIntent ii) return;
        if (ii.Status == ImportStatus.Downloading)
            _steamWatcher.StopTracking(ii.IntentId, markFailed: false); // Steam keeps installing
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
                    // Rows added this session (from device / Steam) are already listed.
                    if (Imports.Any(i => i.IntentId == intent.IntentId)) continue;
                    if (intent.Status == ImportStatus.Imported)
                        intent.ExtractProgressValue = 100.0;
                    InsertImportByDate(intent);
                    _steamWatcher.Resume(intent); // Steam install still running from the last session
                }
                UpdateCounts();
            });
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync(
                $"ImportManagerViewModel.cs > ReadImports() Exception :: {e.Message}");
        }
    }
}