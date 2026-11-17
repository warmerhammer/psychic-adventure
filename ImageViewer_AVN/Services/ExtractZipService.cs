using System.IO;
using System.IO.Compression;
using System.Windows;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.Repos.LocalDB;
using ImageViewer_AVN.Services.ScrapingEngine;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Services;

public class ExtractZipService(ILogger<ExtractZipService> logger, GlobalContext global, ImportRepo importRepo)
{
    public async Task UnzipAsync(
        ImportIntent intent,
        CancellationToken ct = default)
    {
        try
        {
            if (intent.DownloadedFilePath is null)
                throw new NullReferenceException("DownloadedFilePath is null");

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

            var fileName = zip.Entries
                .Select(e => e.FullName.Split('/')[0])
                .FirstOrDefault(s => !string.IsNullOrEmpty(s));

            if (string.IsNullOrEmpty(fileName)) throw new Exception("File Name not found");

            var gameFolder = Path.Combine(outputFolder, fileName);

            intent.GameFolder = gameFolder;
            await importRepo.UpdateImportIntent(intent);
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ExtractZipService.cs > UnzipAsync() :: Exception : " + e.Message);
            logger.LogError(e, "ExtractZipService.cs > UnzipAsync()");
        }
    }
}