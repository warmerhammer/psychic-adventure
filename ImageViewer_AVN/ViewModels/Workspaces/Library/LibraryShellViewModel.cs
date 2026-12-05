using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.GameProcess;
using PlaytimeText_ = ImageViewer_AVN.DataModels.Library.PlaytimeText;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.Services.Steam;
using ImageViewer_AVN.Services.Import;
using ImageViewer_AVN.View;
using ImageViewer_AVN.ViewModels.Workspaces.Browser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

/// <summary>
/// The Library page: a left nav listing the collections in the visual novel sync directory (Read Later first), each
/// expandable to its entries, then the read-only Steam section (visual novels installed through Steam, see
/// <see cref="SteamSectionRowViewModel"/>), and a main area showing the selected collection, visual novel or Steam app.
/// </summary>
/// <remarks>
/// The nav is one flat list (<see cref="Rows"/>) of collection rows followed by their entry rows when expanded, so a
/// ListBox gives multi-select (also across collections), keyboard navigation and drag sources for free. Row view
/// models are kept by id across <see cref="LibraryService.Changed"/>, so changes made in Explorer update the rows in
/// place and the user's selection and expanded collections survive.
/// </remarks>
public sealed class LibraryShellViewModel : WorkspaceViewModel
{
    private static readonly TimeSpan InfoMessageDuration = TimeSpan.FromSeconds(6);

    private readonly ILogger _logger;
    private readonly Dictionary<Guid, CollectionRowViewModel> _collectionRows = [];
    private readonly Dictionary<Guid, EntryRowViewModel> _entryRows = [];
    private readonly Dictionary<long, SteamAppRowViewModel> _steamRows = [];
    private readonly DispatcherTimer? _messageTimer;

    private LibraryNavRow? _current;
    private string? _message;
    private bool _messageIsError;
    private bool _isCreatingCollection;
    private string _newCollectionName = "";
    private string? _newCollectionError;
    private bool _refreshing;
    private readonly GalleryFactory? _galleryFactory;
    private readonly VnTableRepo? _avnRepo;
    private GalleryViewModel? _gallery;

    public LibraryShellViewModel(LibraryService library, IVnLauncher launcher, ILogger<LibraryShellViewModel>? logger = null,
        CommunityToolkit.Mvvm.Messaging.IMessenger? messenger = null, SteamLibraryService? steam = null,
        GalleryFactory? galleryFactory = null, VnTableRepo? avnRepo = null, VnProcessService? sessions = null)
    {
        _galleryFactory = galleryFactory;
        _avnRepo = avnRepo;

        // A session that ends updates the play time shown. Weak: the service outlives this window's view model.
        if (sessions != null)
            System.Windows.WeakEventManager<VnProcessService, EventArgs>.AddHandler(sessions, nameof(VnProcessService.VnExited),
                OnVnExited);
        if (messenger != null)
            CommunityToolkit.Mvvm.Messaging.IMessengerExtensions.Register<LibraryShellViewModel, DataModels.ShowLibraryEntry>(
                messenger, this, (shell, message) => shell.ShowEntry(message.EntryId));

        Library = library;
        Launcher = launcher;
        Steam = steam;
        SteamSection = new SteamSectionRowViewModel(this);
        OtherSteam = new OtherSteamRowViewModel(this);
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        DisplayName = "Library";

        if (Dispatcher.FromThread(Thread.CurrentThread) != null)
        {
            _messageTimer = new DispatcherTimer { Interval = InfoMessageDuration };
            _messageTimer.Tick += (_, _) => ClearMessage();
        }

        StartNewCollectionCommand = new RelayCommand(StartNewCollection);
        CommitNewCollectionCommand = new AsyncRelayCommand(CommitNewCollectionAsync);
        CancelNewCollectionCommand = new RelayCommand(CancelNewCollection);
        RenameCurrentCommand = new RelayCommand(() => (Current as CollectionRowViewModel)?.BeginRename());
        DismissMessageCommand = new RelayCommand(ClearMessage);

        library.Changed += (_, _) => Refresh();
        if (steam != null) steam.Changed += (_, _) => Refresh();
        Refresh();
    }

    public LibraryService Library { get; }
    internal IVnLauncher Launcher { get; }

    /// <summary>The Steam library; null when the page was built without one (tests).</summary>
    public SteamLibraryService? Steam { get; }

    /// <summary>The Steam section is shown: the Steam library is on and Steam was found.</summary>
    public bool IsSteamAvailable => Steam?.IsAvailable == true;

    public SteamSectionRowViewModel SteamSection { get; }
    public OtherSteamRowViewModel OtherSteam { get; }

    /// <summary>The nav, flattened: each collection row, then its entry rows while it is expanded.</summary>
    public ObservableCollection<LibraryNavRow> Rows { get; } = [];

    /// <summary>All collections in nav order (for "Move to…" menus).</summary>
    public ObservableCollection<CollectionRowViewModel> Collections { get; } = [];

    /// <summary>What the main area shows: the last selected collection or entry.</summary>
    public LibraryNavRow? Current
    {
        get => _current;
        set
        {
            if (SetField(ref _current, value) && value is EntryRowViewModel entry) _ = LoadPlayStatsAsync(entry);
        }
    }

