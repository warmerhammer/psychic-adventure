using System.Collections.ObjectModel;
using System.IO;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Services.Library;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImageViewer_AVN.Services.Import;

/// <summary>
/// The Import Manager's model: the files waiting in the watch folders (<see cref="Items"/>) and what was imported
/// (<see cref="History"/>).
/// <list type="bullet">
/// <item>New files are listed when they finish downloading. At startup, only files that arrived after their watch
/// folder was added are listed; <see cref="ScanFolderAsync"/> lists older ones on request.</item>
/// <item>Dismissed and imported files are remembered (by path, size and time) and not listed again.</item>
/// <item>Imports run one at a time, so several big archives don't compete for the disk.</item>
/// </list>
/// Collections change on the UI thread (<see cref="IUiDispatcher"/>).
/// </summary>
public sealed class ImportQueue : IDisposable
{
    private readonly LibraryService _library;
    private readonly ILibrarySettings _settings;
    private readonly ArchiveImporter _importer;
    private readonly IImportStore _store;
    private readonly IUiDispatcher _ui;
    private readonly ImportWatcher _watcher;
    private readonly ILogger _logger;
    private readonly DownloadMatcher? _matcher;
    private readonly SemaphoreSlim _importOne = new(1, 1);
    private readonly HashSet<ImportFingerprint> _seen = [];
    private Task? _started;

    public ImportQueue(LibraryService library, ILibrarySettings settings, ArchiveImporter importer, IImportStore store,
        IUiDispatcher ui, ImportWatcher watcher, ILogger<ImportQueue>? logger = null, DownloadMatcher? matcher = null)
    {
        _matcher = matcher;
        _library = library;
        _settings = settings;
        _importer = importer;
        _store = store;
        _ui = ui;
        _watcher = watcher;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _watcher.FileReady += path => _ = OfferAsync(path, explicitlyAdded: false);
        _watcher.FileGone += path => _ = RemoveGoneAsync(path);
        _watcher.FolderNeedsRescan += folder => _ = ScanAsync(folder, includeOlder: false);
    }

    public ObservableCollection<ImportItem> Items { get; } = [];

    /// <summary>Imported visual novels, newest first.</summary>
    public ObservableCollection<ImportHistoryRecord> History { get; } = [];

    /// <summary>A visual novel was imported (raised on the UI thread).</summary>
    public event Action<ImportItem, ImportResult>? Imported;

    /// <summary>Starts watching and lists what arrived while the app was closed. Safe to call more than once.</summary>
    public Task StartAsync() => _started ??= StartCoreAsync();

    private async Task StartCoreAsync()
    {
        await _settings.Ready;
        await _library.WhenStarted;
        foreach (var seen in await _store.LoadSeenAsync()) _seen.Add(seen);
        StampNewWatchFolders();
        CleanUpStaging();

        var history = await _store.ListAsync(limit: 500);
        await _ui.InvokeAsync(() =>
        {
            foreach (var record in history.Where(r => r.Outcome == ImportOutcome.Imported)) History.Add(record);
        });

        var folders = _settings.WatchFolders;
        _watcher.Watch(folders);
        foreach (var folder in folders) await ScanAsync(folder, includeOlder: false);
    }

    // ---------------------------------------------------------------- watch folders

    public IReadOnlyList<string> WatchFolders => _settings.WatchFolders;

    public async Task AddWatchFolderAsync(string folder)
    {
        folder = Path.GetFullPath(folder);
        if (_settings.WatchFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) return;
        _settings.WatchFolders = [.. _settings.WatchFolders, folder];
        var stamps = new Dictionary<string, DateTimeOffset>(_settings.WatchFoldersAddedAt, StringComparer.OrdinalIgnoreCase)
        {
            [folder] = DateTimeOffset.Now
        };
        _settings.WatchFoldersAddedAt = stamps;
        _watcher.Watch(_settings.WatchFolders);
        await Task.CompletedTask;
    }

