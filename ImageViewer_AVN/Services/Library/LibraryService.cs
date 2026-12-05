using System.Collections.ObjectModel;
using System.IO;
using ImageViewer_AVN.DataModels.Library;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImageViewer_AVN.Services.Library;

/// <summary>
/// The visual novel library, read from the sync directory (the filesystem is the source of truth):
/// &lt;SyncDir&gt;/&lt;Collection&gt;/&lt;entry&gt;, where an entry is a local visual novel folder (with a ".vnlib.json"
/// sidecar) or a Steam link ("&lt;Title&gt;.url" to steam://rungameid/&lt;appid&gt;). See docs/ARCHITECTURE.md.
/// </summary>
/// <remarks>
/// Every change, from a <see cref="FileSystemWatcher"/> event (debounced) or one of this class's operations, runs a
/// full scan of the two library levels and applies the difference to <see cref="Collections"/> on the UI thread,
/// reusing the existing objects by id. The scan is idempotent, so its result never depends on which events arrived,
/// and nothing is listed twice. Scans and operations are serialized.
/// </remarks>
public sealed class LibraryService : IDisposable
{
    public const string ReadLaterName = "Read Later";

    /// <summary>
    /// Hidden folder in the sync directory where imports extract before they move into a collection. It is on the
    /// same volume, so that final move is a single rename. Names starting with "." are never listed.
    /// </summary>
    public const string StagingFolderName = ".vnimport";

    private static readonly TimeSpan SuppressFor = TimeSpan.FromSeconds(2);