    // ---------------------------------------------------------------- play time (AVN table)

    /// <summary>Reads an entry's play time and last session from its AVN row, for the entry page.</summary>
    internal async Task LoadPlayStatsAsync(EntryRowViewModel entry)
    {
        if (_avnRepo == null) return;
        try
        {
            var stats = await _avnRepo.GetPlayStatsAsync(entry.Id);
            entry.SetPlayStats(stats);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Reading the play time of {Title} failed", entry.Title);
        }
    }

    private void OnVnExited(object? sender, EventArgs e)
    {
        // Raised on a thread-pool thread once the session's play time is being saved.
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(500); // let the UPDATE land
            if (Current is EntryRowViewModel entry) await LoadPlayStatsAsync(entry);
        });
    }

    public IReadOnlyList<EntryRowViewModel> SelectedEntries =>
        Rows.OfType<EntryRowViewModel>().Where(r => r.IsSelected).ToList();

    public IReadOnlyList<SteamAppRowViewModel> SelectedSteamApps =>
        Rows.OfType<SteamAppRowViewModel>().Where(r => r.IsSelected).ToList();

    public string? SyncDirectory => Library.SyncDirectory;

    // ---------------------------------------------------------------- messages (non-blocking)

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

    /// <summary>Shows a message bar above the main area. Info messages clear themselves; errors stay until dismissed.</summary>
    public void ShowMessage(string text, bool isError)
    {
        Message = text;
        MessageIsError = isError;
        _messageTimer?.Stop();
        if (!isError) _messageTimer?.Start();
    }

    private void ClearMessage()
    {
        _messageTimer?.Stop();
        Message = null;
    }

    /// <summary>Runs a user action; a failure becomes an error message instead of a dialog or a crash.</summary>
    internal async Task RunActionAsync(string what, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "{What} failed", what);
            ShowMessage($"{what} failed: {e.Message}", isError: true);
        }
    }

    // ---------------------------------------------------------------- new collection (inline)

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
            if (!SetField(ref _newCollectionName, value)) return;
            NewCollectionError = value.Length == 0 ? null : Library.ValidateCollectionName(value);
        }
    }

    public string? NewCollectionError
    {
        get => _newCollectionError;
        private set => SetField(ref _newCollectionError, value);
    }

    public ICommand StartNewCollectionCommand { get; }
    public IAsyncRelayCommand CommitNewCollectionCommand { get; }
    public ICommand CancelNewCollectionCommand { get; }

    /// <summary>F2: rename the current collection.</summary>
    public ICommand RenameCurrentCommand { get; }

    /// <summary>
    /// The collections list (in the navigation sidebar) should be shown: a rename started from the page, and its
    /// name box is in that list.
    /// </summary>
    public event EventHandler? NavRevealRequested;

    internal void RequestNavReveal() => NavRevealRequested?.Invoke(this, EventArgs.Empty);

    private void StartNewCollection()
    {
        _newCollectionName = "";
        OnPropertyChanged(nameof(NewCollectionName));
        NewCollectionError = null;
        IsCreatingCollection = true;
    }

    private void CancelNewCollection()
    {
        IsCreatingCollection = false;
        NewCollectionError = null;
    }

    private async Task CommitNewCollectionAsync()
    {
        if (!IsCreatingCollection) return;
        if (Library.ValidateCollectionName(NewCollectionName) is { } error)
        {
            NewCollectionError = error;
            return;
        }

        try
        {
            var created = await Library.CreateCollectionAsync(NewCollectionName.Trim());
            IsCreatingCollection = false;
            if (_collectionRows.TryGetValue(created.Id, out var row)) Select(row);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            NewCollectionError = e.Message;
        }
    }

    // ---------------------------------------------------------------- gallery

    /// <summary>The gallery page shown over the main area (the entry's "Open"); null = the selected row's page.</summary>
    public GalleryViewModel? Gallery
    {
        get => _gallery;
        private set
        {
            var old = _gallery;
            if (!SetField(ref _gallery, value)) return;
            if (old != null) old.OpenRequested -= OnGalleryOpenRequested;
            if (value != null) value.OpenRequested += OnGalleryOpenRequested;
        }
    }

    /// <summary>
    /// Opens an entry's gallery: here (over the main area), or, through the window, in a new browser tab or window.
    /// </summary>
    internal void OpenEntry(EntryRowViewModel row, OpenTarget target)
    {
        if (target != OpenTarget.Current)
        {
            RequestOpen(OpenRequest.ForEntry(row.Id, target));
            if (target is OpenTarget.NewTab) ShowMessage($"Opened “{row.Title}” in a new browser tab.", isError: false);
            return;
        }

        if (_galleryFactory?.Create(row.Id) is not { } gallery)
        {
            ShowMessage($"“{row.Title}” is no longer in the library.", isError: true);
            return;
        }

        Select(row);
        Gallery = gallery;
    }

    /// <summary>Back to Library closes the gallery; anything else (its store page) goes to the window.</summary>
    private void OnGalleryOpenRequested(OpenRequest request)
    {
        if (request is { Target: OpenTarget.Library, LibraryEntryId: { } id })
        {
            Gallery = null;
            ShowEntry(id);
            return;
        }

        RequestOpen(request);
    }

    // ---------------------------------------------------------------- selection

    internal void OnRowSelected(LibraryNavRow row)
    {
        if (_refreshing) return;
        Gallery = null;
        Current = row;
    }

    /// <summary>Selects one row only (expanding its collection for an entry) and shows it.</summary>
    /// <summary>Selects a visual novel (expanding its collection); false when it isn't in the library.</summary>
    public bool ShowEntry(Guid entryId)
    {
        Refresh();
        var row = Collections.SelectMany(c => c.Entries).FirstOrDefault(e => e.Id == entryId);
        if (row == null) return false;
        row.CollectionRow!.IsExpanded = true;
        Select(row);
        return true;
    }

    /// <summary>Selects a collection (a folder clicked in the navigation sidebar). False when it's gone.</summary>
    public bool ShowCollection(Guid collectionId)
    {
        if (Collections.FirstOrDefault(c => c.Id == collectionId) is not { } row) return false;
        Select(row);
        return true;
    }

    public void Select(LibraryNavRow row)
    {
        Gallery = null;
        if (row is EntryRowViewModel { CollectionRow: { } parent }) parent.IsExpanded = true;
        if (row is SteamAppRowViewModel steamApp)
        {
            SteamSection.IsExpanded = true;
            if (!steamApp.App.IsVn) OtherSteam.IsExpanded = true;
        }

        if (row is OtherSteamRowViewModel) SteamSection.IsExpanded = true;
        foreach (var other in Rows.Where(r => r != row && r.IsSelected)) other.IsSelected = false;
        row.IsSelected = true;
        Current = row;
    }

    /// <summary>The entries an action on <paramref name="row"/> applies to: the selection if the row is part of it.</summary>
    internal IReadOnlyList<EntryRowViewModel> ActionTargets(EntryRowViewModel row) =>
        row.IsSelected ? SelectedEntries : [row];

    /// <summary>The Steam apps an action on <paramref name="row"/> applies to: the selection if the row is part of it.</summary>
    internal IReadOnlyList<SteamAppRowViewModel> SteamActionTargets(SteamAppRowViewModel row) =>
        row.IsSelected ? SelectedSteamApps : [row];

    // ---------------------------------------------------------------- moves

    /// <summary>
    /// Moves entries into a collection (drag-and-drop and "Move to…"). Entries already there are skipped; one that is
    /// running or locked is reported in the message bar while the others still move.
    /// </summary>
    public Task MoveEntriesAsync(IReadOnlyCollection<Guid> entryIds, CollectionRowViewModel target) =>
        RunActionAsync("Moving", async () =>
        {
            var ids = entryIds.Where(id => _entryRows.TryGetValue(id, out var r) && r.CollectionRow != target).ToList();
            if (ids.Count == 0) return;

            var result = await Library.MoveEntriesAsync(ids, target.Id, Launcher.IsRunning);
            if (result.Moved.Count > 0) target.IsExpanded = true;

            var movedText = result.Moved.Count switch
            {
                0 => null,
                1 => $"Moved “{TitleOf(result.Moved[0])}” to “{target.Name}”.",
                var n => $"Moved {n} visual novels to “{target.Name}”."
            };

            if (result.Failed.Count == 0)
            {
                if (movedText != null) ShowMessage(movedText, isError: false);
                return;
            }

            var failures = string.Join(" ", result.Failed.Select(f => $"Couldn't move “{f.Title}”: {f.Reason}"));
            ShowMessage(movedText == null ? failures : $"{movedText} {failures}", isError: true);
        });

    private string TitleOf(Guid entryId) => _entryRows.TryGetValue(entryId, out var row) ? row.Title : "";

    /// <summary>Whether the collection accepts a drop of these entries (at least one isn't in it already).</summary>
    public bool CanDropOn(CollectionRowViewModel target, IEnumerable<Guid> entryIds) =>
        entryIds.Any(id => _entryRows.TryGetValue(id, out var r) && r.CollectionRow != target);

    // ---------------------------------------------------------------- Steam links

    /// <summary>
    /// Puts Steam apps in a collection (drag from the Steam section, "Add to collection" / "Move to"): writes a Steam
    /// link there, or moves the app's existing link (an app is linked in at most one collection). Steam's own folders
    /// are never touched.
    /// </summary>
    public Task AddSteamAppsAsync(IReadOnlyCollection<long> appIds, CollectionRowViewModel target) =>
        RunActionAsync("Adding to the collection", async () =>
        {
            if (Steam == null) return;
            var ids = appIds.Distinct().Where(id => LinkedCollectionOf(id) != target).ToList();
            if (ids.Count == 0) return;

            var added = new List<string>();
            foreach (var id in ids)
            {
                var entry = await Steam.AddToCollectionAsync(id, target.Id);
                added.Add(entry.Title);
            }

            target.IsExpanded = true;
            ShowMessage(added.Count == 1
                ? $"Added “{added[0]}” to “{target.Name}”. It's a link: the game stays where Steam installed it."
                : $"Added {added.Count} Steam games to “{target.Name}”.", isError: false);
        });

    /// <summary>Whether the collection accepts a drop of these Steam apps (at least one isn't linked there already).</summary>
    public bool CanDropSteamOn(CollectionRowViewModel target, IEnumerable<long> appIds) =>
        Steam != null && appIds.Any(id => LinkedCollectionOf(id) != target);

    /// <summary>The Steam link entry row for an app, or null when it isn't in a collection.</summary>
    internal EntryRowViewModel? LinkEntryOf(long appId) =>
        Collections.SelectMany(c => c.Entries).FirstOrDefault(e => e.IsSteamLink && e.SteamAppId == appId);

    private CollectionRowViewModel? LinkedCollectionOf(long appId) => LinkEntryOf(appId)?.CollectionRow;

    /// <summary>Brings the Steam rows in line with <see cref="SteamLibraryService.Apps"/>, reusing rows by app id.</summary>
    private void RefreshSteamRows()
    {
        var live = new HashSet<long>();
        var vns = new List<SteamAppRowViewModel>();
        var others = new List<SteamAppRowViewModel>();

        if (IsSteamAvailable)
        {
            foreach (var app in Steam!.Apps)
            {
                live.Add(app.AppId);
                if (!_steamRows.TryGetValue(app.AppId, out var row) || !ReferenceEquals(row.App, app))
                {
                    var wasSelected = row?.IsSelected == true;
                    row = new SteamAppRowViewModel(this, app);
                    row.SetSelectedSilently(wasSelected);
                    _steamRows[app.AppId] = row;
                }

                row.LinkedCollection = LinkedCollectionOf(app.AppId);
                (app.IsVn ? vns : others).Add(row);
            }
        }

        foreach (var gone in _steamRows.Keys.Where(id => !live.Contains(id)).ToList()) _steamRows.Remove(gone);
        SteamSection.SetApps(vns);
        OtherSteam.SetApps(others);

        foreach (var entry in _entryRows.Values.Where(e => e.IsSteamLink)) entry.NotifySteamStateChanged();
        OnPropertyChanged(nameof(IsSteamAvailable));
    }

    internal static void OpenFolder(string path)
    {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException($"The folder is missing: {path}");
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    /// <summary>Opens a URL through the shell: the default browser, or Steam for steam:// links.</summary>
    internal static void OpenUrl(string url)
    {
        using var _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    // ---------------------------------------------------------------- sync with the library

    /// <summary>Brings the rows in line with <see cref="LibraryService.Collections"/>, reusing rows by id.</summary>
    public void Refresh()
    {
        _refreshing = true;
        try
        {
            var firstLoad = _collectionRows.Count == 0;
            var liveCollections = new HashSet<Guid>();
            var liveEntries = new HashSet<Guid>();
            var collections = new List<CollectionRowViewModel>();

            foreach (var collection in Library.Collections)
            {
                liveCollections.Add(collection.Id);
                if (!_collectionRows.TryGetValue(collection.Id, out var row))
                {
                    row = new CollectionRowViewModel(this, collection);
                    row.SetExpandedSilently(collection.IsSystem); // Read Later starts open
                    _collectionRows[collection.Id] = row;
                }

                var entries = new List<EntryRowViewModel>();
                foreach (var entry in collection.Entries)
                {
                    liveEntries.Add(entry.Id);
                    if (!_entryRows.TryGetValue(entry.Id, out var entryRow) || !ReferenceEquals(entryRow.Entry, entry))
                    {
                        var wasSelected = entryRow?.IsSelected == true;
                        entryRow = new EntryRowViewModel(this, entry);
                        entryRow.SetSelectedSilently(wasSelected);
                        _entryRows[entry.Id] = entryRow;
                    }

                    entryRow.CollectionRow = row;
                    entries.Add(entryRow);
                }

                SyncList(row.Entries, entries);
                row.CanDelete = !collection.IsSystem && Library.IsCollectionEmpty(collection.Id);
                collections.Add(row);
            }

            foreach (var gone in _collectionRows.Keys.Where(id => !liveCollections.Contains(id)).ToList())
                _collectionRows.Remove(gone);
            var removedEntries = _entryRows.Where(p => !liveEntries.Contains(p.Key)).ToList();
            foreach (var (id, _) in removedEntries) _entryRows.Remove(id);

            SyncList(Collections, collections);
            RefreshSteamRows();
            RebuildRows();

            // Keep what the main area shows; fall back to the entry's collection when the entry went away.
            Current = Current switch
            {
                EntryRowViewModel e when _entryRows.ContainsKey(e.Id) => _entryRows[e.Id],
                EntryRowViewModel { CollectionRow: { } parent } when _collectionRows.ContainsKey(parent.Id) => parent,
                CollectionRowViewModel c when _collectionRows.ContainsKey(c.Id) => c,
                SteamAppRowViewModel a when _steamRows.TryGetValue(a.AppId, out var row) => row,
                SteamAppRowViewModel or SteamSectionRowViewModel or OtherSteamRowViewModel when IsSteamAvailable => SteamSection,
                SteamAppRowViewModel or SteamSectionRowViewModel or OtherSteamRowViewModel => Collections.FirstOrDefault(),
                _ => Collections.FirstOrDefault()
            };

            if (firstLoad && Current is { } first) first.SetSelectedSilently(true);
        }
        finally
        {
            _refreshing = false;
        }

        OnPropertyChanged(nameof(SyncDirectory));
    }

    /// <summary>Rebuilds the flat row list from the collections and their expanded state.</summary>
    internal void RebuildRows()
    {
        var desired = new List<LibraryNavRow>();
        for (var i = 0; i < Collections.Count; i++)
        {
            var collection = Collections[i];
            collection.PositionInSet = i + 1;
            collection.SizeOfSet = Collections.Count;
            desired.Add(collection);
            if (!collection.IsExpanded) continue;

            for (var j = 0; j < collection.Entries.Count; j++)
            {
                var entry = collection.Entries[j];
                entry.PositionInSet = j + 1;
                entry.SizeOfSet = collection.Entries.Count;
                desired.Add(entry);
            }
        }

        if (IsSteamAvailable)
        {
            desired.Add(SteamSection);
            if (SteamSection.IsExpanded)
            {
                AddSteamRows(desired, SteamSection.Apps);
                if (!OtherSteam.IsEmpty)
                {
                    desired.Add(OtherSteam);
                    if (OtherSteam.IsExpanded) AddSteamRows(desired, OtherSteam.Apps);
                }
            }
        }

        SyncList(Rows, desired);
    }

    private static void AddSteamRows(List<LibraryNavRow> desired, List<SteamAppRowViewModel> apps)
    {
        for (var i = 0; i < apps.Count; i++)
        {
            apps[i].PositionInSet = i + 1;
            apps[i].SizeOfSet = apps.Count;
            desired.Add(apps[i]);
        }
    }

    private static void SyncList<T>(ObservableCollection<T> target, IList<T> desired)
    {
        var keep = new HashSet<T>(desired);
        for (var i = target.Count - 1; i >= 0; i--)
            if (!keep.Contains(target[i])) target.RemoveAt(i);

        for (var i = 0; i < desired.Count; i++)
        {
            if (i < target.Count && EqualityComparer<T>.Default.Equals(target[i], desired[i])) continue;
            var at = target.IndexOf(desired[i]);
            if (at >= 0) target.Move(at, i);
            else target.Insert(i, desired[i]);
        }
    }

    private bool SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name!);
        return true;
    }

    internal static void ShowInExplorer(string path)
    {
        // explorer.exe /select highlights the item in its parent folder.
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }
}

