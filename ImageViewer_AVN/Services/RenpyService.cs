using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.Repos.DataLayer;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services;

public partial class RenpyService(ILogger<RenpyService> logger, ImportRepo importRepo, AvnTableRepo avnRepo)
{
    private record ProcessResult(int ExitCode, string StdOut, string StdErr);

    // Match: define config.screen_width = 1280
    [GeneratedRegex(@"define\s+(?:config\.screen_width|gui\.game_width)\s*=\s*(\d+)")]
    private static partial Regex WidthRegex();

    [GeneratedRegex(@"define\s+(?:config\.screen_height|gui\.game_height)\s*=\s*(\d+)")]
    private static partial Regex HeightRegex();

    [GeneratedRegex(@"gui\.init\((\d+),\s*(\d+)\)")]
    private static partial Regex GuiInitRegex();

    public Process? LaunchGame(string gameFolder)
    {
        try
        {
            // Find the executable
            var exe = Directory.GetFiles(gameFolder, "*.exe", SearchOption.TopDirectoryOnly)
                          .FirstOrDefault()
                      ?? Directory.GetFiles(gameFolder, "*.sh", SearchOption.TopDirectoryOnly)
                          .FirstOrDefault();

            if (exe is null) throw new FileNotFoundException("No game executable found");

            var process = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = gameFolder,
                UseShellExecute = true
            });

            return process;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "RenpyService.cs > LaunchGame() :: Exception");
            Console.Error.WriteAsync($"RenpyService.cs > LaunchGame() :: {ex.Message}");
            return null;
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


    public async Task ExtractRpaFilesAsync(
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
            var rpaFiles = Directory.GetFiles(gameFolder, "*.rpa", SearchOption.AllDirectories);

            if (rpaFiles.Length == 0) return;

            for (var i = 0; i < rpaFiles.Length; i++)
            {
                ct.ThrowIfCancellationRequested();

                await ExtractSingleRpaAsync(rpaFiles[i], outputFolder, ct);
                progress?.Report((double)(i + 1) / rpaFiles.Length);
            }

            ii.Status = ImportStatus.Imported;
            ii.ExtractedFilesPath = outputFolder;
            ii.CoverThumbPath = FindCoverImage(outputFolder);
            var (width, height) = ParseGameResolution(gameFolder) ?? (0, 0);
            ii.GameResolutionWidth = width;
            ii.GameResolutionHeight = height;
            await importRepo.UpdateImportIntent(ii); // update Import Intent
            await avnRepo.SaveNewAvnFromImportIntent(ii); // save new AVN
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "RenpyService.cs > ExtractRpaFilesAsync() :: Exception");
        }
    }

    public long GetTotalSize(string gameFolder)
    {
        try
        {
            return Directory.EnumerateFiles(gameFolder, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "RenpyService.cs > GetTotalSize() ::");
            return 0L;
        }
    }

    public int CountDialogueLines(string gameFolder)
    {
        var rpyFiles = Directory.EnumerateFiles(gameFolder, "*.rpy", SearchOption.AllDirectories);
        int count = 0;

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

    public string? FindCoverImage(string extractedFolder)
    {
        // Priority order — best cover candidates first
        var candidates = new[]
        {
            Path.Combine(extractedFolder, "gui", "title.webp"),
            Path.Combine(extractedFolder, "gui", "window_icon.png"),
            Path.Combine(extractedFolder, "gui", "main_menu.png"),
            Path.Combine(extractedFolder, "gui", "main_menu.jpg"),
            Path.Combine(extractedFolder, "game", "images", "bg", "main_menu.png"),
        };

        // Try exact known paths first
        var exactMatch = candidates.FirstOrDefault(File.Exists);
        if (exactMatch is not null) return exactMatch;

        // Fall back to searching for likely cover images by name
        var keywords = new[] { "main_menu", "cover", "splash", "title" };

        return Directory
            .EnumerateFiles(extractedFolder, "*.png", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(extractedFolder, "*.jpg", SearchOption.AllDirectories))
            .FirstOrDefault(f => keywords.Any(k =>
                Path.GetFileNameWithoutExtension(f)
                    .Contains(k, StringComparison.OrdinalIgnoreCase)));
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

    [GeneratedRegex(@"^\w+ """)]
    private static partial Regex MyRegex();
}