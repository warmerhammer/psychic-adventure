using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.GameProcess;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.VNEngineServices;

public partial class RenpyService(
    ILogger<RenpyService> logger,
    ImportRepo importRepo,
    AvnTableRepo avnRepo,
    GameProcessService gameService) : VnEngineService(logger)
{
    private record ProcessResult(int ExitCode, string StdOut, string StdErr);

    // Match: define config.screen_width = 1280
    [GeneratedRegex(@"define\s+(?:config\.screen_width|gui\.game_width)\s*=\s*(\d+)")]
    private static partial Regex WidthRegex();

    [GeneratedRegex(@"define\s+(?:config\.screen_height|gui\.game_height)\s*=\s*(\d+)")]
    private static partial Regex HeightRegex();

    [GeneratedRegex(@"gui\.init\((\d+),\s*(\d+)\)")]
    private static partial Regex GuiInitRegex();

    // image NAME = "path"   /  image NAME = expression
    private static readonly Regex ImageDecl = new(
        @"^\s*image\s+(?<name>[A-Za-z0-9_][\w ]*?)\s*=\s*(?<rhs>.+?)\s*$",
        RegexOptions.Compiled);

    // scene [bg] NAME [with ...] [as ...] [behind ...] [at ...]
    private static readonly Regex SceneStmt = new(
        @"^\s*scene\b(?<spec>.*)$", RegexOptions.Compiled);

    private static readonly Regex ShowStmt = new(
        @"^\s*show\b(?<spec>.*)$", RegexOptions.Compiled);

    private static readonly Regex HideStmt = new(
        @"^\s*hide\b(?<spec>.*)$", RegexOptions.Compiled);

    private static readonly Regex LabelStmt = new(
        @"^\s*label\s+(?<name>\w+)\s*(\(.*\))?\s*:", RegexOptions.Compiled);

    // "what"                              -> narration
    // who "what"                          -> dialogue
    // who "what" (with attributes) ...    -> dialogue
    private static readonly Regex SayStmt = new(
        "^\\s*(?<who>[A-Za-z_]\\w*\\s+)?(?<q>[\"'])(?<what>.*?)(?<!\\\\)\\k<q>",
        RegexOptions.Compiled);

    // Modifiers that can trail a scene/show spec; image name is everything before these.
    private static readonly string[] SpecStoppers =
        { " with ", " at ", " as ", " behind ", " onlayer ", " zorder ", " " + "with" };


    [GeneratedRegex(@"^\w+ """)]
    private static partial Regex MyRegex();

    public async Task LaunchGame(Guid gameId)
    {
        try
        {
            await gameService.StartGame(gameId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "RenpyService.cs > LaunchGame() :: Exception");
            await Console.Error.WriteAsync($"RenpyService.cs > LaunchGame() :: {ex.Message}");
        }
    }

    public async Task LoadSceneAsync(FavoriteScene scene)
    {
        try
        {
            await gameService.LoadSceneAsync(scene);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "RenpyService.cs > LoadSceneAsync() :: Exception");
            await Console.Error.WriteAsync($"RenpyService.cs > LoadSceneAsync() :: {ex.Message}");
        }
    }

    public async Task EnsureUnrpaInstalledAsync()
    {
        try
        {
            var result = await RunProcessAsync("pip", "show unrpa");
            if (!result.StdOut.Contains("unrpa"))
                await RunProcessAsync("pip", "install unrpa");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "RenpyService.cs > EnsureUnrpaInstalledAsync() :: Exception");
            throw new InvalidOperationException("Python/pip not found. Please install Python.");
        }
    }

    public override async Task ExtractFilesAsync(
        ImportIntent ii,
        string gameFolder,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var outputFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImageViewer_AVN",
            "ExtractedGames",
            ii.AvnId.ToString()
        );

        try
        {
            var gameDir = Path.Combine(gameFolder, "game");
            var rpaFiles = Directory.GetFiles(gameDir, "*.rpa", SearchOption.AllDirectories);

            switch (rpaFiles.Length)
            {
                case > 0:
                {
                    for (var i = 0; i < rpaFiles.Length; i++)
                    {
                        ct.ThrowIfCancellationRequested();

                        await ExtractSingleRpaAsync(rpaFiles[i], outputFolder, ct);
                        ii.ExtractProgress?.Report((double)(i + 1) / rpaFiles.Length);
                    }

                    break;
                }
                case 0:
                {
                    // No archives — assets are already loose
                    var hasLooseAssets = Directory.GetFiles(gameDir, "*", SearchOption.AllDirectories)
                        .Any(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                                  || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                                  || f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase));

                    if (!hasLooseAssets)
                        throw new FileNotFoundException("No RPA archives or loose image assets found.");

                    await CopyLooseFilesAsync(gameDir, outputFolder, ii, ct);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("RenpyService.cs > ExtractRpaFilesAsync() :: " + ex.Message);
            logger.LogError(ex, "RenpyService.cs > ExtractRpaFilesAsync()");
        }
    }

    public override async Task ExtractGameAsync(
        ImportIntent ii,
        CancellationToken ct = default)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "rpa_" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, true);

        try
        {
            var gameFolder = ii.GameFolder;
            if (gameFolder == null) throw new ArgumentNullException(nameof(gameFolder));

            ii.StatusLabel = "Saving...";
            ii.ExtractedFilesPath = gameFolder;
            ii.CoverThumbPath = await FindRenpyCoverAsync(gameFolder, tempDir ?? "", ii.AvnId, ct);
            var (width, height) = ParseGameResolution(gameFolder) ?? (0, 0);
            ii.GameResolutionWidth = width;
            ii.GameResolutionHeight = height;
            ii.TotalPages = CountDialogueLines(gameFolder);
            ii.TotalBytesReceived = GetTotalSize(gameFolder);
            ii.PagesReceived = CountDialogueLines(gameFolder);

            var isSaveSuccessful = await avnRepo.SaveNewAvnFromImportIntent(ii); // save new AVN
            if (!isSaveSuccessful) return;

            ii.Status = ImportStatus.Imported;
            await importRepo.UpdateImportIntent(ii); // update Import Intent
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("RenpyService.cs > ExtractRpaFilesAsync() :: " + ex.Message);
            logger.LogError(ex, "RenpyService.cs > ExtractRpaFilesAsync()");
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                /* best-effort cleanup */
            }
        }
    }

    /// <summary>
    /// Always returns a cover: a well-named loose image, else the best image packed in the .rpa
    /// archives, else any loose image, else a generated title card.
    /// </summary>
    private async Task<string> FindRenpyCoverAsync(
        string gameFolder,
        string extractionFolder,
        Guid avnId,
        CancellationToken ct)
    {
        var gameDir = Path.Combine(gameFolder, "game");
        var coverFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImageViewer_AVN",
            "Covers",
            avnId.ToString()
        );

        var cover = FindCoverImage([gameDir, extractionFolder], namedOnly: true);
        var title = Path.GetFileName(gameFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return CreatePlaceholderCover(title, cover, coverFolder);
    }


    private static async Task CopyLooseFilesAsync(
        string sourceFolder,
        string outputFolder,
        ImportIntent ii,
        CancellationToken ct = default)
    {
        var allFiles = Directory.GetFiles(sourceFolder, "*", SearchOption.AllDirectories);

        for (var i = 0; i < allFiles.Length; i++)
        {
            ct.ThrowIfCancellationRequested();

            var sourcePath = allFiles[i];
            var relativePath = Path.GetRelativePath(sourceFolder, sourcePath);
            var destPath = Path.Combine(outputFolder, relativePath);

            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            await Task.Run(() => File.Copy(sourcePath, destPath, overwrite: true), ct);

            ii.ExtractProgress?.Report((double)(i + 1) / allFiles.Length);
        }
    }

    public override int CountDialogueLines(string gameFolder)
    {
        var rpyFiles = Directory.EnumerateFiles(gameFolder, "*.rpy", SearchOption.AllDirectories);
        var count = 0;

        foreach (var file in rpyFiles)
        {
            foreach (var line in File.ReadLines(file))
            {
                var trimmed = line.TrimStart();
                // Count lines that are dialogue (quoted strings or 'say' statements)
                if (trimmed.StartsWith('"') ||
                    trimmed.StartsWith("'") ||
                    MyRegex().IsMatch(trimmed)) // character say
                    count++;
            }
        }

        return count;
    }

    public (int Width, int Height)? ParseGameResolution(string gameFolder)
    {
        try
        {
            var candidates = new[]
            {
                Path.Combine(gameFolder, "game", "options.rpy"),
                Path.Combine(gameFolder, "game", "gui.rpy"),
            };

            var width = 0;
            var height = 0;

            foreach (var file in candidates.Where(File.Exists))
            {
                foreach (var line in File.ReadLines(file))
                {
                    var trimmed = line.Trim();

                    // Match: example 'gui.init(1920, 1080)'
                    var initMatch = GuiInitRegex().Match(trimmed);
                    if (initMatch.Success)
                    {
                        width = int.Parse(initMatch.Groups[1].Value);
                        height = int.Parse(initMatch.Groups[2].Value);
                        return (width, height); // this is definitive, return immediately
                    }

                    // Fallback: define config.screen_width = 1920
                    var widthMatch = WidthRegex().Match(trimmed);
                    if (widthMatch.Success)
                        width = int.Parse(widthMatch.Groups[1].Value);

                    var heightMatch = HeightRegex().Match(trimmed);
                    if (heightMatch.Success)
                        height = int.Parse(heightMatch.Groups[1].Value);
                }

                if (width > 0 && height > 0)
                    return (width, height);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"{nameof(RenpyService)}.cs > ParseGameResolution()" + ex.Message);
            logger.LogError($"{nameof(RenpyService)}.cs > ParseGameResolution()" + ex.Message);
        }

        return null;
    }

    private static async Task ExtractSingleRpaAsync(string rpaPath, string outputFolder, CancellationToken ct)
    {
        Directory.CreateDirectory(outputFolder);

        var result = await RunProcessAsync(
            "python",
            $"-m unrpa -mp \"{outputFolder}\" \"{rpaPath}\"",
            ct);

        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                $"unrpa failed on {Path.GetFileName(rpaPath)}: {result.StdErr}");
    }


    /// <summary>
    /// Parse a whole game folder (recursively) into pages.
    /// </summary>
    /// <summary>
    /// Scan every .rpy in the folder and build a map of declared image names to file paths.
    /// e.g. image bg room = "images/bg_room.png"  ->  { "bg room": "images/bg_room.png" }
    /// Used as a fallback when the runtime hook can't resolve a displayable tag to a file.
    /// </summary>
    public static Dictionary<string, string> BuildImageMap(string gameFolder)
    {
        var imageMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var rpyFiles = Directory
            .EnumerateFiles(gameFolder, "*.rpy", SearchOption.AllDirectories);

        foreach (var file in rpyFiles)
        {
            foreach (var raw in File.ReadLines(file))
            {
                var line = StripComment(raw);
                var m = ImageDecl.Match(line);
                if (!m.Success) continue;

                var name = NormalizeName(m.Groups["name"].Value);
                var path = ExtractFirstString(m.Groups["rhs"].Value);
                if (path != null)
                    imageMap[name] = path;
            }
        }

        return imageMap;
    }

    //
    // public async Task<List<RenpyPage>> ParseRenpyRpycScriptAsync(string[] scriptFiles)
    // {
    //     var pages = new List<RenpyPage>();
    //     var pythonScriptPath = Path.Combine(AppContext.BaseDirectory, "PythonScripts", "parse_rpyc.py");
    //
    //     foreach (var scriptPath in scriptFiles)
    //     {
    //         var output = await RunPythonAsync(pythonScriptPath, scriptPath);
    //         var newPages = JsonSerializer.Deserialize<List<RenpyPage>>(output) ?? [];
    //         pages.AddRange(newPages);
    //     }
    //
    //     return pages;
    // }

    private static string StripComment(string line)
    {
        // naive: cut at first unquoted '#'. Good enough for scene/show/image lines.
        bool inStr = false;
        char q = '"';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inStr)
            {
                if (c == q && line[i - 1] != '\\') inStr = false;
            }
            else if (c == '"' || c == '\'')
            {
                inStr = true;
                q = c;
            }
            else if (c == '#') return line.Substring(0, i);
        }

        return line;
    }

    // Image name = all tokens before the first modifier keyword.
    private static string ParseImageSpec(string spec)
    {
        spec = spec.Trim();
        if (spec.Length == 0) return null;

        int cut = spec.Length;
        foreach (var stop in new[] { " with ", " at ", " as ", " behind ", " onlayer ", " zorder " })
        {
            int idx = spec.IndexOf(stop, StringComparison.Ordinal);
            if (idx >= 0 && idx < cut) cut = idx;
        }

        var name = spec.Substring(0, cut).Trim();

        // strip a leading "expression" form: show expression "x.png"
        if (name.StartsWith("expression ", StringComparison.Ordinal))
        {
            var s = ExtractFirstString(name);
            return s ?? name;
        }

        return NormalizeName(name);
    }

    private static string FirstTag(string fullName)
        => fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? fullName;

    private static string NormalizeName(string name)
        => Regex.Replace(name.Trim(), @"\s+", " ");

    private static string ExtractFirstString(string s)
    {
        var m = Regex.Match(s, "\"'[\"']");
        return m.Success ? m.Groups["v"].Value : null;
    }

    private static string Unescape(string s)
        => s.Replace("\\\"", "\"").Replace("\\'", "'").Replace("\\n", "\n");

    // Distinguish a Say line from things like  who.attr  or  $ python.
    private static bool LooksLikeSay(string line)
    {
        var t = line.TrimStart();
        if (t.StartsWith("$") || t.StartsWith("#")) return false;
        // Reject keyword-led lines that also start with a quote-less word we know isn't a speaker.
        foreach (var kw in new[]
                 {
                     "if ", "elif ", "else", "while ", "for ", "return", "jump ", "call ", "menu", "python", "init",
                     "define ", "default ", "image ", "screen ", "transform "
                 })
            if (t.StartsWith(kw, StringComparison.Ordinal))
                return false;
        return true;
    }

    // Resolve an image name to a path: declared map first, then implicit images/<name>.png
    private static string Resolve(string name, Dictionary<string, string> imageMap)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (imageMap.TryGetValue(name, out var p)) return p;

        // implicit-image rule: "bg room" -> images/bg room.png  (also try underscores)
        var candidates = new[]
        {
            $"images/{name}.png",
            $"images/{name.Replace(' ', '_')}.png",
            $"images/{name}.jpg",
            $"images/{name.Replace(' ', '_')}.jpg",
            $"images/{name}.webp",
        };
        // We can't stat the archive here, so return the most likely convention.
        return candidates[0];
    }

    private async Task<string> RunPythonAsync(string pythonScriptPath, string renpyScriptPath)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "python", // or "python" on Windows
                Arguments = $"\"{pythonScriptPath}\" \"{renpyScriptPath}\"", // -c means "run this string as a script"
                RedirectStandardOutput = true, // capture print() output
                RedirectStandardError = true, // capture any errors
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi)!;
            var output = await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
                throw new Exception($"Python error: {error}");

            return output.Trim();
        }
        catch (Exception e)
        {
            logger.LogError(e, "RenpyService.cs > RynPythonAsync()");
            await Console.Error.WriteLineAsync("RenpyService.cs > RynPythonAsync() ::: " + e.Message);
            return "";
        }
    }

    private static async Task<ProcessResult> RunProcessAsync(
        string exe,
        string args,
        CancellationToken ct = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        process.Start();

        var stdOut = await process.StandardOutput.ReadToEndAsync(ct);
        var stdErr = await process.StandardError.ReadToEndAsync(ct);

        await process.WaitForExitAsync(ct);

        return new ProcessResult(process.ExitCode, stdOut, stdErr);
    }
}