/// <summary>One row in the Library nav.</summary>
public abstract class LibraryNavRow(LibraryShellViewModel shell) : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    private bool _isSelected;
    private int _positionInSet;
    private int _sizeOfSet;

    public LibraryShellViewModel Shell { get; } = shell;
    public abstract Guid Id { get; }

    /// <summary>Tree level for screen readers: 1 for collections, 2 for entries.</summary>
    public abstract int Level { get; }

    /// <summary>What a screen reader announces for the row.</summary>
    public abstract string AccessibleName { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value) && value) Shell.OnRowSelected(this);
        }
    }

    internal void SetSelectedSilently(bool value)
    {
        _isSelected = value;
        OnPropertyChanged(nameof(IsSelected));
    }

    public int PositionInSet
    {
        get => _positionInSet;
        set => SetProperty(ref _positionInSet, value);
    }

    public int SizeOfSet
    {
        get => _sizeOfSet;
        set => SetProperty(ref _sizeOfSet, value);
    }
}

public sealed class CollectionRowViewModel : LibraryNavRow, IExpandableRow
{
    private bool _isExpanded;
    private bool _isEditing;
    private string _editName = "";
    private string? _editError;
    private bool _canDelete;
    private bool _isDropTarget;
    private bool _committing;

    public CollectionRowViewModel(LibraryShellViewModel shell, LibraryCollection collection) : base(shell)
    {
        Collection = collection;
        collection.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LibraryCollection.Name))
            {
                OnPropertyChanged(nameof(Name));
                OnPropertyChanged(nameof(AccessibleName));
            }

            if (e.PropertyName is nameof(LibraryCollection.Path)) OnPropertyChanged(nameof(Path));
            if (e.PropertyName is nameof(LibraryCollection.IsSystem))
            {
                OnPropertyChanged(nameof(IsSystem));
                OnPropertyChanged(nameof(DeleteToolTip));
            }
        };
        Entries.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Count));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(AccessibleName));
        };

        ToggleExpandCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        BeginRenameCommand = new RelayCommand(BeginRename);
        CommitRenameCommand = new AsyncRelayCommand(CommitRenameAsync);
        CancelRenameCommand = new RelayCommand(CancelRename);
        DeleteCommand = new AsyncRelayCommand(DeleteAsync);
        MoveSelectionHereCommand = new AsyncRelayCommand(MoveSelectionHereAsync);
        AddSteamSelectionHereCommand = new AsyncRelayCommand(() =>
            Shell.AddSteamAppsAsync(Shell.SelectedSteamApps.Select(a => a.AppId).ToList(), this));
        SelectCommand = new RelayCommand(() => Shell.Select(this));
        ShowInExplorerCommand = new RelayCommand(() => Shell.RunActionAsync("Opening Explorer", () =>
        {
            LibraryShellViewModel.ShowInExplorer(Path);
            return Task.CompletedTask;
        }));
    }

    public ICommand ShowInExplorerCommand { get; }

    public LibraryCollection Collection { get; }
    public override Guid Id => Collection.Id;
    public override int Level => 1;
    public string Name => Collection.Name;

    public override string AccessibleName =>
        $"{Name}, {Count} {(Count == 1 ? "item" : "items")}{(IsSystem ? ", Read Later" : "")}";
    public string Path => Collection.Path;
    public bool IsSystem => Collection.IsSystem;
    public int Count => Entries.Count;
    public bool IsEmpty => Entries.Count == 0;

    public ObservableCollection<EntryRowViewModel> Entries { get; } = [];

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!SetProperty(ref _isExpanded, value)) return;
            if (!value)
                foreach (var entry in Entries) entry.IsSelected = false; // nothing hidden stays selected
            Shell.RebuildRows();
        }
    }

    internal void SetExpandedSilently(bool value) => _isExpanded = value;

    // ---- rename (inline)

    public bool IsEditing
    {
        get => _isEditing;
        private set => SetProperty(ref _isEditing, value);
    }

    public string EditName
    {
        get => _editName;
        set
        {
            if (SetProperty(ref _editName, value)) EditError = Shell.Library.ValidateCollectionName(value, Id);
        }
    }

    public string? EditError
    {
        get => _editError;
        private set => SetProperty(ref _editError, value);
    }

    public void BeginRename()
    {
        if (IsEditing) return;
        _editName = Name;
        OnPropertyChanged(nameof(EditName));
        EditError = null;
        IsEditing = true;
        Shell.RequestNavReveal();
    }

    /// <summary>Saves the new name; a name that can't be used keeps the box open with the error under it.</summary>
    public async Task CommitRenameAsync()
    {
        if (!IsEditing || _committing) return;
        if (EditName.Trim() == Name)
        {
            IsEditing = false;
            return;
        }

        if (Shell.Library.ValidateCollectionName(EditName, Id) is { } error)
        {
            EditError = error;
            return;
        }

        _committing = true;
        try
        {
            await Shell.Library.RenameCollectionAsync(Id, EditName.Trim());
            IsEditing = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            EditError = e is IOException ? $"Couldn't rename: {e.Message}" : e.Message;
        }
        finally
        {
            _committing = false;
        }
    }

    /// <summary>Losing focus saves a valid name and abandons an invalid one.</summary>
    public async Task CommitOrCancelAsync()
    {
        if (!IsEditing) return;
        if (Shell.Library.ValidateCollectionName(EditName, Id) != null) CancelRename();
        else await CommitRenameAsync();
    }

    /// <summary>Closes the name box without renaming; its error goes with it.</summary>
    public void CancelRename()
    {
        IsEditing = false;
        EditError = null;
    }

    public ICommand ToggleExpandCommand { get; }
    public ICommand BeginRenameCommand { get; }
    public IAsyncRelayCommand CommitRenameCommand { get; }
    public ICommand CancelRenameCommand { get; }
    public ICommand SelectCommand { get; }

    // ---- delete

    /// <summary>Only an empty collection (nothing at all in its folder) that isn't Read Later can be deleted.</summary>
    public bool CanDelete
    {
        get => _canDelete;
        set
        {
            if (SetProperty(ref _canDelete, value)) OnPropertyChanged(nameof(DeleteToolTip));
        }
    }

    public string DeleteToolTip => IsSystem
        ? "Read Later can be renamed, but not deleted."
        : CanDelete
            ? "Delete this empty collection."
            : "Only empty collections can be deleted. Move its visual novels and files out first.";

    public ICommand DeleteCommand { get; }

    private Task DeleteAsync() => Shell.RunActionAsync("Deleting the collection", async () =>
    {
        if (!CanDelete) return;
        await Shell.Library.DeleteCollectionAsync(Id);
    });

    // ---- moves

    /// <summary>"Move to…" target: moves the current selection here.</summary>
    public ICommand MoveSelectionHereCommand { get; }

    /// <summary>"Add to collection" / "Move to" target for Steam apps: links the selected Steam apps here.</summary>
    public ICommand AddSteamSelectionHereCommand { get; }

    private Task MoveSelectionHereAsync() =>
        Shell.MoveEntriesAsync(Shell.SelectedEntries.Select(e => e.Id).ToList(), this);

    /// <summary>Highlight while entries are dragged over this collection.</summary>
    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => SetProperty(ref _isDropTarget, value);
    }
}

