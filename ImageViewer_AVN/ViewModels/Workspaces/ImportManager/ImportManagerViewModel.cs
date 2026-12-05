using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImageViewer_AVN.ViewModels.Workspaces.ImportManager;

/// <summary>Folder and file pickers, replaceable in tests.</summary>
public interface IImportDialogs
{
    string? PickFolder(string title, string? initialFolder);
    string? PickArchive(string? initialFolder);
}

public sealed class WpfImportDialogs : IImportDialogs
{
    public string? PickFolder(string title, string? initialFolder)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = title };
        if (!string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder)) dialog.InitialDirectory = initialFolder;
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? PickArchive(string? initialFolder)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose an archive to import",
            Filter = "Archives (*.zip;*.7z;*.rar)|*.zip;*.7z;*.rar",
            CheckFileExists = true
        };
        if (!string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder)) dialog.InitialDirectory = initialFolder;
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}

/// <summary>A choice in a destination dropdown: a collection, or "+ New collection…".</summary>
public sealed record DestinationOption(Guid Id, string Name, bool IsNewCollection = false)
{
    public static readonly DestinationOption NewCollection = new(NewCollectionId, "+ New collection…", true);

    /// <summary>The id the "+ New collection…" choice carries, so a row's DestinationId can select it.</summary>
    public static Guid NewCollectionId { get; } = new("7f1d4c3e-0000-4000-8000-00000000c0de");

    public override string ToString() => Name;
}

/// <summary>One imported visual novel in the History tab.</summary>
public sealed class ImportHistoryRow(ImportHistoryRecord record, ImportManagerViewModel owner) : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    public ImportHistoryRecord Record { get; } = record;
    public string Title => Record.Title.Length > 0 ? Record.Title : Path.GetFileName(Record.DestinationPath ?? Record.SourcePath);
    public string ImportedAtText => Record.At.LocalDateTime.ToString("g");
    public string Engine => Record.Engine is null or "Unknown" ? "—" : VnDetector.DisplayName(Record.Engine);
    public string SourceName => Path.GetFileName(Record.SourcePath);

    /// <summary>"Matched wishlist entry: …" and the like; null for a plain import.</summary>
    public string? Note => Record.Note;

    /// <summary>The collection it's in now (it may have been moved since), or where it was imported to.</summary>
    public string DestinationName
    {
        get
        {
            var entry = Record.LibraryEntryId is { } id ? owner.Library.FindEntry(id) : null;
            var collection = entry != null ? owner.Library.Collections.FirstOrDefault(c => c.Id == entry.CollectionId) : null;
            return collection?.Name ?? Path.GetFileName(Path.GetDirectoryName(Record.DestinationPath ?? "")) ?? "—";
        }
    }

    /// <summary>Where the visual novel is now; null when it's no longer in the library.</summary>
    public string? CurrentPath => Record.LibraryEntryId is { } id ? owner.Library.FindEntry(id)?.Path : null;

    public bool IsInLibrary => CurrentPath != null;

    public ICommand ShowInLibraryCommand => new RelayCommand(() => owner.ShowInLibrary(this));
    public ICommand OpenFolderCommand => new RelayCommand(() => owner.OpenFolder(this));

    public void Refresh() => OnPropertyChanged(string.Empty);

}

/// <summary>
/// The Import Manager page: settings (sync directory, watch folders, default destination), the New tab (downloads
/// waiting to be imported, with per-row destinations and bulk actions) and the History tab.
/// </summary>
public sealed class ImportManagerViewModel : WorkspaceViewModel
{
    private static readonly TimeSpan InfoMessageDuration = TimeSpan.FromSeconds(8);

    private readonly ImportQueue _queue;
    private readonly ILibrarySettings _settings;
    private readonly IImportDialogs _dialogs;
    private readonly IVnTitlePicker? _titlePicker;
    private readonly IMessenger? _messenger;
    private readonly ILogger _logger;
    private readonly DispatcherTimer? _messageTimer;
    private readonly Dictionary<Guid, Guid?> _lastDestination = [];

