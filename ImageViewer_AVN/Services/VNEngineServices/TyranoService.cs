using System.IO;
using System.Text.RegularExpressions;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services.VNEngineServices;

public class TyranoService(
    ILogger<RenpyService> logger,
    ImportRepo importRepo,
    AvnTableRepo avnRepo
) : VnEngineService(logger)
{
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
            var dataDir = Directory.GetDirectories(gameFolder, "data", SearchOption.AllDirectories)
                .FirstOrDefault();
            if (dataDir == null) return;

            // Collect files from the relevant subfolders only
            var imageFolders = new[] { "bgimage", "fgimage", "image" };
            var scriptFolders = new[] { "scenario" };

            var allFiles = imageFolders
                .Concat(scriptFolders)
                .Select(sub => Path.Combine(dataDir, sub))
                .Where(Directory.Exists)
                .SelectMany(dir => Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories))
                .Where(f =>
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".ks";
                })
                .ToList();

            if (allFiles.Count == 0) return;

            Directory.CreateDirectory(outputFolder);

            for (var i = 0; i < allFiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();

                await CopyTyranoFileAsync(allFiles[i], dataDir, outputFolder, ct);
                progress?.Report((double)(i + 1) / allFiles.Count);
            }

            ii.Status = ImportStatus.Imported;
            ii.ExtractedFilesPath = outputFolder;
            ii.CoverThumbPath = FindCoverImage(outputFolder);
            ii.GameFolder = gameFolder;
            var (width, height) = ParseTyranoResolution(gameFolder) ?? (0, 0);
            ii.GameResolutionWidth = width;
            ii.GameResolutionHeight = height;
            ii.Engine = VNEngine.TyranoBuilder;
            await importRepo.UpdateImportIntent(ii);
            // await avnRepo.SaveNewAvnFromImportIntent(ii);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TyranoService.cs > ExtractTyranoFilesAsync() :: Exception");
        }
    }

    public override int CountDialogueLines(string gameFolder)
    {
        var dataDir = Directory.GetDirectories(gameFolder, "data", SearchOption.AllDirectories)
            .FirstOrDefault();

        if (dataDir is null) return 0;

        var scenarioDir = Path.Combine(dataDir, "scenario");
        if (!Directory.Exists(scenarioDir)) return 0;

        var ksFiles = Directory.EnumerateFiles(scenarioDir, "*.ks", SearchOption.AllDirectories);
        int count = 0;

        foreach (var file in ksFiles)
        {
            foreach (var line in File.ReadLines(file))
            {
                var trimmed = line.TrimStart();

                // Skip empty lines, comments, and tags
                if (string.IsNullOrWhiteSpace(trimmed)) continue;
                if (trimmed.StartsWith(';')) continue; // comment
                if (trimmed.StartsWith('[')) continue; // tag e.g. [bg storage="..."]
                if (trimmed.StartsWith('@')) continue; // inline tag e.g. @wait

                // What remains is narrative text or character dialogue
                count++;
            }
        }

        return count;
    }

    private static (int width, int height)? ParseTyranoResolution(string gameFolder)
    {
        // Primary: data/config.ks contains [tagname] style config
        // Look for: [screensize width=1280 height=720]
        var configKs = Path.Combine(gameFolder, "data", "config.ks");
        if (File.Exists(configKs))
        {
            var content = File.ReadAllText(configKs);
            var match = Regex.Match(content,
                @"\[screensize\s+width=(\d+)\s+height=(\d+)",
                RegexOptions.IgnoreCase);
            if (match.Success)
                return (int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value));
        }

        // Fallback: index.html sometimes embeds canvas size
        var indexHtml = Path.Combine(gameFolder, "index.html");
        if (File.Exists(indexHtml))
        {
            var content = File.ReadAllText(indexHtml);
            var match = Regex.Match(content,
                @"width['""\s]*[:=]['""\s]*(\d+).*?height['""\s]*[:=]['""\s]*(\d+)",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (match.Success)
                return (int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value));
        }

        return null;
    }

// Preserves subfolder structure under /data/ — e.g. bgimage/char1.png → outputFolder/bgimage/char1.png
    private static async Task CopyTyranoFileAsync(
        string sourceFile,
        string dataDir,
        string outputFolder,
        CancellationToken ct)
    {
        var relativePath = Path.GetRelativePath(dataDir, sourceFile);
        var destPath = Path.Combine(outputFolder, relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);

        await using var src = new FileStream(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
            useAsync: true);
        await using var dest = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096,
            useAsync: true);
        await src.CopyToAsync(dest, ct);
    }
}