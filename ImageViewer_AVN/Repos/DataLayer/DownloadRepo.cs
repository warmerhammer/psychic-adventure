using System.IO;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.DownloadManager;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Repos.DataLayer;

public class DownloadRepo(IDbConnectionFactory factory, ILogger<ImportRepo> logger)
{
    public async void AddDownloadIntent(DownloadIntent intent)
    {
        try
        {
            var ext = Path.GetExtension(intent.FileName) ?? string.Empty;
            intent.FileType = ext switch
            {
                ".torrent" => FileTypes.Torrent,
                ".pdf" => FileTypes.Pdf,
                ".zip" => FileTypes.Zip,
                ".cbz" => FileTypes.Cbz,
                _ => FileTypes.Unknown
            };

            await SaveDownloadIntent(intent);
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ImportRepo.cs > AddImportIntent.cs :: " + e.Message);
        }
    }

    private async Task SaveDownloadIntent(DownloadIntent intent)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO DownloadIntents (
                              IntentId, FileName, SourceUrl, FileType, Status, TotalBytesReceived, CreatedAtUtc, UpdatedAtUtc, DownloadedFilePath, FailureReason
                          ) VALUES (
                              @IntentId, @FileName, @SourceUrl, @FileType, @Status,
                                @TotalBytesReceived, @CreatedAtUtc, @UpdatedAtUtc, @DownloadedFilePath, @FailureReason
                          )
                          """;

        var now = DateTime.UtcNow.ToString("o");
        var fileType = intent.FileType is null ? 0 : (int)intent.FileType;
        cmd.Parameters.AddWithValue("@IntentId", intent.IntentId);
        cmd.Parameters.AddWithValue("@FileName", intent.FileName);
        cmd.Parameters.AddWithValue("@SourceUrl", intent.SourceUrl);
        cmd.Parameters.AddWithValue("@FileType", fileType);
        cmd.Parameters.AddWithValue("@Status", (int)intent.DownloadStatus);
        cmd.Parameters.AddWithValue("@TotalBytesReceived", intent.BytesReceived);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", now);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", now);
        cmd.Parameters.AddWithValue("@DownloadedFilePath", (object?)intent.ResultFilePath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@FailureReason", (object?)intent.ErrorMessage ?? DBNull.Value);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("DownloadRepo.cs > SaveDownloadIntent() :: " + e.Message);
        }
    }
}