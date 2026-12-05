using System.Diagnostics;
using System.IO;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.GameProcess;

/// <summary>
/// Launches a game and tracks playtime. For Ren'Py games where the player allowed Saved Scenes,
/// every save they make with the game's own Save screen is copied into the Image Viewer library,
/// and those scenes can be loaded again from the app.
/// </summary>
public class VnProcessService(
    ILogger<VnProcessService> logger,
    VnTableRepo avnRepo,
    ISavedSceneRepo savedScenes,
    IUserPromptService prompts) : IDisposable
{
    private const string ConsentTitle = "Saved Scenes";
    private const string ConsentMessage = "Allow Image Viewer App to store Saved Scenes to your local library?";

    /// <summary>The hook ships with the app (Copy to Output Directory in the .csproj).</summary>
    private static readonly string HookSourcePath =
        Path.Combine(AppContext.BaseDirectory, "RenpyScripts", FavoritesBridge.HookFileName);

    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(60);

    public event EventHandler? VnExited;

    private Process? _process;
    private FavoritesBridge? _bridge;
    private VisualNovel? _currentGame;
    private Guid _currentGameId;
    private DateTime _startTime;

    public bool IsRunning => _process is { HasExited: false };

    /// <summary>The AVN id (= library entry id) of the visual novel running now; null when none is.</summary>
    public Guid? CurrentVnId => IsRunning ? _currentGameId : null;

    /// <summary>True when a game is running and the player allowed Saved Scenes for it.</summary>
    public bool SavedScenesEnabled => IsRunning && _bridge is not null;

    // ---------------------------------------------------------------- launch

    /// <param name="gameId">AVN id; a library entry's AVN row has the entry's id (see LibraryAvnSync).</param>
    /// <param name="executable">
    /// The program to run (the library's choice, saved in the sidecar), started in its own folder. Without one, the
    /// first .exe in the game folder is used, started in the game folder.
    /// </param>
    public async Task StartVn(Guid gameId, string? executable = null)
    {
        if (IsRunning)
            throw new InvalidOperationException("A visual novel is already running.");

        try
        {
            var game = await avnRepo.GetAvnById(gameId)
                       ?? throw new FileNotFoundException("Unable to retrieve AVN from AVN Table");

            var gameFolder = game.GameFolder;
            if (!Directory.Exists(gameFolder))
                throw new DirectoryNotFoundException($"Visual novel folder not found: {gameFolder}");

            var exe = executable ?? FindVnExecutable(gameFolder)
                      ?? throw new FileNotFoundException($"No executable found in {gameFolder}");
            if (!File.Exists(exe)) throw new FileNotFoundException("The program couldn't be found.", exe);

            // A chosen program may sit one level down (e.g. "<folder>/Game-1.0-pc/Game.exe"): the Ren'Py root and
            // the working directory are the program's own folder.
            var exeFolder = executable != null ? Path.GetDirectoryName(Path.GetFullPath(exe))! : gameFolder;

            _currentGame = game;
            _currentGameId = gameId;

            // Before launch, so the hook is in place when Ren'Py compiles scripts at startup
            // and the save watcher is running before the player can save.
            _bridge = await SetUpSavedScenesAsync(gameId, exeFolder);

            _process = LaunchProcess(exe, exeFolder);
            _startTime = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to start game {GameId}", gameId);
            CleanUp();
            throw;
        }
    }

    private Process LaunchProcess(string exe, string gameFolder)
    {
        // Don't redirect stdout/stderr: nothing reads those pipes, so once the game fills the
        // pipe buffer (Ren'Py logs heavily) its writes block and the game hangs.
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = gameFolder,
                UseShellExecute = false
            },
            EnableRaisingEvents = true
        };
        process.Exited += OnVnExited;

        if (!process.Start())
        {
            process.Exited -= OnVnExited;
            process.Dispose();
            throw new InvalidOperationException($"Failed to start {exe}");
        }

        logger.LogInformation("Started game {Exe} (pid {Pid})", exe, process.Id);
        return process;
    }

    /// <summary>
    /// Ren'Py distributions ship &lt;name&gt;.exe next to &lt;name&gt;.py (plus a legacy &lt;name&gt;-32.exe on
    /// older builds), so prefer the exe matching the launcher script over whatever sorts first.
    /// </summary>
    private static string? FindVnExecutable(string gameFolder)
    {
        var exes = Directory.GetFiles(gameFolder, "*.exe", SearchOption.TopDirectoryOnly)
            .Where(e => !Path.GetFileNameWithoutExtension(e).EndsWith("-32", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var launcherNames = Directory.GetFiles(gameFolder, "*.py", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileNameWithoutExtension)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return exes.FirstOrDefault(e => launcherNames.Contains(Path.GetFileNameWithoutExtension(e)))
               ?? exes.FirstOrDefault()
               ?? Directory.GetFiles(gameFolder, "*-32.exe", SearchOption.TopDirectoryOnly).FirstOrDefault();
    }

    // ---------------------------------------------------------------- saved scenes

    /// <summary>
    /// Returns a bridge if Saved Scenes is allowed for this game, otherwise null.
    /// The player is asked until they say yes; after that the installed hook is the record of consent.
    /// </summary>
    private async Task<FavoritesBridge?> SetUpSavedScenesAsync(Guid gameId, string gameFolder)
    {
        if (!IsRenpyGame(gameFolder))
            return null;

        if (!FavoritesBridge.IsHookInstalled(gameFolder))
        {
            var allowed = await prompts.ConfirmAsync(ConsentTitle, ConsentMessage);
            if (!allowed)
            {
                logger.LogInformation("Saved Scenes declined for {Folder}", gameFolder);
                return null;
            }
        }

        if (!File.Exists(HookSourcePath))
        {
            logger.LogWarning("Saved Scenes hook missing from app install: {Path}", HookSourcePath);
            return null;
        }

        try
        {
            // Re-copy every launch so games pick up the newest hook after an app update.
            FavoritesBridge.InstallHook(gameFolder, HookSourcePath);
            var bridge = new FavoritesBridge(gameId, gameFolder, SavedSceneLibrary.Root, logger);
            bridge.SceneSaved += OnSceneSaved;
            return bridge;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // e.g. game installed under Program Files. The game still launches, just without Saved Scenes.
            logger.LogWarning(ex, "Could not enable Saved Scenes for {Folder}", gameFolder);
            return null;
        }
    }

    private static bool IsRenpyGame(string gameFolder)
        => Directory.Exists(Path.Combine(gameFolder, "game"))
           && Directory.Exists(Path.Combine(gameFolder, "renpy"));

    /// <summary>The player saved in-game and the bridge copied it into the library: record it.</summary>
    private async void OnSceneSaved(FavoriteScene scene)
    {
        // async void is deliberate (event handler); every exception is caught so it can't crash the app.
        try
        {
            await savedScenes.AddAsync(scene);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to store saved scene {Slot}", scene.Slot);
        }
    }

    /// <summary>Jump to a saved scene, launching its game first if it isn't running.</summary>
    /// <param name="executable">The program to start when the game isn't running (see <see cref="StartVn"/>).</param>
    public async Task LoadSceneAsync(FavoriteScene scene, string? executable = null, CancellationToken ct = default)
    {
        if (!IsRunning)
            await StartVn(scene.GameId, executable);
        else if (scene.GameId != _currentGameId)
            throw new InvalidOperationException("Close the running visual novel before loading a scene from another one.");

        var bridge = _bridge
                     ?? throw new InvalidOperationException("Saved Scenes isn't enabled for this visual novel.");

        // Generous timeout: a cold launch has to get through Ren'Py startup before the hook answers.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(LoadTimeout);
        await bridge.LoadSceneAsync(scene, timeout.Token);
    }

    // ---------------------------------------------------------------- exit / cleanup

    private void OnVnExited(object? sender, EventArgs e)
    {
        var game = _currentGame;
        var playtime = DateTime.UtcNow - _startTime;

        CleanUp();

        if (game is not null)
        {
            game.Playtime += playtime;
            _ = SavePlaytimeAsync(game.Id, playtime, game.GameFolder);
        }

        VnExited?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Adds the session to the stored total (one UPDATE of Playtime and LastOpenedAtUtc), so nothing else in the row
    /// is rewritten from the copy read at launch.
    /// </summary>
    private async Task SavePlaytimeAsync(Guid gameId, TimeSpan session, string folder)
    {
        try
        {
            await avnRepo.AddPlaytimeAsync(gameId, session);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to save playtime for {Folder}", folder);
        }
    }

    private void CleanUp()
    {
        // Stay subscribed to SceneSaved: a save made just before quitting is still being
        // copied, and its handler only uses the repo, not the bridge.
        _bridge?.Dispose();
        _bridge = null;

        if (_process is not null)
        {
            _process.Exited -= OnVnExited;
            _process.Dispose();
            _process = null;
        }

        _currentGame = null;
    }

    /// <summary>Releases watchers and handles. Does not close the game.</summary>
    public void Dispose()
    {
        CleanUp();
        GC.SuppressFinalize(this);
    }
}