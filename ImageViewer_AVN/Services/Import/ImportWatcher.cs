using System.Collections.Concurrent;
using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImageViewer_AVN.Services.Import;

/// <summary>
/// Watches the watch folders (top level only) for archives and installers. A file is reported through
/// <see cref="FileReady"/> once it is complete (<see cref="FileStability"/>), however many events its download raised;
/// in-progress and temporary names are ignored. Events are raised on a thread-pool thread.
/// </summary>
public sealed class ImportWatcher(FileStability stability, ILogger<ImportWatcher>? logger = null) : IDisposable
{
    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _checking = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();

    /// <summary>A listed kind of file is complete and ready to show.</summary>
    public event Action<string>? FileReady;

    /// <summary>A file was deleted or renamed away.</summary>
    public event Action<string>? FileGone;

    /// <summary>Events may have been lost (buffer overflow): the folder should be scanned again.</summary>
    public event Action<string>? FolderNeedsRescan;

    public IReadOnlyCollection<string> Folders
    {
        get
        {
            lock (_watchers) return _watchers.Keys.ToList();
        }
    }

    /// <summary>Watches exactly these folders (missing ones are skipped until they exist and this is called again).</summary>
    public void Watch(IEnumerable<string> folders)
    {
        var wanted = folders.Where(Directory.Exists).Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        lock (_watchers)
        {
            foreach (var gone in _watchers.Keys.Where(f => !wanted.Contains(f)).ToList())
            {
                _watchers[gone].Dispose();
                _watchers.Remove(gone);
            }

            foreach (var folder in wanted.Where(f => !_watchers.ContainsKey(f)))
            {
                try
                {
                    _watchers[folder] = Create(folder);
                }
                catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(e, "Can't watch {Folder}", folder);
                }
            }
        }
    }

    /// <summary>Waits (in the background) until the file is complete, then raises <see cref="FileReady"/>.</summary>
    public void Check(string path)
    {
        if (ImportFiles.KindOf(path) == null || !_checking.TryAdd(path, 0)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                if (await stability.WaitUntilCompleteAsync(path, ct: _stop.Token)) FileReady?.Invoke(path);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "Checking {Path} failed", path);
            }
            finally
            {
                _checking.TryRemove(path, out _);
            }
        });
    }

    private FileSystemWatcher Create(string folder)
    {
        var watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = false,
            InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        watcher.Created += (_, e) => Check(e.FullPath);
        watcher.Changed += (_, e) => Check(e.FullPath);
        watcher.Renamed += (_, e) =>
        {
            // A browser finishing a download renames "name.zip.crdownload" to "name.zip".
            if (ImportFiles.KindOf(e.OldFullPath) != null) FileGone?.Invoke(e.OldFullPath);
            Check(e.FullPath);
        };
        watcher.Deleted += (_, e) =>
        {
            if (ImportFiles.KindOf(e.FullPath) != null) FileGone?.Invoke(e.FullPath);
        };
        watcher.Error += (_, e) =>
        {
            _logger.LogWarning(e.GetException(), "Watch folder {Folder} lost events; rescanning", folder);
            FolderNeedsRescan?.Invoke(folder);
        };
        watcher.EnableRaisingEvents = true;
        return watcher;
    }

    public void Dispose()
    {
        _stop.Cancel();
        lock (_watchers)
        {
            foreach (var watcher in _watchers.Values) watcher.Dispose();
            _watchers.Clear();
        }
    }
}
