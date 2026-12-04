using System.IO;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.Library;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.GameProcess;

/// <summary>
/// Keeps one AVN row per library entry (same id), which is where play time and saved scenes are kept: rows are created
/// for new entries, follow renames and moves, and are deleted when an entry leaves the library. Runs after every
/// library change. Rows outside the sync directory (older imports) are left alone.
/// </summary>
public sealed class LibraryAvnSync(LibraryService library, VnTableRepo repo, ILogger<LibraryAvnSync> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _started;

    public void Start()
    {
        if (_started) return;
        _started = true;
        library.Changed += (_, _) => _ = SyncAsync();
        _ = SyncAsync();
    }

    /// <summary>Makes sure one entry has its row (before launching it), without touching other rows.</summary>
    public async Task EnsureAsync(LibraryEntry entry)
    {
        await _gate.WaitAsync();
        try
        {
            await repo.SyncLibraryAvnsAsync([ToAvn(entry)], syncDirectory: null);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SyncAsync()
    {
        // Snapshot on the calling thread (the library raises Changed where it changes its collections).
        var entries = library.Collections.SelectMany(c => c.Entries).Select(ToAvn).ToList();
        var syncDirectory = library.SyncDirectory;

        // Deleting needs a library that is really there: a missing or unplugged sync directory (or an empty scan)
        // must not wipe the play time of every visual novel.
        var canDelete = entries.Count > 0 && !string.IsNullOrEmpty(syncDirectory) && Directory.Exists(syncDirectory);

        await _gate.WaitAsync();
        try
        {
            await repo.SyncLibraryAvnsAsync(entries, canDelete ? syncDirectory : null);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Updating the AVN rows of library entries failed");
        }
        finally
        {
            _gate.Release();
        }
    }

    private static LibraryAvn ToAvn(LibraryEntry entry) => new(entry.Id, entry.Title, entry.Path);
}