public sealed class EntryRowViewModel : LibraryNavRow
{
    private CollectionRowViewModel? _collectionRow;

    public EntryRowViewModel(LibraryShellViewModel shell, LibraryEntry entry) : base(shell)
    {
        Entry = entry;
        entry.PropertyChanged += (_, e) =>
        {
            OnPropertyChanged(e.PropertyName switch
            {
                nameof(LibraryEntry.Sidecar) => "",
                _ => e.PropertyName
            });
        };

        PlayCommand = new AsyncRelayCommand(PlayAsync);
        ShowInExplorerCommand = new AsyncRelayCommand(() => Shell.RunActionAsync("Opening Explorer", () =>
        {
            // A Steam link shows the game's install folder (where Steam put it), a local visual novel its folder.
            if (IsSteamLink && SteamInstallFolder is { } folder) LibraryShellViewModel.OpenFolder(folder);
            else LibraryShellViewModel.ShowInExplorer(Entry.Path);
            return Task.CompletedTask;
        }));
        StorePageCommand = new AsyncRelayCommand(() => Shell.RunActionAsync("Opening the store page", () =>
        {
            if (SteamAppId is { } appId) LibraryShellViewModel.OpenUrl(SteamUrls.StorePage(appId));
            return Task.CompletedTask;
        }));
        InstallViaSteamCommand = new AsyncRelayCommand(() => Shell.RunActionAsync("Opening Steam", () =>
        {
            if (SteamAppId is { } appId) LibraryShellViewModel.OpenUrl(SteamUrls.Install(appId));
            return Task.CompletedTask;
        }));
        RemoveFromCollectionCommand = new AsyncRelayCommand(RemoveFromCollectionAsync);
        ChangeExecutableCommand = new AsyncRelayCommand(() => Shell.RunActionAsync("Choosing the program",
            () => Shell.Launcher.ChooseExecutableAsync(Entry)));
        SelectCommand = new RelayCommand(() => Shell.Select(this));
        LinkToTitleCommand = new AsyncRelayCommand(LinkToTitleAsync);
        OpenCommand = new RelayCommand(() => Shell.OpenEntry(this, OpenTarget.Current));
        OpenInNewTabCommand = new RelayCommand(() =>
        {
            foreach (var row in Shell.ActionTargets(this)) Shell.OpenEntry(row, OpenTarget.NewTab);
        });
        OpenInNewWindowCommand = new RelayCommand(() => Shell.OpenEntry(this, OpenTarget.NewWindow));
    }