    public async Task RemoveWatchFolderAsync(string folder)
    {
        _settings.WatchFolders = _settings.WatchFolders.Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase)).ToList();
        var stamps = new Dictionary<string, DateTimeOffset>(_settings.WatchFoldersAddedAt, StringComparer.OrdinalIgnoreCase);
        stamps.Remove(folder);
        _settings.WatchFoldersAddedAt = stamps;
        _watcher.Watch(_settings.WatchFolders);

        await _ui.InvokeAsync(() =>
        {
            foreach (var item in Items.Where(i => !i.IsBusy && string.Equals(i.Folder, Path.GetFullPath(folder).TrimEnd('\\'),
                         StringComparison.OrdinalIgnoreCase)).ToList())
                Items.Remove(item);
        });
    }

    /// <summary>
    /// Lists every archive and installer in the folder, including ones from before it was added (but not dismissed or
    /// imported ones). Returns how many were added.
    /// </summary>
    public Task<int> ScanFolderAsync(string folder) => ScanAsync(folder, includeOlder: true);

    /// <summary>Lists one file chosen by the user (or handed over by the browser), wherever it is.</summary>
    public Task AddFileAsync(string path) => OfferAsync(path, explicitlyAdded: true);

    private void StampNewWatchFolders()
    {
        var stamps = new Dictionary<string, DateTimeOffset>(_settings.WatchFoldersAddedAt, StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var folder in _settings.WatchFolders.Where(f => !stamps.ContainsKey(f)))
        {
            // A folder from before this was tracked (the default Downloads): count from now, so old downloads stay out.
            stamps[folder] = DateTimeOffset.Now;
            changed = true;
        }

        if (changed) _settings.WatchFoldersAddedAt = stamps;
    }

    private async Task<int> ScanAsync(string folder, bool includeOlder)
    {
        if (!Directory.Exists(folder)) return 0;
        var since = includeOlder ? DateTimeOffset.MinValue
            : _settings.WatchFoldersAddedAt.TryGetValue(folder, out var added) ? added : DateTimeOffset.Now;

        var count = 0;
        IEnumerable<FileInfo> files;
        try
        {
            files = new DirectoryInfo(folder).EnumerateFiles().ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Can't read {Folder}", folder);
            return 0;
        }

        foreach (var file in files)
        {
            if (ImportFiles.KindOf(file.FullName) == null || ArrivedAt(file) < since) continue;
            if (_seen.Contains(ImportFingerprint.Of(file))) continue; // dismissed or imported
            if (FileStability.CanOpenExclusively(file.FullName) && !ImportFiles.HasPartialSibling(file.FullName))
            {
                if (await OfferAsync(file.FullName, explicitlyAdded: false)) count++;
            }
            else
            {
                _watcher.Check(file.FullName); // still being written: list it when it's done
            }
        }

        return count;
    }

    /// <summary>Lists the file unless it's already listed, or was dismissed or imported (unless the user asked for it).</summary>
    private async Task<bool> OfferAsync(string path, bool explicitlyAdded)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || ImportFiles.KindOf(path) is not { } kind) return false;
            var fingerprint = ImportFingerprint.Of(file);
            if (!explicitlyAdded && _seen.Contains(fingerprint)) return false;

            var added = false;
            await _ui.InvokeAsync(() =>
            {
                if (Items.Any(i => i.Fingerprint.Equals(fingerprint))) return;
                // A newer download replaced the file: drop the stale row.
                foreach (var stale in Items.Where(i => !i.IsBusy && string.Equals(i.Path, file.FullName, StringComparison.OrdinalIgnoreCase)).ToList())
                    Items.Remove(stale);

                var item = new ImportItem(file, kind, ArrivedAt(file), DefaultDestinationId());
                var index = 0;
                while (index < Items.Count && Items[index].ArrivedAt >= item.ArrivedAt) index++;
                Items.Insert(index, item); // newest first
                added = true;
                if (item.IsArchive && _matcher != null)
                {
                    item.IsMatching = true;
                    _ = SuggestAsync(item);
                }
            });
            return added;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't list {Path}", path);
            return false;
        }
    }

    private Task RemoveGoneAsync(string path) => _ui.InvokeAsync(() =>
    {
        foreach (var item in Items.Where(i => !i.IsBusy && string.Equals(i.Path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)).ToList())
            Items.Remove(item);
    });

    private static DateTimeOffset ArrivedAt(FileInfo file) =>
        new(file.CreationTimeUtc > file.LastWriteTimeUtc ? file.CreationTimeUtc : file.LastWriteTimeUtc, TimeSpan.Zero);

    private Guid? DefaultDestinationId() => _library.DefaultDestination?.Id;

    // ---------------------------------------------------------------- which visual novel a download is

    // Looks for the title the archive is (wishlist first, then the catalog) and shows it as a suggestion.
    private async Task SuggestAsync(ImportItem item)
    {
        TitleMatch? suggestion = null;
        try
        {
            suggestion = await Task.Run(() => _matcher!.SuggestAsync(item.FileName));
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Couldn't look for a match for {Path}", item.Path);
        }

        await _ui.InvokeAsync(() =>
        {
            item.IsMatching = false;
            if (item.Match == null) item.Suggestion = suggestion; // the user may have picked one meanwhile
        });
    }

    /// <summary>Confirms the row's suggestion: it will be written into the visual novel's sidecar on import.</summary>
    public void AcceptMatch(ImportItem item)
    {
        if (item.IsBusy || item.Suggestion is not { } suggestion) return;
        item.Match = suggestion;
    }

    /// <summary>The user chose the title themselves ("Change" or "Link to a title…").</summary>
    public void SetMatch(ImportItem item, TitleMatch match)
    {
        if (item.IsBusy) return;
        item.Suggestion = null;
        item.Match = match;
    }

    /// <summary>Drops the suggestion and any confirmed match; the row offers "Link to a title…".</summary>
    public void ClearMatch(ImportItem item)
    {
        if (item.IsBusy) return;
        item.Suggestion = null;
        item.Match = null;
    }

    // ---------------------------------------------------------------- actions

    public async Task DismissAsync(IEnumerable<ImportItem> items)
    {
        foreach (var item in items.Where(i => !i.IsBusy).ToList())
        {
            _seen.Add(item.Fingerprint);
            await _store.MarkSeenAsync(item.Fingerprint, ImportSeenReason.Dismissed);
            await _ui.InvokeAsync(() => Items.Remove(item));
        }
    }

    public void SetDestination(IEnumerable<ImportItem> items, Guid collectionId)
    {
        foreach (var item in items.Where(i => i.IsArchive && !i.IsBusy)) item.DestinationId = collectionId;
    }

    /// <summary>Imports the archives among <paramref name="items"/>, one after another.</summary>
    public async Task ImportAsync(IEnumerable<ImportItem> items)
    {
        var queued = items.Where(i => i.CanImport).ToList();
        foreach (var item in queued)
        {
            item.Reason = null;
            item.Progress = 0;
            item.IsWaiting = true;
            item.Status = ImportItemStatus.Importing;
            item.Cancellation = new CancellationTokenSource();
        }

        foreach (var item in queued) await ImportOneAsync(item);
    }

    public void Cancel(ImportItem item) => item.Cancellation?.Cancel();

    private async Task ImportOneAsync(ImportItem item)
    {
        var ct = item.Cancellation?.Token ?? CancellationToken.None;
        try
        {
            await _importOne.WaitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            BackToReady(item);
            return;
        }

        try
        {
            item.IsWaiting = false;
            item.DestinationId ??= DefaultDestinationId();
            var destination = item.DestinationId is { } id && _library.Collections.Any(c => c.Id == id)
                ? id
                : throw new ImportProblemException(item.DestinationId == null
                    ? "Choose a collection to import into."
                    : "The chosen collection no longer exists. Choose another one.");

            var progress = new Progress<double>(p => item.Progress = p);
            var result = await _importer.ImportAsync(item.Path, destination, progress, ct);

            _seen.Add(item.Fingerprint);
            await _store.MarkSeenAsync(item.Fingerprint, ImportSeenReason.Imported, CancellationToken.None);

            // A confirmed match: write its title and ids into the sidecar. The wishlist entry stays where it is; the
            // visual novel now counts as owned, so its card shows the badge.
            var key = VnKey.Local(result.Entry.Id);
            var title = result.Entry.Title;
            string? note = null;
            if (item.Match is { } match)
            {
                try
                {
                    await _library.LinkToTitleAsync(result.Entry.Id, match.Title, match.SourceIds);
                    key = match.Key;
                    title = match.Title;
                    note = match.Source == MatchSource.Wishlist
                        ? $"Matched wishlist entry: {match.Title}"
                        : $"Matched catalog entry: {match.Title}";
                }
                catch (Exception e)
                {
                    _logger.LogWarning(e, "Couldn't link {Path} to {Title}", result.Entry.Path, match.Title);
                    note = $"Imported, but couldn't link it to {match.Title}: {e.Message}";
                }
            }

            var record = new ImportHistoryRecord(Guid.NewGuid(), key, result.Entry.Id, item.Path,
                result.Entry.Path, ImportOutcome.Imported, null, DateTimeOffset.Now, title,
                result.Detection.Engine.ToString(), note);
            await _store.AddAsync(record, CancellationToken.None);

            await _ui.InvokeAsync(() =>
            {
                Items.Remove(item);
                History.Insert(0, record);
                Imported?.Invoke(item, result);
            });
        }
        catch (OperationCanceledException)
        {
            BackToReady(item);
        }
        catch (Exception e)
        {
            if (e is not ImportProblemException) _logger.LogError(e, "Importing {Path} failed", item.Path);
            item.Reason = e is ImportProblemException ? e.Message : $"The import failed: {e.Message}";
            item.IsWaiting = false;
            item.Status = ImportItemStatus.NeedsAttention;
        }
        finally
        {
            item.Cancellation?.Dispose();
            item.Cancellation = null;
            _importOne.Release();
        }
    }

    private static void BackToReady(ImportItem item)
    {
        item.IsWaiting = false;
        item.Progress = 0;
        item.Status = ImportItemStatus.Ready;
        item.Cancellation?.Dispose();
        item.Cancellation = null;
    }

    /// <summary>Removes staging folders left by an import that was interrupted (the app closed or crashed).</summary>
    private void CleanUpStaging()
    {
        try
        {
            if (_library.SyncDirectory == null) return;
            var staging = Path.Combine(_library.SyncDirectory, LibraryService.StagingFolderName);
            if (!Directory.Exists(staging)) return;
            foreach (var dir in Directory.GetDirectories(staging))
            {
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(e, "Couldn't remove old staging folder {Dir}", dir);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Couldn't clean up the staging folder");
        }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _importOne.Dispose();
    }
}
