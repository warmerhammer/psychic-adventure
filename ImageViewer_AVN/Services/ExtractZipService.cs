using System.IO;
using System.IO.Compression;
using System.Windows;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.Repos.DataLayer;
using ImageViewer_AVN.Services.ScrapingEngine;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services;

public class ExtractZipService(ILogger<ExtractZipService> logger, GlobalContext global)
{
    public async Task<string> ExtractAsync(
        ImportIntent intent,
        CancellationToken ct = default)
    {
        try
        {
            if (intent.DownloadedFilePath is null) return string.Empty;

            var zipPath = Path.GetFullPath(intent.DownloadedFilePath);
            using var zip = ZipFile.OpenRead(zipPath);
            var total = zip.Entries.Count;
            var outputFolder = global.GetSetting(SettingsIv.DefaultDownloadDirectory);
            var done = 0;


            foreach (var entry in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();

                var destPath = Path.GetFullPath(Path.Combine(outputFolder, entry.FullName));

                // Zip slip protection
                if (!destPath.StartsWith(Path.GetFullPath(outputFolder) + Path.DirectorySeparatorChar))
                    throw new InvalidOperationException($"Unsafe path: {entry.FullName}");

                if (string.IsNullOrEmpty(entry.Name))
                    Directory.CreateDirectory(destPath); // directory entry
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                    await Task.Run(() => entry.ExtractToFile(destPath, overwrite: true), ct);
                }

                intent.ExtractProgress?.Report((double)++done / total);
            }

            var gameFolder = zip.Entries
                .Select(e => e.FullName.Split('/')[0])
                .FirstOrDefault(s => !string.IsNullOrEmpty(s));

            return gameFolder ?? string.Empty;
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("RenpyService.cs > ExtractRpaFilesAsync() :: Exception : " + e.Message);
            logger.LogError(e, "RenpyService.cs > ExtractRpaFilesAsync()");
            return string.Empty;
        }
    }
}