    public LibraryEntry Entry { get; }
    public override Guid Id => Entry.Id;

    private string _playtimeText = "";
    private string? _lastPlayedText;

    /// <summary>Total play time from the AVN table ("12 h 34 m", "Not played yet"); Steam keeps its own.</summary>
    public string PlaytimeText
    {
        get => IsSteamLink ? "Tracked in Steam" : _playtimeText;
        private set => SetProperty(ref _playtimeText, value);
    }

    /// <summary>"Today", "3 days ago", a date; null when never played (or a Steam link).</summary>
    public string? LastPlayedText
    {
        get => IsSteamLink ? null : _lastPlayedText;
        private set => SetProperty(ref _lastPlayedText, value);
    }

    internal void SetPlayStats(VnPlayStats? stats)
    {
        PlaytimeText = PlaytimeText_.Format(stats?.Playtime);
        LastPlayedText = PlaytimeText_.FormatLastPlayed(stats?.LastPlayedUtc);
    }
    public override int Level => 2;

    public string Title => Entry.Title;

    public override string AccessibleName =>
        $"{Title}{(IsSteamLink ? IsNotInstalled ? ", Steam link, not installed" : ", Steam link" : "")}, in {CollectionName}, {PositionInSet} of {SizeOfSet}";
    public string Path => Entry.Path;
    public bool IsSteamLink => Entry.Kind == LibraryEntryKind.SteamLink;
    public bool IsLocal => Entry.Kind == LibraryEntryKind.LocalVn;
    public string KindLabel => IsSteamLink ? IsNotInstalled ? "Steam link · not installed" : "Steam link" : "Local visual novel";
    public long? SteamAppId => Entry.SteamAppId;

