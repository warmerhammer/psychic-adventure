using System.IO;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Browser;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Repos.LocalDB;

public class ImportRepo(IDbConnectionFactory factory, ILogger<ImportRepo> logger)
{
    public readonly Dictionary<Guid, ImportIntent> ByIntentId = new();

    private static bool LooksLikeTorrent(string path)
        => string.Equals(Path.GetExtension(path), ".torrent", StringComparison.OrdinalIgnoreCase);

    public async void AddImportIntent(ImportIntent intent)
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
                _ => FileTypes.Directory
            };

            await SaveImportIntent(intent);
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ImportRepo.cs > AddImportIntent.cs :: " + e.Message);
        }
    }

    public async Task<List<ImportIntent>> GetAllImportsByCreatedDate()
    {
        var newImports = new List<ImportIntent>();
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = "SELECT * FROM ImportIntents ORDER BY CreatedAtUtc DESC";

        try
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var newIntent = MapRow(reader);
                if (ByIntentId.ContainsKey(newIntent.IntentId)) continue;
                ByIntentId.TryAdd(newIntent.IntentId, newIntent);
                newImports.Add(newIntent);
            }

            return newImports;
        }
        catch (Exception e)
        {
            logger.LogError(e,
                ":: \nDownloadManager_claude.xaml.cs > GetAllImportsByCreatedDate() ::");
        }

        return newImports;
    }

    public async Task UpdateImportIntent(ImportIntent intent)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          UPDATE ImportIntents 
                          SET Status =  @Status,
                              UpdatedAtUtc = @UpdatedAtUtc,
                              TotalPages = @TotalPages,
                              PagesReceived = @PagesReceived,
                              TotalBytes = @TotalBytes,
                              TotalBytesReceived = @TotalBytesReceived,
                              FailureReason = @FailureReason,
                              GameFolder = @GameFolder
                          WHERE IntentId = @IntentId; 
                          """;

        var now = DateTime.UtcNow.ToString("o");
        cmd.Parameters.AddWithValue("@IntentId", intent.IntentId);
        cmd.Parameters.AddWithValue("@Status", (int)intent.Status);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", now);
        cmd.Parameters.AddWithValue("@TotalPages", intent.TotalPages);
        cmd.Parameters.AddWithValue("@PagesReceived", intent.PagesReceived);
        cmd.Parameters.AddWithValue("@FailureReason", (object?)intent.FailureReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@TotalBytes", intent.TotalBytes);
        cmd.Parameters.AddWithValue("@TotalBytesReceived", intent.TotalBytesReceived);
        cmd.Parameters.AddWithValue("@GameFolder", intent.GameFolder);
        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ImportRepo.cs > UpdateImportIntent() :: " + e.Message);
        }
    }

    public async Task UpdateImportIntentsOnExit()
    {
        var activeImports = ByIntentId.Values.Where(ii => ii.Status == ImportStatus.Importing).ToList();
        foreach (var import in activeImports)
        {
            import.Status = ImportStatus.PendingImport;
            await UpdateImportIntent(import);
        }
    }

    private async Task SaveImportIntent(ImportIntent intent)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO ImportIntents (
                              IntentId, AVNId, FileName, SourceUrl, FileType, Status,
                              TotalPages, PagesReceived, TotalBytes, TotalBytesReceived, CreatedAtUtc, UpdatedAtUtc, DownloadedFilePath, FailureReason, GameFolder
                          ) VALUES (
                              @IntentId, @AvnId, @FileName, @SourceUrl, @FileType, @Status,
                                @TotalPages, @PagesReceived, @TotalBytes, @TotalBytesReceived, @CreatedAtUtc, @UpdatedAtUtc,@DownloadedFilePath, @FailureReason, @GameFolder
                          )
                          """;

        var now = DateTime.UtcNow.ToString("o");
        cmd.Parameters.AddWithValue("@IntentId", intent.IntentId);
        cmd.Parameters.AddWithValue("@AvnId", intent.AvnId);
        cmd.Parameters.AddWithValue("@FileName", intent.FileName);
        cmd.Parameters.AddWithValue("@SourceUrl", intent.SourceUrl);
        cmd.Parameters.AddWithValue("@FileType", (int)intent.FileType);
        cmd.Parameters.AddWithValue("@Status", (int)intent.Status);
        cmd.Parameters.AddWithValue("@TotalPages", intent.TotalPages);
        cmd.Parameters.AddWithValue("@PagesReceived", intent.PagesReceived);
        cmd.Parameters.AddWithValue("@TotalBytes", intent.TotalBytes);
        cmd.Parameters.AddWithValue("@TotalBytesReceived", intent.TotalBytesReceived);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", now);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", now);
        cmd.Parameters.AddWithValue("@TargetOriginalFolder", intent.TargetOriginalFolder);
        cmd.Parameters.AddWithValue("@DownloadedFilePath", (object?)intent.DownloadedFilePath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@FailureReason", (object?)intent.FailureReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@GameFolder", intent.GameFolder);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            logger.LogError(e, $"{nameof(ImportRepo)} > SaveImportIntent()");
            await Console.Error.WriteLineAsync("ImportRepo.cs > SaveImportIntent() :: " + e.Message);
        }
    }

    public static bool IsTorrent(string path)
    {
        return (LooksLikeTorrent(path));
    }

    public async Task DeleteImportIntent(ImportIntent intent)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = "DELETE FROM ImportIntents WHERE IntentId = @IntentId;";
        cmd.Parameters.AddWithValue("@IntentId", intent.IntentId);

        try
        {
            cmd.ExecuteNonQuery();
            ByIntentId.Remove(intent.IntentId);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("ImportRepo.cs > DeleteImportIntent() :: " + ex.Message);
        }
    }

    private static ImportIntent MapRow(SqliteDataReader r) => new()
    {
        IntentId = Guid.Parse(r.GetString(r.GetOrdinal("IntentId"))),
        AvnId = Guid.Parse(r.GetString(r.GetOrdinal("AVNId"))),
        FileName = r.GetString(r.GetOrdinal("FileName")),
        SourceUrl = r.GetString(r.GetOrdinal("SourceUrl")),
        FileType = (FileTypes)r.GetInt32(r.GetOrdinal("FileType")),
        Status = (ImportStatus)r.GetInt32(r.GetOrdinal("Status")) == ImportStatus.DownloadCompleted
            ? ImportStatus.PendingImport
            : (ImportStatus)r.GetInt32(r.GetOrdinal("Status")),
        TotalPages = r.GetInt32(r.GetOrdinal("TotalPages")),
        PagesReceived = r.GetInt32(r.GetOrdinal("PagesReceived")),
        TotalBytes = r.GetInt64(r.GetOrdinal("TotalBytes")),
        TotalBytesReceived = r.GetInt64(r.GetOrdinal("TotalBytesReceived")),
        CreatedAtUtc = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAtUtc"))),
        UpdatedAtUtc = DateTime.Parse(r.GetString(r.GetOrdinal("UpdatedAtUtc"))),
        DownloadedFilePath = r.IsDBNull(r.GetOrdinal("DownloadedFilePath"))
            ? null
            : r.GetString(r.GetOrdinal("DownloadedFilePath")),
        GameFolder = r.IsDBNull(r.GetOrdinal("GameFolder"))
            ? null
            : r.GetString(r.GetOrdinal("GameFolder")),
        FailureReason = r.IsDBNull(r.GetOrdinal("FailureReason"))
            ? null
            : r.GetString(r.GetOrdinal("FailureReason")),
    };
}