    private int _selectedTabIndex;
    private bool _isWatchFoldersOpen;
    private string? _message;
    private bool _messageIsError;
    private bool _isCreatingCollection;
    private string _newCollectionName = "";
    private string? _newCollectionError;
    private Action<Guid>? _afterNewCollection;
    private Action? _cancelNewCollection;
    private int _selectedCount;
    private bool _syncingDefault;

    public ImportManagerViewModel(ImportQueue queue, LibraryService library, ILibrarySettings settings,
        IImportDialogs dialogs, IMessenger? messenger = null, ILogger<ImportManagerViewModel>? logger = null,
        SteamSettingsViewModel? steamSettings = null, IVnTitlePicker? titlePicker = null)
    {
        DisplayName = "Import Manager";
        Steam = steamSettings;
        _queue = queue;
        Library = library;
        _settings = settings;
        _dialogs = dialogs;
        _titlePicker = titlePicker;
        _messenger = messenger;
        _logger = (ILogger?)logger ?? NullLogger.Instance;

        if (Dispatcher.FromThread(Thread.CurrentThread) != null)
        {
            _messageTimer = new DispatcherTimer { Interval = InfoMessageDuration };
            _messageTimer.Tick += (_, _) => DismissMessage();
        }

        ChangeSyncDirectoryCommand = new AsyncRelayCommand(ChangeSyncDirectoryAsync);
        OpenSyncDirectoryCommand = new RelayCommand(() => OpenInExplorer(Library.SyncDirectory));
        ToggleWatchFoldersCommand = new RelayCommand(() => IsWatchFoldersOpen = !IsWatchFoldersOpen);
        AddWatchFolderCommand = new AsyncRelayCommand(AddWatchFolderAsync);
        RemoveWatchFolderCommand = new AsyncRelayCommand<string>(RemoveWatchFolderAsync);
        ScanFolderCommand = new AsyncRelayCommand<string>(ScanFolderAsync);
        ScanAllCommand = new AsyncRelayCommand(ScanAllAsync);
        AddArchiveCommand = new AsyncRelayCommand(AddArchiveAsync);

        ImportCommand = new AsyncRelayCommand<ImportItem>(item => item == null ? Task.CompletedTask : ImportAsync([item]));
        CancelImportCommand = new RelayCommand<ImportItem>(item => { if (item != null) _queue.Cancel(item); });
        DismissCommand = new AsyncRelayCommand<ImportItem>(item => item == null ? Task.CompletedTask : _queue.DismissAsync([item]));
        ShowInExplorerCommand = new RelayCommand<ImportItem>(item => ShowFileInExplorer(item?.Path));
        ImportSelectedCommand = new AsyncRelayCommand(() => ImportAsync(SelectedItems.ToList()));
        DismissSelectedCommand = new AsyncRelayCommand(() => _queue.DismissAsync(SelectedItems.ToList()));
        ClearSelectionCommand = new RelayCommand(() => { foreach (var item in Items) item.IsSelected = false; });

        AcceptMatchCommand = new RelayCommand<ImportItem>(item => { if (item != null) _queue.AcceptMatch(item); });
        ChangeMatchCommand = new RelayCommand<ImportItem>(PickTitle);
        ClearMatchCommand = new RelayCommand<ImportItem>(item => { if (item != null) _queue.ClearMatch(item); });

        CommitNewCollectionCommand = new AsyncRelayCommand(CommitNewCollectionAsync);
        CancelNewCollectionCommand = new RelayCommand(CancelNewCollection);
        DismissMessageCommand = new RelayCommand(DismissMessage);

        Items.CollectionChanged += OnItemsChanged;
        foreach (var item in Items) Track(item);
        _queue.History.CollectionChanged += (_, _) => RebuildHistory();
        _queue.Imported += OnImported;
        Library.Changed += (_, _) => OnLibraryChanged();

        RebuildDestinations();
        RebuildHistory();
    }

    internal LibraryService Library { get; }

    // ================================================================ tabs