    /// <summary>A Steam link whose game isn't installed (only known while the Steam library is available). The link stays.</summary>
    public bool IsNotInstalled => IsSteamLink && SteamAppId is { } appId && Shell.IsSteamAvailable && !Shell.Steam!.IsInstalled(appId);

    /// <summary>The game's install folder for a Steam link, while it's installed.</summary>
    public string? SteamInstallFolder => IsSteamLink && SteamAppId is { } appId ? Shell.Steam?.Find(appId)?.InstallFolder : null;

    /// <summary>Show in Explorer: always for a local visual novel; for a Steam link only while the game is installed.</summary>
    public bool CanShowInExplorer => IsLocal || SteamInstallFolder != null;

    public string VnKey => Entry.VnKey.Value;

    internal void NotifySteamStateChanged()
    {
        OnPropertyChanged(nameof(IsNotInstalled));
        OnPropertyChanged(nameof(KindLabel));
        OnPropertyChanged(nameof(SteamInstallFolder));
        OnPropertyChanged(nameof(CanShowInExplorer));
        OnPropertyChanged(nameof(AccessibleName));
    }

    public string? Engine => Entry.Sidecar?.Engine is { Length: > 0 } engine && engine != "Unknown" ? VnDetector.DisplayName(engine) : null;

    /// <summary>What Play will run, for the details panel.</summary>
    public string ExecutableText => IsSteamLink
        ? $"steam://rungameid/{Entry.SteamAppId}"
        : VnLauncher.ResolveExecutable(Entry) is { } exe
            ? System.IO.Path.GetRelativePath(Entry.Path, exe)
            : "Not chosen yet. You'll be asked which program to run the first time you press Play.";

