using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ImageViewer_AVN.DataModels.Library;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.GameProcess;

/// <summary>
/// Watches a running Ren'Py game's save folder and copies every save the player makes into the
/// Image Viewer library. Also asks the game (through imageviewer_favorites.rpy) to load a library scene.
/// One instance per launched game.
/// </summary>
public sealed class FavoritesBridge : IDisposable
{
    public const string HookFileName = "imageviewer_favorites.rpy";

    // Ren'Py names saves "<slot>-LT1.save" (older builds: "<slot>.save").
    private static readonly Regex SaveFileName =
        new(@"^(?<slot>.+?)(-LT\d+)?\.save$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Ren'Py writes a temp file and renames it; wait for writes to settle before reading.
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(500);

    // At startup Ren'Py syncs older saves between folders; ignore anything saved before launch.
    private static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(5);

    private readonly Guid _gameId;
    private readonly string _gameRoot;
    private readonly string _cmdPath;
    private readonly string _resPath;
    private readonly string _libraryDir;
    private readonly DateTime _startedUtc = DateTime.UtcNow;
    private readonly ILogger? _logger;
    private readonly FileSystemWatcher _savesWatcher;

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pending =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, byte> _imported = new();

    /// <summary>Raised on a background thread for each save copied into the library.</summary>
    public event Action<FavoriteScene>? SceneSaved;

    public FavoritesBridge(Guid gameId, string gameRoot, string libraryRoot, ILogger? logger = null)
    {
        _gameId = gameId;
        _gameRoot = gameRoot;
        _logger = logger;

        var bridgeDir = Path.Combine(gameRoot, "imageviewer");
        _cmdPath = Path.Combine(bridgeDir, "command.json");
        _resPath = Path.Combine(bridgeDir, "result.json");
        _libraryDir = Path.Combine(libraryRoot, gameId.ToString("N"));

        var savesDir = Path.Combine(gameRoot, "game", "saves");
        Directory.CreateDirectory(bridgeDir);
        Directory.CreateDirectory(savesDir);
        Directory.CreateDirectory(_libraryDir);

        _savesWatcher = new FileSystemWatcher(savesDir, "*.save")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite
        };
        _savesWatcher.Created += (_, e) => Schedule(e.FullPath);
        _savesWatcher.Changed += (_, e) => Schedule(e.FullPath);
        _savesWatcher.Renamed += (_, e) => Schedule(e.FullPath);
        _savesWatcher.EnableRaisingEvents = true;
    }

    // ---------------------------------------------------------------- hook install

    /// <summary>True when the player has already allowed Saved Scenes for this game.</summary>
    public static bool IsHookInstalled(string gameRoot)
        => File.Exists(Path.Combine(gameRoot, "game", HookFileName));

    /// <summary>Copy the hook script into the game's game/ folder (idempotent).</summary>
    public static void InstallHook(string gameRoot, string hookSourcePath)
        => File.Copy(hookSourcePath, Path.Combine(gameRoot, "game", HookFileName), overwrite: true);

    public static void UninstallHook(string gameRoot)
    {
        foreach (var ext in new[] { ".rpy", ".rpyc" })
        {
            var p = Path.Combine(gameRoot, "game", Path.ChangeExtension(HookFileName, ext));
            if (File.Exists(p)) File.Delete(p);
        }
    }

    // ---------------------------------------------------------------- import saves

    private void Schedule(string path)
    {
        if (!path.EndsWith(".save", StringComparison.OrdinalIgnoreCase)) return;

        // Debounce: one import per file after the burst of events from a single save.
        var cts = new CancellationTokenSource();
        _pending.AddOrUpdate(path, cts, (_, old) =>
        {
            old.Cancel();
            return cts;
        });
        _ = ImportAfterDelayAsync(path, cts);
    }

    private async Task ImportAfterDelayAsync(string path, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(SettleDelay, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return; // a newer event for the same file took over
        }
        finally
        {
            _pending.TryRemove(KeyValuePair.Create(path, cts));
        }

        try
        {
            var scene = TryImport(path);
            if (scene != null) SceneSaved?.Invoke(scene);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Could not copy save {Path} into the library", path);
        }
        finally
        {
            cts.Dispose();
        }
    }

    private FavoriteScene? TryImport(string path)
    {
        var match = SaveFileName.Match(Path.GetFileName(path));
        if (!match.Success) return null;

        var slot = match.Groups["slot"].Value;
        if (!IsPlayerSave(slot)) return null;

        var save = ReadSave(path);
        if (save is null) return null;

        var savedAt = save.SavedAtUtc ?? File.GetLastWriteTimeUtc(path);
        if (savedAt < _startedUtc - StartupGrace) return null; // old save, not made this session
        if (!_imported.TryAdd($"{slot}|{savedAt.Ticks}", 0)) return null; // already imported

        var baseName = $"{slot}_{new DateTimeOffset(savedAt).ToUnixTimeMilliseconds()}";
        var savePath = Path.Combine(_libraryDir, baseName + ".save");
        File.WriteAllBytes(savePath, save.Bytes);

        string? thumbPath = null;
        if (save.Screenshot != null)
        {
            thumbPath = Path.Combine(_libraryDir, baseName + ".png");
            File.WriteAllBytes(thumbPath, save.Screenshot);
        }

        _logger?.LogInformation("Saved scene {Slot} copied to library", slot);
        return new FavoriteScene
        {
            GameId = _gameId,
            Slot = slot,
            Title = string.IsNullOrWhiteSpace(save.Title) ? null : save.Title,
            Label = save.Label,
            SaveFilePath = savePath,
            ThumbnailPath = thumbPath,
            SavedAtUtc = savedAt
        };
    }