    /// <summary>0 = New, 1 = History.</summary>
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SetField(ref _selectedTabIndex, value);
    }

    public int NewCount => Items.Count;

    // ================================================================ settings strip

    public string SyncDirectory => Library.SyncDirectory ?? _settings.VnSyncDirectory;

    public ObservableCollection<string> WatchFolders { get; } = [];

    public string WatchFoldersSummary => WatchFolders.Count switch
    {
        0 => "None",
        1 => FolderLabel(WatchFolders[0]),
        _ => $"{FolderLabel(WatchFolders[0])} + {WatchFolders.Count - 1} more"
    };

    /// <summary>The Steam library settings in the strip; null when built without them (tests).</summary>
    public SteamSettingsViewModel? Steam { get; }

    public bool HasSteamSettings => Steam != null;

    public bool IsWatchFoldersOpen
    {
        get => _isWatchFoldersOpen;
        set => SetField(ref _isWatchFoldersOpen, value);
    }

    /// <summary>Collections, then "+ New collection…". Shared by every destination dropdown.</summary>
    public ObservableCollection<DestinationOption> Destinations { get; } = [];

    /// <summary>The default destination for new downloads (bound to the settings dropdown).</summary>
    public Guid? DefaultDestinationId
    {
        get => Library.DefaultDestination?.Id;
        set
        {
            if (_syncingDefault || value == null || value == DefaultDestinationId) return;
            if (value == DestinationOption.NewCollectionId)
            {
                RaiseLater(nameof(DefaultDestinationId)); // put the dropdown back until the collection exists
                StartNewCollection(id => SetDefaultDestination(id), () => RaiseLater(nameof(DefaultDestinationId)));
                return;
            }

            SetDefaultDestination(value.Value);
        }
    }

    private void SetDefaultDestination(Guid id)
    {
        _settings.DefaultDestinationCollectionId = Library.ReadLater?.Id == id ? null : id;
        OnPropertyChanged(nameof(DefaultDestinationId));
    }

    // ================================================================ matching downloads to titles

    /// <summary>Confirms the suggested title ("Wishlist: …" / "Catalog: …"); the import then links to it.</summary>
    public ICommand AcceptMatchCommand { get; }

    /// <summary>"Change" and "Link to a title…": the user picks the title in the title picker.</summary>
    public ICommand ChangeMatchCommand { get; }

    /// <summary>Drops the suggestion or confirmed match; the import then links to nothing.</summary>
    public ICommand ClearMatchCommand { get; }

    private void PickTitle(ImportItem? item)
    {
        if (item == null || item.IsBusy || _titlePicker == null) return;
        var current = item.Match ?? item.Suggestion;
        var match = _titlePicker.Pick(item.FileName, current?.Title ?? DownloadNames.Clean(item.FileName));
        if (match != null) _queue.SetMatch(item, match);
    }

    public ICommand ChangeSyncDirectoryCommand { get; }
    public ICommand OpenSyncDirectoryCommand { get; }
    public ICommand ToggleWatchFoldersCommand { get; }
    public ICommand AddWatchFolderCommand { get; }
    public ICommand RemoveWatchFolderCommand { get; }
    public ICommand ScanFolderCommand { get; }
    public ICommand ScanAllCommand { get; }
    public ICommand AddArchiveCommand { get; }

    private async Task ChangeSyncDirectoryAsync()
    {
        var folder = _dialogs.PickFolder("Choose the visual novel sync directory", SyncDirectory);
        if (folder == null) return;
        if (_settings.WatchFolders.Any(w => IsSameOrInside(folder, w) || IsSameOrInside(w, folder)))
        {
            ShowMessage("The sync directory can't be a watch folder, or inside one (or contain one). Choose another folder.", true);
            return;
        }

        await RunAsync("Changing the sync directory", async () =>
        {
            await Library.ChangeSyncDirectoryAsync(folder);
            OnPropertyChanged(nameof(SyncDirectory));
            ShowMessage($"The library now shows {folder}. Nothing was moved.");
        });
    }

    private async Task AddWatchFolderAsync()
    {
        var folder = _dialogs.PickFolder("Choose a folder to watch for downloads", WatchFolders.FirstOrDefault());
        if (folder == null) return;
        if (Library.SyncDirectory is { } sync && (IsSameOrInside(folder, sync) || IsSameOrInside(sync, folder)))
        {
            ShowMessage("A watch folder can't be the sync directory, or inside it. Choose another folder.", true);
            return;
        }

        await RunAsync("Adding the watch folder", async () =>
        {
            await _queue.AddWatchFolderAsync(folder);
            SyncWatchFolders();
            ShowMessage($"Watching {FolderLabel(folder)}. Downloads that finish from now on are listed; use Scan now for older files.");
        });
    }

    private Task RemoveWatchFolderAsync(string? folder) => folder == null
        ? Task.CompletedTask
        : RunAsync("Removing the watch folder", async () =>
        {
            await _queue.RemoveWatchFolderAsync(folder);
            SyncWatchFolders();
        });

    private Task ScanFolderAsync(string? folder) => folder == null
        ? Task.CompletedTask
        : RunAsync("Scanning", async () =>
        {
            var added = await _queue.ScanFolderAsync(folder);
            ShowMessage(added == 0 ? $"Nothing new in {FolderLabel(folder)}." : $"Found {Plural(added, "file")} in {FolderLabel(folder)}.");
        });

    private Task ScanAllAsync() => RunAsync("Scanning", async () =>
    {
        var added = 0;
        foreach (var folder in WatchFolders.ToList()) added += await _queue.ScanFolderAsync(folder);
        ShowMessage(added == 0 ? "Nothing new in the watch folders." : $"Found {Plural(added, "file")} in the watch folders.");
    });

    private Task AddArchiveAsync()
    {
        var path = _dialogs.PickArchive(WatchFolders.FirstOrDefault());
        return path == null ? Task.CompletedTask : RunAsync("Adding the archive", () => _queue.AddFileAsync(path));
    }

    private void SyncWatchFolders()
    {
        WatchFolders.Clear();
        foreach (var folder in _queue.WatchFolders) WatchFolders.Add(folder);
        OnPropertyChanged(nameof(WatchFoldersSummary));
    }

    // ================================================================ New tab

    public ObservableCollection<ImportItem> Items => _queue.Items;

    public IEnumerable<ImportItem> SelectedItems => Items.Where(i => i.IsSelected);

    public int SelectedCount
    {
        get => _selectedCount;
        private set
        {
            if (SetField(ref _selectedCount, value)) OnPropertyChanged(nameof(HasSelection));
        }
    }

    public bool HasSelection => SelectedCount > 0;

    /// <summary>Bulk "Set destination": choosing a collection applies it to the selected rows, then resets.</summary>
    public DestinationOption? BulkDestination
    {
        get => null;
        set
        {
            if (value == null) return;
            var targets = SelectedItems.ToList();
            if (value.IsNewCollection)
                StartNewCollection(id => _queue.SetDestination(targets, id), null);
            else
                _queue.SetDestination(targets, value.Id);
            RaiseLater(nameof(BulkDestination));
        }
    }

    public ICommand ImportCommand { get; }
    public ICommand CancelImportCommand { get; }
    public ICommand DismissCommand { get; }
    public ICommand ShowInExplorerCommand { get; }
    public ICommand ImportSelectedCommand { get; }
    public ICommand DismissSelectedCommand { get; }
    public ICommand ClearSelectionCommand { get; }

    private async Task ImportAsync(IReadOnlyList<ImportItem> items)
    {
        var archives = items.Where(i => i.CanImport).ToList();
        if (archives.Count == 0)
        {
            if (items.Any(i => i.IsInstaller)) ShowMessage("Installers aren't imported. Run them yourself if you trust them.");
            return;
        }

        await RunAsync("Importing", () => _queue.ImportAsync(archives));
        var failed = archives.Count(i => i.Status == ImportItemStatus.NeedsAttention);
        if (failed > 0)
            ShowMessage(failed == 1 && archives.Count == 1
                ? $"“{archives[0].FileName}” needs attention: {archives[0].Reason}"
                : $"{Plural(failed, "import")} need attention. The reason is shown under each name.", true);
    }

    private void OnImported(ImportItem item, ImportResult result)
    {
        var collection = Library.Collections.FirstOrDefault(c => c.Id == result.Entry.CollectionId)?.Name ?? "the library";
        var archive = result.Archive switch
        {
            ArchiveDisposition.Recycled => " The archive went to the Recycle Bin.",
            ArchiveDisposition.RecycleFailed => " The archive couldn't be sent to the Recycle Bin, so it was kept.",
            _ => ""
        };
        ShowMessage($"Imported “{result.Entry.Title}” into {collection}.{archive}");
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
            foreach (ImportItem item in e.OldItems)
            {
                item.PropertyChanged -= OnItemPropertyChanged;
                _lastDestination.Remove(item.Id);
            }

        if (e.NewItems != null)
            foreach (ImportItem item in e.NewItems)
                Track(item);
        if (e.Action == NotifyCollectionChangedAction.Reset)
            foreach (var item in Items)
                Track(item);

        OnPropertyChanged(nameof(NewCount));
        SelectedCount = SelectedItems.Count();
    }

    private void Track(ImportItem item)
    {
        item.PropertyChanged -= OnItemPropertyChanged;
        item.PropertyChanged += OnItemPropertyChanged;
        _lastDestination[item.Id] = item.DestinationId;
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ImportItem item) return;
        switch (e.PropertyName)
        {
            case nameof(ImportItem.IsSelected):
                SelectedCount = SelectedItems.Count();
                break;
            case nameof(ImportItem.DestinationId) when item.DestinationId == DestinationOption.NewCollectionId:
                // "+ New collection…" in a row's dropdown: go back to the previous choice until the new one exists.
                var previous = _lastDestination.GetValueOrDefault(item.Id);
                Dispatch(() => item.DestinationId = previous);
                StartNewCollection(id => item.DestinationId = id, null);
                break;
            case nameof(ImportItem.DestinationId):
                _lastDestination[item.Id] = item.DestinationId;
                break;
        }
    }

    // ================================================================ "+ New collection…"

    public bool IsCreatingCollection
    {
        get => _isCreatingCollection;
        private set => SetField(ref _isCreatingCollection, value);
    }

    public string NewCollectionName
    {
        get => _newCollectionName;
        set
        {
            if (SetField(ref _newCollectionName, value))
                NewCollectionError = string.IsNullOrWhiteSpace(value) ? null : Library.ValidateCollectionName(value);
        }
    }

    public string? NewCollectionError
    {
        get => _newCollectionError;
        private set => SetField(ref _newCollectionError, value);
    }

    public IAsyncRelayCommand CommitNewCollectionCommand { get; }
    public ICommand CancelNewCollectionCommand { get; }

    /// <summary>Opens the inline "new collection" box; <paramref name="then"/> receives the new collection's id.</summary>
    private void StartNewCollection(Action<Guid> then, Action? cancelled)
    {
        _afterNewCollection = then;
        _cancelNewCollection = cancelled;
        _newCollectionName = "";
        OnPropertyChanged(nameof(NewCollectionName));
        NewCollectionError = null;
        IsCreatingCollection = true;
    }

    private async Task CommitNewCollectionAsync()
    {
        var error = Library.ValidateCollectionName(NewCollectionName);
        if (error != null)
        {
            NewCollectionError = error;
            return;
        }

        try
        {
            var collection = await Library.CreateCollectionAsync(NewCollectionName.Trim());
            IsCreatingCollection = false;
            var then = _afterNewCollection;
            _afterNewCollection = null;
            _cancelNewCollection = null;
            RebuildDestinations();
            then?.Invoke(collection.Id);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            NewCollectionError = e.Message;
        }
    }

    private void CancelNewCollection()
    {
        IsCreatingCollection = false;
        _afterNewCollection = null;
        var cancelled = _cancelNewCollection;
        _cancelNewCollection = null;
        cancelled?.Invoke();
    }

    // ================================================================ History tab

    public ObservableCollection<ImportHistoryRow> History { get; } = [];

    public bool HasHistory => History.Count > 0;

    private void RebuildHistory()
    {
        History.Clear();
        foreach (var record in _queue.History) History.Add(new ImportHistoryRow(record, this));
        OnPropertyChanged(nameof(HasHistory));
    }

    internal void ShowInLibrary(ImportHistoryRow row)
    {
        if (row.Record.LibraryEntryId is not { } id || Library.FindEntry(id) == null)
        {
            ShowMessage($"“{row.Title}” is no longer in the library.", true);
            return;
        }

        _messenger?.Send(new NavigateTo("Library"));
        _messenger?.Send(new ShowLibraryEntry(id));
    }

    internal void OpenFolder(ImportHistoryRow row)
    {
        if (row.CurrentPath is { } path && Directory.Exists(path)) OpenInExplorer(path);
        else ShowMessage($"“{row.Title}” is no longer in the library.", true);
    }

    // ================================================================ messages

    public string? Message
    {
        get => _message;
        private set
        {
            if (SetField(ref _message, value)) OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool MessageIsError
    {
        get => _messageIsError;
        private set => SetField(ref _messageIsError, value);
    }

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public ICommand DismissMessageCommand { get; }

    public void ShowMessage(string text, bool isError = false)
    {
        Message = text;
        MessageIsError = isError;
        _messageTimer?.Stop();
        if (!isError) _messageTimer?.Start();
    }

    private void DismissMessage()
    {
        _messageTimer?.Stop();
        Message = null;
        MessageIsError = false;
    }

    // ================================================================ lifecycle

    /// <summary>Starts the queue (watching, and listing what arrived while the app was closed).</summary>
    public async Task InitializeAsync()
    {
        try
        {
            await _queue.StartAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Import Manager failed to start");
            ShowMessage($"Watching for downloads failed to start: {e.Message}", true);
        }

        SyncWatchFolders();
        OnPropertyChanged(nameof(SyncDirectory));
        OnPropertyChanged(nameof(DefaultDestinationId));
    }

    private void OnLibraryChanged()
    {
        RebuildDestinations();
        OnPropertyChanged(nameof(SyncDirectory));
        foreach (var row in History) row.Refresh();
    }

    private void RebuildDestinations()
    {
        var wanted = Library.Collections.Select(c => new DestinationOption(c.Id, c.Name)).Append(DestinationOption.NewCollection).ToList();
        if (wanted.SequenceEqual(Destinations)) return;

        _syncingDefault = true;
        try
        {
            // Rows bind SelectedValue to Id; replacing the options in place keeps their selections.
            for (var i = 0; i < wanted.Count; i++)
            {
                if (i < Destinations.Count && Destinations[i].Equals(wanted[i])) continue;
                if (i < Destinations.Count) Destinations[i] = wanted[i];
                else Destinations.Add(wanted[i]);
            }

            while (Destinations.Count > wanted.Count) Destinations.RemoveAt(Destinations.Count - 1);
        }
        finally
        {
            _syncingDefault = false;
        }

        OnPropertyChanged(nameof(DefaultDestinationId));
    }

    // ================================================================ helpers

    private async Task RunAsync(string what, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "{What} failed", what);
            ShowMessage($"{what} failed: {e.Message}", true);
        }
    }

    private static void Dispatch(Action action)
    {
        var dispatcher = Dispatcher.FromThread(Thread.CurrentThread);
        if (dispatcher != null) dispatcher.BeginInvoke(DispatcherPriority.Background, action);
        else action();
    }

    private void RaiseLater(string property) => Dispatch(() => OnPropertyChanged(property));

    private static void OpenInExplorer(string? folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder } });
    }

    private static void ShowFileInExplorer(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (!File.Exists(path))
        {
            OpenInExplorer(Path.GetDirectoryName(path));
            return;
        }

        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""));
    }

    private static bool IsSameOrInside(string path, string folder)
    {
        var p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var f = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }

    private static string FolderLabel(string folder) =>
        Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) is { Length: > 0 } name ? name : folder;

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private bool SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

/// <summary>Negates a bool (for IsEnabled bound to a "busy" flag).</summary>
public sealed class NotConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        value is not true;
}