    public CollectionRowViewModel? CollectionRow
    {
        get => _collectionRow;
        set
        {
            if (!SetProperty(ref _collectionRow, value)) return;
            OnPropertyChanged(nameof(CollectionName));
            OnPropertyChanged(nameof(AccessibleName));
        }
    }

    public string CollectionName => CollectionRow?.Name ?? "";

    public ICommand PlayCommand { get; }
    public ICommand ShowInExplorerCommand { get; }
    public ICommand RemoveFromCollectionCommand { get; }
    public ICommand ChangeExecutableCommand { get; }
    public ICommand StorePageCommand { get; }

    /// <summary>"Install via Steam" for a link whose game isn't installed: steam://install/&lt;appid&gt;.</summary>
    public ICommand InstallViaSteamCommand { get; }

    public ICommand SelectCommand { get; }

    /// <summary>Shows the gallery page over the Library's main area.</summary>
    public ICommand OpenCommand { get; }

    /// <summary>Opens the gallery (of every selected entry, if this one is selected) in background browser tabs.</summary>
    public ICommand OpenInNewTabCommand { get; }

    /// <summary>Opens the gallery in a new main window.</summary>
    public ICommand OpenInNewWindowCommand { get; }

    /// <summary>
    /// "Link to a title…" for a local visual novel: the user picks the title, which is written into its .vnlib.json
    /// (title and VNDB / F95zone / Steam ids) so the wishlist and the store show it as owned. The folder isn't renamed.
    /// </summary>
    public ICommand LinkToTitleCommand { get; }