    private readonly ILibrarySettings _settings;
    private readonly IUiDispatcher _ui;
    private readonly IRecycleBin _recycleBin;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Timer _debounce;
    private readonly Dictionary<string, DateTime> _suppressed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime Written, VnSidecar Sidecar)> _sidecarCache = new(StringComparer.OrdinalIgnoreCase);

    private FileSystemWatcher? _watcher;
    private volatile bool _restartWatcher;
    private bool _disposed;

    /// <summary>The last scan, read by operations (never the UI-bound objects, which belong to the UI thread).</summary>
    private Snapshot _snapshot = Snapshot.Empty;

    private Guid? _readLaterId;

    public LibraryService(ILibrarySettings settings, IUiDispatcher ui, IRecycleBin recycleBin,
        ILogger<LibraryService>? logger = null)
    {
        _settings = settings;
        _ui = ui;
        _recycleBin = recycleBin;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _debounce = new Timer(_ => _ = RescanQuietlyAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Quiet period after the last filesystem event before rescanning.</summary>
    public TimeSpan DebounceDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Collections, Read Later first and the rest by name. Changed on the UI thread only.</summary>
    public ObservableCollection<LibraryCollection> Collections { get; } = [];

    /// <summary>
    /// Folders directly in the sync directory that look like a visual novel rather than a collection (an .exe, a
    /// sidecar, a "renpy" folder). They are left alone (no collection marker is written into them).
    /// </summary>
    public ObservableCollection<string> UnsortedFolders { get; } = [];

    public string? SyncDirectory { get; private set; }

    public LibraryCollection? ReadLater => Collections.FirstOrDefault(c => c.IsSystem);

    /// <summary>Where imports go: the collection chosen in settings, or Read Later.</summary>
    public LibraryCollection? DefaultDestination =>
        (_settings.DefaultDestinationCollectionId is { } id ? Collections.FirstOrDefault(c => c.Id == id) : null) ?? ReadLater;

    /// <summary>Raised on the UI thread after a scan was applied.</summary>
    public event EventHandler? Changed;

    public LibraryEntry? FindEntry(Guid id) => Collections.SelectMany(c => c.Entries).FirstOrDefault(e => e.Id == id);

    public LibraryEntry? FindSteamLink(long appId) =>
        Collections.SelectMany(c => c.Entries).FirstOrDefault(e => e.Kind == LibraryEntryKind.SteamLink && e.SteamAppId == appId);

    // ================================================================ start / watch

    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the library has been scanned for the first time.</summary>
    public Task WhenStarted => _started.Task;

    /// <summary>Reads the sync directory from settings, scans it (creating Read Later if missing) and starts watching.</summary>
    public async Task StartAsync()
    {
        await _settings.Ready;
        await _gate.WaitAsync();
        try
        {
            SyncDirectory = Path.GetFullPath(_settings.VnSyncDirectory);
            await ScanAndApplyAsync();
            StartWatcher();
            _started.TrySetResult();
        }
        catch (Exception e)
        {
            _started.TrySetException(e);
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Points the library at another folder (saved in settings) and shows what's there. Nothing is moved or copied: the
    /// filesystem is the source of truth, so the library becomes that folder's collections.
    /// </summary>
    public async Task ChangeSyncDirectoryAsync(string path)
    {
        var full = Path.GetFullPath(path);
        if (string.Equals(full, SyncDirectory, StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(full);
        _settings.VnSyncDirectory = full;
        await StartAsync();
    }

    public async Task RescanAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await ScanAndApplyAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RescanQuietlyAsync()
    {
        try
        {
            if (_disposed || SyncDirectory == null) return;
            await RescanAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Library rescan failed");
        }
    }

    private void StartWatcher()
    {
        _watcher?.Dispose();
        _watcher = null;
        _restartWatcher = false;
        if (SyncDirectory == null || !Directory.Exists(SyncDirectory)) return;

        var watcher = new FileSystemWatcher(SyncDirectory)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
        };
        watcher.Created += OnFileEvent;
        watcher.Deleted += OnFileEvent;
        watcher.Changed += OnFileEvent;
        watcher.Renamed += OnFileEvent;
        watcher.Error += OnWatcherError;
        watcher.EnableRaisingEvents = true;
        _watcher = watcher;
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        // Buffer overflow (events were lost) or the watched folder went away: rescan everything, new watcher.
        _logger.LogWarning(e.GetException(), "Library watcher error; rescanning");
        _restartWatcher = true;
        _debounce.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        var oldPath = (e as RenamedEventArgs)?.OldFullPath;
        if (!IsRelevant(e.FullPath) && (oldPath == null || !IsRelevant(oldPath))) return;
        if (IsSuppressed(e.FullPath) && (oldPath == null || IsSuppressed(oldPath))) return;
        _debounce.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Only the library levels matter: collections (depth 1), their markers and entries (depth 2) and sidecars
    /// (depth 3). Files deeper inside a visual novel (saves written while it runs) are ignored.
    /// </summary>
    private bool IsRelevant(string path)
    {
        if (SyncDirectory == null) return false;
        var relative = Path.GetRelativePath(SyncDirectory, path);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)) return false;
        var parts = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts[0].StartsWith('.')) return false; // staging and other hidden folders
        var depth = parts.Length;
        return depth is 1 or 2 || (depth == 3 && string.Equals(Path.GetFileName(path), VnSidecar.FileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Marks paths this service is about to change, so the watcher events they cause are ignored.</summary>
    private void Suppress(params string[] paths)
    {
        lock (_suppressed)
        {
            var until = DateTime.UtcNow + SuppressFor;
            foreach (var path in paths) _suppressed[Path.GetFullPath(path)] = until;
        }
    }

    private bool IsSuppressed(string path)
    {
        lock (_suppressed)
        {
            var now = DateTime.UtcNow;
            foreach (var expired in _suppressed.Where(p => p.Value < now).Select(p => p.Key).ToList())
                _suppressed.Remove(expired);

            var full = Path.GetFullPath(path);
            return _suppressed.Keys.Any(p => string.Equals(full, p, StringComparison.OrdinalIgnoreCase) ||
                                             full.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        }
    }

    // ================================================================ operations

    public async Task<LibraryCollection> CreateCollectionAsync(string name)
    {
        var id = await RunAsync(() =>
        {
            var sync = RequireSyncDirectory();
            var path = LibraryNames.UniquePath(sync, LibraryNames.Sanitize(name));
            var marker = new CollectionMarker { Id = Guid.NewGuid() };
            Suppress(path);
            Directory.CreateDirectory(path);
            LibraryJson.Write(Path.Combine(path, CollectionMarker.FileName), marker);
            return marker.Id;
        });
        return Collections.First(c => c.Id == id);
    }

    public Task RenameCollectionAsync(Guid collectionId, string newName) => RunAsync(() =>
    {
        var collection = RequireCollection(collectionId);
        var parent = Path.GetDirectoryName(collection.Path)!;
        var target = LibraryNames.UniquePath(parent, LibraryNames.Sanitize(newName), self: collection.Path);
        MoveDirectory(collection.Path, target);
        return 0;
    });

    /// <summary>Deletes an empty collection. Read Later can't be deleted; neither can a collection with anything in it.</summary>
    public Task DeleteCollectionAsync(Guid collectionId) => RunAsync(() =>
    {
        var collection = RequireCollection(collectionId);
        if (collection.IsSystem)
            throw new InvalidOperationException($"\"{collection.Name}\" is the Read Later collection and can't be deleted.");

        var contents = Directory.EnumerateFileSystemEntries(collection.Path)
            .Where(p => !string.Equals(Path.GetFileName(p), CollectionMarker.FileName, StringComparison.OrdinalIgnoreCase));
        if (contents.Any())
            throw new InvalidOperationException($"\"{collection.Name}\" isn't empty. Move its visual novels out first.");

        Suppress(collection.Path);
        File.Delete(Path.Combine(collection.Path, CollectionMarker.FileName));
        Directory.Delete(collection.Path);
        return 0;
    });

    /// <summary>Moves a visual novel folder or Steam link into another collection, keeping its id.</summary>
    public Task MoveEntryAsync(Guid entryId, Guid collectionId) => RunAsync(() =>
    {
        var (entry, from) = RequireEntry(entryId);
        var to = RequireCollection(collectionId);
        if (from.Id == to.Id) return 0;
        MoveEntryFiles(entry, to);
        return 0;
    });

    private void MoveEntryFiles(ScannedEntry entry, ScannedCollection to)
    {
        var name = entry.Kind == LibraryEntryKind.SteamLink ? Path.GetFileNameWithoutExtension(entry.Path) : Path.GetFileName(entry.Path);
        var extension = entry.Kind == LibraryEntryKind.SteamLink ? Path.GetExtension(entry.Path) : "";
        var target = LibraryNames.UniquePath(to.Path, name, extension);
        if (entry.Kind == LibraryEntryKind.SteamLink) MoveFile(entry.Path, target);
        else MoveDirectory(entry.Path, target);
    }

    /// <summary>
    /// Renames an entry. A local visual novel gets the new title in its sidecar and a matching folder name; a Steam
    /// link's file is renamed (its title is its file name).
    /// </summary>
    public Task RenameEntryAsync(Guid entryId, string newTitle) => RunAsync(() =>
    {
        var (entry, collection) = RequireEntry(entryId);
        var title = newTitle.Trim();
        var name = LibraryNames.Sanitize(title);

        if (entry.Kind == LibraryEntryKind.SteamLink)
        {
            MoveFile(entry.Path, LibraryNames.UniquePath(collection.Path, name, ".url", self: entry.Path));
            return 0;
        }

        var target = LibraryNames.UniquePath(collection.Path, name, self: entry.Path);
        MoveDirectory(entry.Path, target);

        var sidecarPath = Path.Combine(target, VnSidecar.FileName);
        var sidecar = LibraryJson.TryRead<VnSidecar>(sidecarPath) ?? entry.Sidecar!;
        sidecar.Title = title;
        Suppress(sidecarPath);
        LibraryJson.Write(sidecarPath, sidecar);
        return 0;
    });

    /// <summary>
    /// Puts an installed Steam app in a collection by writing a Steam link there. An app already linked elsewhere is
    /// moved instead (a visual novel lives in at most one collection). The game itself is never touched. A new link
    /// gets <paramref name="iconFile"/> (the game's program) as its icon when given, so Explorer shows the game's icon.
    /// </summary>
    public async Task<LibraryEntry> PlaceSteamAppAsync(long appId, string title, Guid collectionId, string? iconFile = null)
    {
        var id = await RunAsync(() =>
        {
            var to = RequireCollection(collectionId);
            if (_snapshot.Entries.Values.FirstOrDefault(e => e.Entry.SteamAppId == appId && e.Entry.Kind == LibraryEntryKind.SteamLink)
                is { Entry: { } existing, Collection: { } from })
            {
                if (from.Id != to.Id)
                    MoveFile(existing.Path, LibraryNames.UniquePath(to.Path, Path.GetFileNameWithoutExtension(existing.Path), ".url"));
                return existing.Id;
            }

            var path = LibraryNames.UniquePath(to.Path, LibraryNames.Sanitize(title), ".url");
            var newId = Guid.NewGuid();
            Suppress(path);
            var shortcut = InternetShortcut.Create(InternetShortcut.SteamRunUrl(appId));
            // Shortcuts are written in Latin-1 (as Windows writes them); a path it can't hold would point nowhere,
            // so such a link goes without an icon.
            if (!string.IsNullOrWhiteSpace(iconFile) && iconFile.All(c => c <= '\u00FF'))
                shortcut = shortcut
                    .WithValue(InternetShortcut.ShortcutSection, "IconFile", iconFile)
                    .WithValue(InternetShortcut.ShortcutSection, "IconIndex", "0");
            HiddenFile.WriteAllBytes(path, shortcut.WithLibraryId(newId).ToBytes(), hidden: false);
            return newId;
        });
        return FindEntry(id)!;
    }

    /// <summary>The staging folder (created hidden if missing), for imports to extract into.</summary>
    public string EnsureStagingDirectory()
    {
        var path = Path.Combine(RequireSyncDirectory(), StagingFolderName);
        var info = Directory.CreateDirectory(path);
        if ((info.Attributes & FileAttributes.Hidden) == 0) info.Attributes |= FileAttributes.Hidden;
        return path;
    }

    /// <summary>
    /// Moves a finished import from the staging folder into a collection as a new local visual novel. The folder must
    /// already hold its sidecar. The name is the sanitized title, made unique with " (2)", " (3)", ... The entry is in
    /// <see cref="Collections"/> when this returns.
    /// </summary>
    public async Task<LibraryEntry> AddStagedEntryAsync(string stagedFolder, Guid collectionId, string title)
    {
        var sidecar = LibraryJson.TryRead<VnSidecar>(Path.Combine(stagedFolder, VnSidecar.FileName))
                      ?? throw new InvalidOperationException("The imported folder has no library sidecar.");
        await RunAsync(() =>
        {
            var to = RequireCollection(collectionId);
            var target = LibraryNames.UniquePath(to.Path, LibraryNames.Sanitize(title));
            MoveDirectory(stagedFolder, target);
            return 0;
        });
        return FindEntry(sidecar.Id) ?? throw new InvalidOperationException("The imported visual novel didn't appear in the library.");
    }

    /// <summary>
    /// Takes a Steam app out of its collection: sends the link file to the Recycle Bin. The game itself (in the Steam
    /// library) is never touched.
    /// </summary>
    public Task RemoveSteamLinkAsync(Guid entryId) => RunAsync(() =>
    {
        var (entry, _) = RequireEntry(entryId);
        if (entry.Kind != LibraryEntryKind.SteamLink)
            throw new InvalidOperationException("Only Steam links can be removed this way.");
        Suppress(entry.Path);
        _recycleBin.Recycle(entry.Path);
        return 0;
    });

    /// <summary>
    /// Moves several entries into one collection, one at a time. Each move is a single rename on one volume, so an
    /// entry is either moved completely or not at all; one that fails (a file in use, the visual novel running) is
    /// reported and the rest still move. <paramref name="isBusy"/> lets the caller veto entries it knows are running.
    /// </summary>
    public Task<MoveResult> MoveEntriesAsync(IReadOnlyCollection<Guid> entryIds, Guid collectionId,
        Func<Guid, bool>? isBusy = null) => RunAsync(() =>
    {
        var to = RequireCollection(collectionId);
        var moved = new List<Guid>();
        var failed = new List<MoveFailure>();

        foreach (var id in entryIds.Distinct())
        {
            if (!_snapshot.Entries.TryGetValue(id, out var found))
            {
                failed.Add(new MoveFailure(id, "", "It's no longer in the library."));
                continue;
            }

            var (entry, from) = found;
            if (from.Id == to.Id) continue;
            if (isBusy?.Invoke(id) == true)
            {
                failed.Add(new MoveFailure(id, entry.Title, "It's running. Close it, then try again."));
                continue;
            }

            try
            {
                MoveEntryFiles(entry, to);
                moved.Add(id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(e, "Couldn't move {Path}", entry.Path);
                failed.Add(new MoveFailure(id, entry.Title, entry.Kind == LibraryEntryKind.LocalVn
                    ? "A file in it is in use. If it's running, close it and try again."
                    : "The link file is in use."));
            }
        }

        return new MoveResult(moved, failed);
    });

    /// <summary>Saves the program that starts a local visual novel (relative to its folder) in its sidecar.</summary>
    public Task SetExecutableAsync(Guid entryId, string executableRelativePath, string? engine = null) => RunAsync(() =>
    {
        var (entry, _) = RequireEntry(entryId);
        if (entry.Kind != LibraryEntryKind.LocalVn)
            throw new InvalidOperationException("Only local visual novels have an executable.");

        var full = Path.GetFullPath(Path.Combine(entry.Path, executableRelativePath));
        if (!full.StartsWith(Path.GetFullPath(entry.Path) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The executable must be inside the visual novel's folder.", nameof(executableRelativePath));

        var sidecarPath = Path.Combine(entry.Path, VnSidecar.FileName);
        var sidecar = LibraryJson.TryRead<VnSidecar>(sidecarPath) ?? entry.Sidecar!;
        sidecar.ExecutableRelativePath = Path.GetRelativePath(entry.Path, full);
        if (engine != null) sidecar.Engine = engine;
        Suppress(sidecarPath);
        LibraryJson.Write(sidecarPath, sidecar);
        _sidecarCache.Remove(sidecarPath);
        return 0;
    });

    /// <summary>
    /// Links a local visual novel to a known title (only ever from the user's choice: an accepted import match or
    /// "Link to a title…"). Writes <paramref name="title"/> and <paramref name="sourceIds"/> into its sidecar; ids the
    /// choice doesn't have are cleared, so a wrong earlier link doesn't linger. The folder keeps its name.
    /// </summary>
    public Task LinkToTitleAsync(Guid entryId, string title, VnSourceIds sourceIds) => RunAsync(() =>
    {
        var (entry, _) = RequireEntry(entryId);
        if (entry.Kind != LibraryEntryKind.LocalVn)
            throw new InvalidOperationException("Only local visual novels can be linked to a title.");
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("The title is empty.", nameof(title));

        var sidecarPath = Path.Combine(entry.Path, VnSidecar.FileName);
        var sidecar = LibraryJson.TryRead<VnSidecar>(sidecarPath) ?? entry.Sidecar!;
        sidecar.Title = title.Trim();
        sidecar.SourceIds = new VnSourceIds
        {
            Vndb = sourceIds.Vndb, Steam = sourceIds.Steam, Itch = sourceIds.Itch, F95 = sourceIds.F95,
            Extra = sidecar.SourceIds.Extra // fields from a newer version of the app
        };
        Suppress(sidecarPath);
        LibraryJson.Write(sidecarPath, sidecar);
        _sidecarCache.Remove(sidecarPath);
        return 0;
    });

    /// <summary>
    /// Saves which catalog title a local visual novel is (its VNDB, F95zone and Steam ids) in its sidecar, after the
    /// user confirmed the match on its gallery page. Unlike <see cref="LinkToTitleAsync"/>, its title, itch.io link and
    /// anything else in the sidecar are kept.
    /// </summary>
    public Task SetSourceIdsAsync(Guid entryId, string? vndbId, long? f95ThreadId, long? steamAppId) => RunAsync(() =>
    {
        var (entry, _) = RequireEntry(entryId);
        if (entry.Kind != LibraryEntryKind.LocalVn)
            throw new InvalidOperationException("Only local visual novels have a sidecar.");

        var sidecarPath = Path.Combine(entry.Path, VnSidecar.FileName);
        var sidecar = LibraryJson.TryRead<VnSidecar>(sidecarPath) ?? entry.Sidecar!;
        sidecar.SourceIds ??= new VnSourceIds();
        sidecar.SourceIds.Vndb = string.IsNullOrWhiteSpace(vndbId) ? null : vndbId.Trim().ToLowerInvariant();
        sidecar.SourceIds.F95 = f95ThreadId;
        sidecar.SourceIds.Steam = steamAppId;
        Suppress(sidecarPath);
        LibraryJson.Write(sidecarPath, sidecar);
        _sidecarCache.Remove(sidecarPath);
        return 0;
    });

    /// <summary>
    /// Why <paramref name="name"/> can't be used for a collection, or null when it can: invalid characters, reserved
    /// names, or something with that name already in the sync directory (other than the collection being renamed).
    /// </summary>
    public string? ValidateCollectionName(string name, Guid? renaming = null)
    {
        if (LibraryNames.Validate(name) is { } error) return error;
        if (SyncDirectory == null) return null;

        var trimmed = name.Trim();
        var self = renaming is { } id ? _snapshot.Collections.FirstOrDefault(c => c.Id == id) : null;
        if (self != null && string.Equals(self.Name, trimmed, StringComparison.OrdinalIgnoreCase)) return null; // same or case-only

        var path = Path.Combine(SyncDirectory, trimmed);
        if (_snapshot.Collections.Any(c => string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            return $"There's already a collection named \u201c{trimmed}\u201d.";
        if (Directory.Exists(path) || File.Exists(path))
            return $"Something named \u201c{trimmed}\u201d is already in the library folder.";
        return null;
    }

    /// <summary>
    /// True when the collection's folder holds nothing but its marker. Checked on disk, so any file counts, including
    /// shortcuts the library doesn't list.
    /// </summary>
    public bool IsCollectionEmpty(Guid collectionId)
    {
        var collection = _snapshot.Collections.FirstOrDefault(c => c.Id == collectionId);
        if (collection == null) return false;
        try
        {
            return !Directory.EnumerateFileSystemEntries(collection.Path)
                .Any(p => !string.Equals(Path.GetFileName(p), CollectionMarker.FileName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Runs a filesystem change under the gate, then rescans so the model is current when this returns.</summary>
    private async Task<T> RunAsync<T>(Func<T> change)
    {
        await _gate.WaitAsync();
        try
        {
            var result = await Task.Run(change);
            await ScanAndApplyAsync();
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private string RequireSyncDirectory() =>
        SyncDirectory ?? throw new InvalidOperationException("The library hasn't been started.");

    private ScannedCollection RequireCollection(Guid id) =>
        _snapshot.Collections.FirstOrDefault(c => c.Id == id) ?? throw new KeyNotFoundException($"No collection {id}.");

    private (ScannedEntry Entry, ScannedCollection Collection) RequireEntry(Guid id) =>
        _snapshot.Entries.TryGetValue(id, out var found) ? found : throw new KeyNotFoundException($"No library entry {id}.");

    private void MoveDirectory(string from, string to)
    {
        if (string.Equals(from, to, StringComparison.Ordinal)) return;
        Suppress(from, to);
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            // Case-only rename: go through a temporary name.
            var temp = from + ".renaming-" + Guid.NewGuid().ToString("N")[..8];
            Suppress(temp);
            Directory.Move(from, temp);
            Directory.Move(temp, to);
        }
        else
        {
            Directory.Move(from, to);
        }
    }

    private void MoveFile(string from, string to)
    {
        if (string.Equals(from, to, StringComparison.Ordinal)) return;
        Suppress(from, to);
        File.Move(from, to); // case-only renames work for files
    }

    // ================================================================ scan

    private async Task ScanAndApplyAsync()
    {
        var sync = RequireSyncDirectory();
        var previous = _snapshot;
        var snapshot = await Task.Run(() => Scan(sync, previous));
        _snapshot = snapshot;
        if (_restartWatcher || _watcher == null) StartWatcher();
        await _ui.InvokeAsync(() => Apply(snapshot));
    }

    private sealed record ScannedEntry(Guid Id, LibraryEntryKind Kind, string Title, string Path, long? SteamAppId, VnSidecar? Sidecar);

    private sealed record ScannedCollection(Guid Id, string Name, string Path, bool IsSystem, List<ScannedEntry> Entries);

    private sealed record Snapshot(
        List<ScannedCollection> Collections,
        Dictionary<Guid, (ScannedEntry Entry, ScannedCollection Collection)> Entries,
        List<string> Unsorted)
    {
        public static readonly Snapshot Empty = new([], [], []);

        public string? PathOf(Guid id) =>
            Entries.TryGetValue(id, out var e) ? e.Entry.Path : Collections.FirstOrDefault(c => c.Id == id)?.Path;
    }

    private static bool IsSkipped(FileSystemInfo info) =>
        info.Name.StartsWith('.') || (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

    /// <summary>Whether a folder at the top of the sync directory is a visual novel rather than a collection.</summary>
    private static bool LooksLikeVn(DirectoryInfo dir)
    {
        try
        {
            return File.Exists(Path.Combine(dir.FullName, VnSidecar.FileName)) ||
                   Directory.Exists(Path.Combine(dir.FullName, "renpy")) ||
                   dir.EnumerateFiles("*.exe").Any();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private Snapshot Scan(string sync, Snapshot previous)
    {
        Directory.CreateDirectory(sync);
        var unsorted = new List<string>();

        // ---- collections
        var found = new List<(DirectoryInfo Dir, CollectionMarker Marker)>();
        foreach (var dir in new DirectoryInfo(sync).EnumerateDirectories().Where(d => !IsSkipped(d)).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
        {
            var markerPath = Path.Combine(dir.FullName, CollectionMarker.FileName);
            var marker = LibraryJson.TryRead<CollectionMarker>(markerPath);
            if (marker == null || marker.Id == Guid.Empty)
            {
                if (LooksLikeVn(dir))
                {
                    unsorted.Add(dir.FullName);
                    continue;
                }

                marker = new CollectionMarker { Id = Guid.NewGuid() };
                WriteMarker(markerPath, marker);
            }

            found.Add((dir, marker));
        }

        // Folders copied in Explorer carry the same id: the one at the id's known path keeps it.
        foreach (var group in found.GroupBy(f => f.Marker.Id).Where(g => g.Count() > 1))
        {
            var keeper = KeeperOf(group, f => f.Dir.FullName, previous.PathOf(group.Key));
            foreach (var other in group.Where(f => f != keeper))
            {
                other.Marker.Id = Guid.NewGuid();
                other.Marker.IsSystem = false;
                WriteMarker(Path.Combine(other.Dir.FullName, CollectionMarker.FileName), other.Marker);
            }
        }

        // Exactly one Read Later.
        var system = found.Where(f => f.Marker.IsSystem).ToList();
        if (system.Count > 1)
        {
            var keeper = system.FirstOrDefault(f => f.Marker.Id == _readLaterId);
            if (keeper.Dir == null) keeper = system[0];
            foreach (var other in system.Where(f => f.Marker.Id != keeper.Marker.Id))
            {
                other.Marker.IsSystem = false;
                WriteMarker(Path.Combine(other.Dir.FullName, CollectionMarker.FileName), other.Marker);
            }
        }
        else if (system.Count == 0)
        {
            var path = LibraryNames.UniquePath(sync, ReadLaterName);
            var marker = new CollectionMarker { Id = _readLaterId ?? Guid.NewGuid(), IsSystem = true };
            if (found.Any(f => f.Marker.Id == marker.Id)) marker.Id = Guid.NewGuid();
            Suppress(path);
            Directory.CreateDirectory(path);
            WriteMarker(Path.Combine(path, CollectionMarker.FileName), marker);
            found.Add((new DirectoryInfo(path), marker));
            _logger.LogInformation("Created the Read Later collection at {Path}", path);
        }

        _readLaterId = found.First(f => f.Marker.IsSystem).Marker.Id;

        var collections = found
            .Select(f => new ScannedCollection(f.Marker.Id, f.Dir.Name, f.Dir.FullName, f.Marker.IsSystem, []))
            .ToList();

        // ---- entries
        var entries = new List<(ScannedEntry Entry, ScannedCollection Collection)>();
        foreach (var collection in collections)
        {
            DirectoryInfo dir = new(collection.Path);
            List<FileSystemInfo> items;
            try
            {
                items = dir.EnumerateFileSystemInfos().Where(i => !IsSkipped(i)).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(e, "Can't read collection {Path}", collection.Path);
                continue;
            }

            foreach (var item in items)
            {
                var entry = item switch
                {
                    DirectoryInfo vnDir => ReadLocalVn(vnDir),
                    FileInfo file when file.Extension.Equals(".url", StringComparison.OrdinalIgnoreCase) => ReadSteamLink(file),
                    _ => null
                };
                if (entry != null) entries.Add((entry, collection));
            }
        }

        // Copies made in Explorer share an id: the one at the id's known path keeps it, the others get new ids.
        for (var i = 0; i < entries.Count; i++)
        {
            var (entry, collection) = entries[i];
            var dupes = entries.Where(e => e.Entry.Id == entry.Id).ToList();
            if (dupes.Count < 2) continue;
            var keeper = KeeperOf(dupes, e => e.Entry.Path, previous.PathOf(entry.Id));
            if (keeper.Entry == entry) continue;
            entries[i] = (Reassign(entry), collection);
        }

        // A Steam app lives in at most one collection: extra links to the same app are left on disk but not listed.
        var previousSteamPaths = previous.Entries.Values
            .Where(e => e.Entry.Kind == LibraryEntryKind.SteamLink && e.Entry.SteamAppId != null)
            .GroupBy(e => e.Entry.SteamAppId!.Value)
            .ToDictionary(g => g.Key, g => g.First().Entry.Path);
        var listed = new List<(ScannedEntry Entry, ScannedCollection Collection)>();
        foreach (var group in entries.GroupBy(e => e.Entry.Kind == LibraryEntryKind.SteamLink ? e.Entry.SteamAppId : null))
        {
            if (group.Key is not { } appId)
            {
                listed.AddRange(group);
                continue;
            }

            var keeper = KeeperOf(group, e => e.Entry.Path, previousSteamPaths.GetValueOrDefault(appId));
            listed.Add(keeper);
            foreach (var extra in group.Where(e => e.Entry.Path != keeper.Entry.Path))
                _logger.LogWarning("Steam app {AppId} is already in the library; ignoring {Path}", appId, extra.Entry.Path);
        }

        foreach (var (entry, collection) in listed) collection.Entries.Add(entry);
        foreach (var collection in collections)
            collection.Entries.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase));

        collections = collections
            .OrderByDescending(c => c.IsSystem)
            .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new Snapshot(collections, listed.ToDictionary(e => e.Entry.Id, e => (e.Entry, e.Collection)), unsorted);
    }

    /// <summary>The item at the id's previous path, or else the first by path (stable across scans).</summary>
    private static T KeeperOf<T>(IEnumerable<T> items, Func<T, string> pathOf, string? previousPath)
    {
        var list = items.ToList();
        if (previousPath != null)
            foreach (var item in list)
                if (string.Equals(pathOf(item), previousPath, StringComparison.OrdinalIgnoreCase))
                    return item;
        return list.OrderBy(pathOf, StringComparer.OrdinalIgnoreCase).First();
    }

    private ScannedEntry? ReadLocalVn(DirectoryInfo dir)
    {
        var sidecarPath = Path.Combine(dir.FullName, VnSidecar.FileName);
        var sidecar = ReadSidecarCached(sidecarPath);
        if (sidecar == null || sidecar.Id == Guid.Empty)
        {
            sidecar ??= new VnSidecar { Title = LibraryNames.GuessTitle(dir.Name), ImportedAt = DateTimeOffset.Now };
            sidecar.Id = Guid.NewGuid();
            if (string.IsNullOrWhiteSpace(sidecar.Title)) sidecar.Title = LibraryNames.GuessTitle(dir.Name);
            if (!TryWriteSidecar(sidecarPath, sidecar)) return null;
        }

        var title = string.IsNullOrWhiteSpace(sidecar.Title) ? LibraryNames.GuessTitle(dir.Name) : sidecar.Title;
        return new ScannedEntry(sidecar.Id, LibraryEntryKind.LocalVn, title, dir.FullName, sidecar.SourceIds.Steam, sidecar);
    }

    private ScannedEntry? ReadSteamLink(FileInfo file)
    {
        var shortcut = InternetShortcut.TryRead(file.FullName);
        if (shortcut?.SteamAppId is not { } appId) return null; // some other kind of shortcut: not ours

        var id = shortcut.LibraryId;
        if (id == null)
        {
            id = Guid.NewGuid();
            try
            {
                Suppress(file.FullName);
                HiddenFile.WriteAllBytes(file.FullName, shortcut.WithLibraryId(id.Value).ToBytes(), hidden: false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(e, "Can't add a library id to {Path}", file.FullName);
                return null; // listed on a later scan, once it can be written
            }
        }

        return new ScannedEntry(id.Value, LibraryEntryKind.SteamLink, Path.GetFileNameWithoutExtension(file.Name), file.FullName, appId, null);
    }

    private ScannedEntry Reassign(ScannedEntry entry)
    {
        var id = Guid.NewGuid();
        if (entry.Kind == LibraryEntryKind.LocalVn)
        {
            var sidecarPath = Path.Combine(entry.Path, VnSidecar.FileName);
            var sidecar = LibraryJson.TryRead<VnSidecar>(sidecarPath) ?? entry.Sidecar!;
            sidecar.Id = id;
            TryWriteSidecar(sidecarPath, sidecar);
            return entry with { Id = id, Sidecar = sidecar };
        }

        var shortcut = InternetShortcut.TryRead(entry.Path);
        if (shortcut != null)
        {
            Suppress(entry.Path);
            HiddenFile.WriteAllBytes(entry.Path, shortcut.WithLibraryId(id).ToBytes(), hidden: false);
        }

        return entry with { Id = id };
    }

    private VnSidecar? ReadSidecarCached(string path)
    {
        DateTime written;
        try
        {
            if (!File.Exists(path)) return null;
            written = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (_sidecarCache.TryGetValue(path, out var cached) && cached.Written == written) return cached.Sidecar;
        var sidecar = LibraryJson.TryRead<VnSidecar>(path);
        if (sidecar != null) _sidecarCache[path] = (written, sidecar);
        return sidecar;
    }

    private bool TryWriteSidecar(string path, VnSidecar sidecar)
    {
        try
        {
            Suppress(path);
            LibraryJson.Write(path, sidecar);
            _sidecarCache.Remove(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Can't write {Path}", path);
            return false;
        }
    }

    private void WriteMarker(string path, CollectionMarker marker)
    {
        Suppress(path);
        LibraryJson.Write(path, marker);
    }

    // ================================================================ apply (UI thread)

    private void Apply(Snapshot snapshot)
    {
        var collectionsById = Collections.ToDictionary(c => c.Id);
        var entriesById = Collections.SelectMany(c => c.Entries).ToDictionary(e => e.Id);

        // Take entries out of collections they no longer belong to first, so none is ever listed twice.
        foreach (var collection in Collections)
        {
            for (var i = collection.Entries.Count - 1; i >= 0; i--)
            {
                var entry = collection.Entries[i];
                if (!snapshot.Entries.TryGetValue(entry.Id, out var now) || now.Collection.Id != collection.Id)
                    collection.Entries.RemoveAt(i);
            }
        }

        var desiredCollections = new List<LibraryCollection>();
        foreach (var scanned in snapshot.Collections)
        {
            if (!collectionsById.TryGetValue(scanned.Id, out var collection))
                collection = new LibraryCollection(scanned.Id);
            collection.Name = scanned.Name;
            collection.Path = scanned.Path;
            collection.IsSystem = scanned.IsSystem;

            var desiredEntries = scanned.Entries.Select(s =>
            {
                if (!entriesById.TryGetValue(s.Id, out var entry) || entry.Kind != s.Kind)
                    entry = new LibraryEntry(s.Id, s.Kind);
                entry.Title = s.Title;
                entry.Path = s.Path;
                entry.CollectionId = scanned.Id;
                entry.SteamAppId = s.SteamAppId;
                entry.Sidecar = s.Sidecar;
                return entry;
            }).ToList();

            SyncList(collection.Entries, desiredEntries);
            desiredCollections.Add(collection);
        }

        SyncList(Collections, desiredCollections);
        SyncList(UnsortedFolders, snapshot.Unsorted);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Makes <paramref name="target"/> equal <paramref name="desired"/> with the fewest changes.</summary>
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

    public sealed record MoveFailure(Guid EntryId, string Title, string Reason);

    public sealed record MoveResult(IReadOnlyList<Guid> Moved, IReadOnlyList<MoveFailure> Failed);

    public void Dispose()
    {
        _disposed = true;
        _watcher?.Dispose();
        _debounce.Dispose();
        _gate.Dispose();
    }
}