    /// <summary>
    /// Only saves the player chose to make: save-screen slots ("1-3") and quick saves ("quick-1").
    /// Skips autosaves, Ren'Py internal saves ("_reload-1") and the slot we use for loading.
    /// </summary>
    private static bool IsPlayerSave(string slot)
        => !slot.StartsWith("auto-", StringComparison.OrdinalIgnoreCase)
           && !slot.StartsWith("_", StringComparison.Ordinal)
           && !slot.StartsWith("iv_", StringComparison.OrdinalIgnoreCase);

    private sealed record SaveData(
        byte[] Bytes,
        byte[]? Screenshot,
        string? Title,
        string? Label,
        DateTime? SavedAtUtc);

    /// <summary>A .save is a zip: "json" holds the save name and our stamp, "screenshot.png" the thumbnail.</summary>
    private static SaveData? ReadSave(string path)
    {
        for (var attempt = 1;; attempt++)
        {
            try
            {
                byte[] bytes;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                           FileShare.ReadWrite | FileShare.Delete))
                using (var ms = new MemoryStream())
                {
                    fs.CopyTo(ms);
                    bytes = ms.ToArray();
                }

                using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);

                string? title = null, label = null;
                DateTime? savedAt = null;
                var jsonEntry = zip.GetEntry("json");
                if (jsonEntry != null)
                {
                    using var s = jsonEntry.Open();
                    using var doc = JsonDocument.Parse(s);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("_save_name", out var n) && n.ValueKind == JsonValueKind.String)
                        title = n.GetString();
                    if (root.TryGetProperty("_iv_label", out var l) && l.ValueKind == JsonValueKind.String)
                        label = l.GetString();
                    if (root.TryGetProperty("_iv_time", out var t) && t.ValueKind == JsonValueKind.Number)
                        savedAt = DateTimeOffset.FromUnixTimeMilliseconds((long)(t.GetDouble() * 1000)).UtcDateTime;
                }

                byte[]? screenshot = null;
                var shot = zip.GetEntry("screenshot.png");
                if (shot != null)
                {
                    using var s = shot.Open();
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    screenshot = ms.ToArray();
                }

                return new SaveData(bytes, screenshot, title, label, savedAt);
            }
            catch (FileNotFoundException)
            {
                return null; // renamed or deleted before we got to it
            }
            catch (Exception ex) when (attempt < 5 && ex is IOException or InvalidDataException or JsonException)
            {
                Thread.Sleep(200); // still being written or locked
            }
        }
    }

    // ---------------------------------------------------------------- load

    /// <summary>Ask the running game to load a scene from the library. Works at the main menu too.</summary>
    public async Task LoadSceneAsync(FavoriteScene scene, CancellationToken ct = default)
    {
        if (!File.Exists(scene.SaveFilePath))
            throw new FileNotFoundException("The saved scene file is missing from the library.", scene.SaveFilePath);

        var result = await SendAsync(new Dictionary<string, object?>
        {
            ["op"] = "load",
            ["file"] = scene.SaveFilePath
        }, ct);

        if (!result.Ok)
            throw new InvalidOperationException(result.Error ?? "The visual novel could not load the saved scene.");
    }

    private sealed class BridgeResult
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("ok")] public bool Ok { get; set; }
        [JsonPropertyName("error")] public string? Error { get; set; }
    }

    private async Task<BridgeResult> SendAsync(Dictionary<string, object?> command, CancellationToken ct)
    {
        var id = Guid.NewGuid().ToString("N");
        command["id"] = id;

        // Atomic write so the game never reads a half-written command.
        var tmp = _cmdPath + ".tmp";
        await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(command), ct);
        File.Move(tmp, _cmdPath, overwrite: true);

        try
        {
            while (true)
            {
                var result = TryReadResult();
                if (result?.Id == id) return result;
                await Task.Delay(100, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Don't leave a stale command that fires the next time the game starts.
            try
            {
                File.Delete(_cmdPath);
            }
            catch (IOException)
            {
            }

            throw new TimeoutException("The visual novel did not respond. Is it running with Saved Scenes enabled?");
        }
    }

    private BridgeResult? TryReadResult()
    {
        try
        {
            return File.Exists(_resPath)
                ? JsonSerializer.Deserialize<BridgeResult>(File.ReadAllText(_resPath))
                : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null; // mid-write; the poll loop tries again
        }
    }

    /// <summary>
    /// Stops watching for new saves. Imports already in progress still finish and raise SceneSaved,
    /// so a save made just before quitting isn't lost.
    /// </summary>
    public void Dispose() => _savesWatcher.Dispose();
}