    /// <summary>The ids the visual novel is linked to ("VNDB v17 · F95zone 1234"), or null when it has none.</summary>
    public string? LinkedText => Entry.Sidecar?.SourceIds is { } ids ? DescribeIds(ids) : null;

    public bool IsLinked => LinkedText != null;

    public string LinkButtonText => IsLinked ? "Change linked title…" : "Link to a title…";

    internal static string? DescribeIds(VnSourceIds ids)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(ids.Vndb)) parts.Add($"VNDB {ids.Vndb}");
        if (ids.F95 is { } f95) parts.Add($"F95zone {f95}");
        if (ids.Steam is { } steam) parts.Add($"Steam {steam}");
        if (!string.IsNullOrWhiteSpace(ids.Itch)) parts.Add("itch.io");
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private Task LinkToTitleAsync() => Shell.RunActionAsync("Linking to a title", async () =>
    {
        if (!IsLocal || App.ServiceProvider?.GetService<IVnTitlePicker>() is not { } picker) return;
        // Unlinked: start from the folder name, cleaned like a download's ("BeingADik-0.9.1-pc" → "Being A Dik").
        var query = IsLinked ? Title : DownloadNames.Clean(System.IO.Path.GetFileName(Entry.Path));
        var match = picker.Pick(Title, query.Length > 0 ? query : Title);
        if (match == null) return; // cancelled: nothing changes
        await Shell.Library.LinkToTitleAsync(Entry.Id, match.Title, match.SourceIds);
        Shell.ShowMessage($"Linked to “{match.Title}”. The folder wasn't renamed.", isError: false);
    });

    /// <summary>Only from a click on Play: never launches on its own.</summary>
    private Task PlayAsync() => Shell.RunActionAsync($"Starting “{Title}”", async () =>
    {
        if (await Shell.Launcher.LaunchAsync(Entry))
            Shell.ShowMessage($"Started “{Title}”.", isError: false);
    });

    /// <summary>Steam links only: sends the .url files to the Recycle Bin. The games themselves are never touched.</summary>
    private Task RemoveFromCollectionAsync() => Shell.RunActionAsync("Removing from the collection", async () =>
    {
        var links = Shell.ActionTargets(this).Where(r => r.IsSteamLink).ToList();
        foreach (var link in links) await Shell.Library.RemoveSteamLinkAsync(link.Id);
        Shell.ShowMessage(links.Count == 1
            ? $"Removed “{links[0].Title}” from the collection (the link is in the Recycle Bin; the game is untouched)."
            : $"Removed {links.Count} Steam links (they're in the Recycle Bin; the games are untouched).", isError: false);
    });
}

/// <summary>Picks the collection or entry template for a nav row or the main area.</summary>
public sealed class LibraryNavTemplateSelector : System.Windows.Controls.DataTemplateSelector
{
    public System.Windows.DataTemplate? CollectionTemplate { get; set; }
    public System.Windows.DataTemplate? EntryTemplate { get; set; }
    public System.Windows.DataTemplate? SteamSectionTemplate { get; set; }
    public System.Windows.DataTemplate? OtherSteamTemplate { get; set; }
    public System.Windows.DataTemplate? SteamAppTemplate { get; set; }

    public override System.Windows.DataTemplate? SelectTemplate(object? item, System.Windows.DependencyObject container) =>
        item switch
        {
            CollectionRowViewModel => CollectionTemplate,
            EntryRowViewModel => EntryTemplate,
            SteamSectionRowViewModel => SteamSectionTemplate,
            OtherSteamRowViewModel => OtherSteamTemplate,
            SteamAppRowViewModel => SteamAppTemplate,
            _ => null
        };
}
