using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Browser;
using ImageViewer_AVN.DataModels.DownloadManager;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.View;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Repos.LocalDB;

public class VnTableRepo(IDbConnectionFactory factory)
{
    private readonly IDictionary<Guid, CoverThumb> ByBookId =
        new Dictionary<Guid, CoverThumb>();

    private static ILogger<VnTableRepo> Logger => App.ServiceProvider!.GetRequiredService<ILogger<VnTableRepo>>();

    public async Task SaveNewAvn(VisualNovel book)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO AVN (
                              AVNId, DisplayTitle, OriginalTitle, SourceUrl, GameFolder, ExtractedFilesPath, 
                                              CoverThumbnailPath, PageCount, GameResolutionWidth, GameResolutionHeight, AddedAtUtc, 
                                              UpdatedAtUtc, IsFavorite
                          ) VALUES (
                             @AvnId, @DisplayTitle, @OriginalTitle, @SourceUrl, @GameFolder, @ExtractedFilesPath,
                                    @CoverThumbnailPath, @PageCount, @GameResolutionWidht, @GameResolutionHeight, 
                                    @AddedAtUtc, @UpdatedAtUtc, @IsFavorite
                          )
                          """;
        var now = DateTime.UtcNow.ToString("o");
        cmd.Parameters.AddWithValue("@AvnId", book.Id);
        cmd.Parameters.AddWithValue("@DisplayTitle", book?.Title);
        cmd.Parameters.AddWithValue("@OriginalTitle", book?.Title ?? "");
        cmd.Parameters.AddWithValue("@SourceUrl", book?.SourceUrl);
        cmd.Parameters.AddWithValue("@GameFolder", book?.FilePath);
        cmd.Parameters.AddWithValue("@ExtractedFilesPath", book?.FilePath);
        cmd.Parameters.AddWithValue("@CoverThumbnailPath", book?.CoverThumbnailPath);
        cmd.Parameters.AddWithValue("@PageCount", book?.TotalPages);
        cmd.Parameters.AddWithValue("@GameResolutionWidth", book?.GameResolutionWidth);
        cmd.Parameters.AddWithValue("@GameResolutionHeight", book?.GameResolutionHeight);
        cmd.Parameters.AddWithValue("@AddedAtUtc", now);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", now);
        cmd.Parameters.AddWithValue("@IsFavorite", book?.IsFavorite);
        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ComicsTableRepo.cs > SaveNewComic() :: " + e.Message);
        }
    }


    public async Task<bool> SaveNewAvnFromImportIntent(ImportIntent ii)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();


        cmd.CommandText = """
                          INSERT INTO AVN (
                              AVNId, DisplayTitle, OriginalTitle, SourceUrl, GameFolder, 
                                              CoverThumbnailPath, ExtractedFilesPath, PageCount, GameResolutionWidth, GameResolutionHeight, AddedAtUtc, 
                                              UpdatedAtUtc, IsFavorite, Playtime
                          ) VALUES (
                             @AVNId, @DisplayTitle, @OriginalTitle, @SourceUrl, @GameFolder,
                                    @CoverThumbnailPath, @ExtractedFilesPath, @PageCount, @GameResolutionWidth, @GameResolutionHeight, 
                                    @AddedAtUtc, @UpdatedAtUtc, @IsFavorite, @Playtime
                          )
                          """;
        var now = DateTime.UtcNow.ToString("o");
        cmd.Parameters.AddWithValue("@AVNId", ii.AvnId);
        cmd.Parameters.AddWithValue("@DisplayTitle", ii.FileName);
        cmd.Parameters.AddWithValue("@OriginalTitle", ii.FileName);
        cmd.Parameters.AddWithValue("@SourceUrl", ii.SourceUrl);
        cmd.Parameters.AddWithValue("@GameFolder", ii.GameFolder);
        cmd.Parameters.AddWithValue("@CoverThumbnailPath", ii.CoverThumbPath);
        cmd.Parameters.AddWithValue("@ExtractedFilesPath", ii.ExtractedFilesPath);
        cmd.Parameters.AddWithValue("@PageCount", ii.TotalPages);
        cmd.Parameters.AddWithValue("@GameResolutionWidth", ii.GameResolutionWidth);
        cmd.Parameters.AddWithValue("@GameResolutionHeight", ii.GameResolutionHeight);
        cmd.Parameters.AddWithValue("@AddedAtUtc", now);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", now);
        cmd.Parameters.AddWithValue("@IsFavorite", 0);
        cmd.Parameters.AddWithValue("@Playtime", 0);
        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("VnTableRepo.cs > SaveNewAvnFromImportIntent() :: " + e.Message);
            return false;
        }

        return true;
    }

    /// <summary>Updates an existing AVN row. Returns false if no row has that AVNId.</summary>
    public async Task<bool> UpdateAvn(VisualNovel ivb)
    {
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          UPDATE AVN SET
                              DisplayTitle         = @DisplayTitle,
                              SourceUrl            = @SourceUrl,
                              GameFolder           = @GameFolder,
                              CoverThumbnailPath   = @CoverThumbnailPath,
                              ExtractedFilesPath   = @ExtractedFilesPath,
                              PageCount            = @PageCount,
                              GameResolutionWidth  = @GameResolutionWidth,
                              GameResolutionHeight = @GameResolutionHeight,
                              UpdatedAtUtc         = @UpdatedAtUtc,
                              IsFavorite           = @IsFavorite,
                              Playtime             = @Playtime
                          WHERE AVNId = @AVNId
                          """;

        cmd.Parameters.AddWithValue("@AVNId", ivb.Id);
        cmd.Parameters.AddWithValue("@DisplayTitle", (object?)ivb.Title ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SourceUrl", (object?)ivb.SourceUrl ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@GameFolder", (object?)ivb.GameFolder ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CoverThumbnailPath", (object?)ivb.CoverThumbnailPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ExtractedFilesPath", (object?)ivb.ExtractedFilesPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@PageCount", ivb.TotalPages);
        cmd.Parameters.AddWithValue("@GameResolutionWidth", ivb.GameResolutionWidth);
        cmd.Parameters.AddWithValue("@GameResolutionHeight", ivb.GameResolutionHeight);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", DateTime.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("@IsFavorite", ivb.IsFavorite ? 1 : 0);
        cmd.Parameters.AddWithValue("@Playtime", (long)ivb.Playtime.TotalSeconds);

        try
        {
            return await cmd.ExecuteNonQueryAsync() > 0;
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("VnTableRepo.cs > UpdateAvn() :: " + e.Message);
            return false;
        }
    }

    public async Task<VisualNovel?> GetAvnById(Guid avnId)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        try
        {
            cmd.CommandText = "SELECT * FROM AVN WHERE AVNId = @AVNId";
            cmd.Parameters.AddWithValue("@AVNId", avnId);

            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
                return MapAvnRow(reader);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, " VnTableRepo.cs > GetAvnById() :: ");
            await Console.Error.WriteLineAsync("VnTableRepo.cs > GetAVnyById() :: EXCEPTION : " + ex.Message);
        }

        return null;
    }

    public async Task<List<CoverThumb>> GetCoverThumbs()
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        try
        {
            cmd.CommandText = "SELECT * FROM AVN";

            await using var reader = await cmd.ExecuteReaderAsync();

            var coverThumbs = new List<CoverThumb>();
            while (await reader.ReadAsync())
            {
                var newCoverThumb = MapRow(reader);
                if (ByBookId.ContainsKey(newCoverThumb.BookId)) continue;
                coverThumbs.Add(newCoverThumb);
            }

            foreach (var thumb in coverThumbs)
                ByBookId.TryAdd(thumb.BookId, thumb);

            return ByBookId.Values.ToList();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("VnTableRepo.cs > GetCoverThumbs() :: " + ex.Message);
            return [];
        }
    }

    public async Task<CoverThumb?> GetCoverThumbById(Guid bookId)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        try
        {
            cmd.CommandText = "SELECT * FROM AVN WHERE AVNId = @AVNId";
            cmd.Parameters.AddWithValue("@AVNId", bookId);

            await using var reader = await cmd.ExecuteReaderAsync();

            if (await reader.ReadAsync())
                return MapRow(reader);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, " VnTableRepo.cs GetCoverThumbById() EXCEPTION ");
        }

        return null;
    }

    public async Task<bool> DeleteAvn(Guid avnId)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM AVN WHERE AVNId = @AVNId";
        cmd.Parameters.AddWithValue("@AVNId", avnId);

        try
        {
            await cmd.ExecuteNonQueryAsync();
            ByBookId.Remove(avnId);
            return true;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("VnTableRepo.cs > DeleteAVN() :: " + ex.Message);
            Logger.LogError(ex, "VnTableRepo.cs > DeleteAVN() :: ");
            return false;
        }
    }


    public async Task WriteToCacheAsync(string cachePath, Stream stream)
    {
        var directory = Path.GetDirectoryName(cachePath);
        if (directory is not null)
            Directory.CreateDirectory(directory); // creates all subdirectories if they don't exist

        await using var fileStream = new FileStream(cachePath, FileMode.Create, FileAccess.Write);

        stream.Seek(0, SeekOrigin.Begin); // reset stream position before copying
        await stream.CopyToAsync(fileStream);
    }

    private static VisualNovel MapAvnRow(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(r.GetOrdinal("AVNId"))),
        Title = r.GetString(r.GetOrdinal("DisplayTitle")),
        SourceUrl = StringOrEmpty(r, "SourceUrl"),
        GameFolder = r.GetString(r.GetOrdinal("GameFolder")),
        // Nullable columns (library rows leave them empty).
        CoverThumbnailPath = StringOrEmpty(r, "CoverThumbnailPath"),
        ExtractedFilesPath = StringOrEmpty(r, "ExtractedFilesPath"),
        Playtime = TimeSpan.FromSeconds(r.GetInt64(r.GetOrdinal("Playtime"))),
        IsFavorite = r.GetInt32(r.GetOrdinal("IsFavorite")) == 1
    };

    private static string StringOrEmpty(SqliteDataReader r, string column)
    {
        var i = r.GetOrdinal(column);
        return r.IsDBNull(i) ? "" : r.GetString(i);
    }

    // ---------------------------------------------------------------- library visual novels

    /// <summary>
    /// Creates or updates the AVN rows of library entries: one row per entry, with the entry's id as AVNId (so play
    /// time and saved scenes follow the entry through moves and renames), its title and its folder (a Steam link's
    /// .url file). When <paramref name="syncDirectory"/> is given, rows of entries that are no longer in the library
    /// (rows whose folder is inside the sync directory but whose id isn't in <paramref name="entries"/>) are deleted;
    /// rows outside it (older imports) are never touched.
    /// </summary>
    public async Task SyncLibraryAvnsAsync(IReadOnlyCollection<LibraryAvn> entries, string? syncDirectory)
    {
        // The factory hands out one shared connection (and creates the schema on it): a transaction there would catch
        // other repos' commands, so this batch runs on its own connection to the same database.
        var shared = await factory.CreateOpenConnectionAsync();
        await using var db = new SqliteConnection(shared.ConnectionString);
        await db.OpenAsync();
        await using (var pragma = db.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
            await pragma.ExecuteNonQueryAsync();
        }

        await using var tx = db.BeginTransaction();

        await using (var upsert = db.CreateCommand())
        {
            upsert.Transaction = tx;
            upsert.CommandText = """
                                 INSERT INTO AVN (AVNId, DisplayTitle, OriginalTitle, SourceUrl, GameFolder,
                                                  AddedAtUtc, UpdatedAtUtc, Playtime, IsFavorite)
                                 VALUES (@AVNId, @Title, @Title, '', @Folder, @Now, @Now, 0, 0)
                                 ON CONFLICT (AVNId) DO UPDATE SET
                                     DisplayTitle = excluded.DisplayTitle,
                                     GameFolder   = excluded.GameFolder,
                                     UpdatedAtUtc = excluded.UpdatedAtUtc
                                 WHERE AVN.DisplayTitle IS NOT excluded.DisplayTitle
                                    OR AVN.GameFolder IS NOT excluded.GameFolder
                                 """;
            // Ids are bound as Guid, like every other AVN query, so they're stored in the same text form.
            var id = upsert.Parameters.Add("@AVNId", SqliteType.Text);
            var title = upsert.Parameters.Add("@Title", SqliteType.Text);
            var folder = upsert.Parameters.Add("@Folder", SqliteType.Text);
            upsert.Parameters.AddWithValue("@Now", DateTime.UtcNow.ToString("o"));
            foreach (var entry in entries)
            {
                id.Value = entry.Id;
                title.Value = entry.Title;
                folder.Value = entry.Folder;
                await upsert.ExecuteNonQueryAsync();
            }
        }

        if (!string.IsNullOrEmpty(syncDirectory))
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(syncDirectory)) + Path.DirectorySeparatorChar;
            var keep = entries.Select(e => e.Id).ToHashSet();
            var stale = new List<string>();

            await using (var select = db.CreateCommand())
            {
                select.Transaction = tx;
                select.CommandText = "SELECT AVNId, GameFolder FROM AVN";
                await using var reader = await select.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var rowId = reader.GetString(0);
                    if (!Guid.TryParse(rowId, out var guid) || keep.Contains(guid)) continue;
                    string full;
                    try
                    {
                        full = Path.GetFullPath(reader.GetString(1));
                    }
                    catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
                    {
                        continue;
                    }

                    if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) stale.Add(rowId);
                }
            }

            foreach (var rowId in stale)
            {
                await using var delete = db.CreateCommand();
                delete.Transaction = tx;
                delete.CommandText = "DELETE FROM AVN WHERE AVNId = @AVNId";
                delete.Parameters.AddWithValue("@AVNId", rowId);
                await delete.ExecuteNonQueryAsync();
                if (Guid.TryParse(rowId, out var guid)) ByBookId.Remove(guid);
            }
        }

        await tx.CommitAsync();
    }

    /// <summary>Adds a play session to an AVN row's total play time and records when it was last played.</summary>
    public async Task<bool> AddPlaytimeAsync(Guid avnId, TimeSpan session)
    {
        var db = await factory.CreateOpenConnectionAsync(); // shared: not disposed here
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
                          UPDATE AVN SET Playtime        = Playtime + @Seconds,
                                         LastOpenedAtUtc = @Now,
                                         UpdatedAtUtc    = @Now
                          WHERE AVNId = @AVNId
                          """;
        cmd.Parameters.AddWithValue("@AVNId", avnId);
        cmd.Parameters.AddWithValue("@Seconds", (long)Math.Max(0, session.TotalSeconds));
        cmd.Parameters.AddWithValue("@Now", DateTime.UtcNow.ToString("o"));
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    /// <summary>Total play time and last session of an AVN row; null when there's no row.</summary>
    public async Task<VnPlayStats?> GetPlayStatsAsync(Guid avnId)
    {
        var db = await factory.CreateOpenConnectionAsync(); // shared: not disposed here
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Playtime, LastOpenedAtUtc FROM AVN WHERE AVNId = @AVNId";
        cmd.Parameters.AddWithValue("@AVNId", avnId);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;

        DateTime? last = reader.IsDBNull(1)
            ? null
            : DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind);
        return new VnPlayStats(TimeSpan.FromSeconds(reader.GetInt64(0)), last);
    }

    private static CoverThumb MapRow(SqliteDataReader r) => new()
    {
        BookId = Guid.Parse(r.GetString(r.GetOrdinal("AVNId"))),
        Title = r.GetString(r.GetOrdinal("DisplayTitle")),
        TimePlayed = TimeSpan.FromSeconds(r.GetInt64(r.GetOrdinal("Playtime"))),
        IsFavorite = r.GetInt32(r.GetOrdinal("IsFavorite")) == 1,
        UploadDate = DateTime.Parse(r.GetString(r.GetOrdinal("AddedAtUtc"))),
        Thumbnail = r.IsDBNull(r.GetOrdinal("CoverThumbnailPath"))
            ? null
            : new BitmapImage(new Uri(r.GetString(r.GetOrdinal("CoverThumbnailPath")))),
        DirectoryPath = r.GetString(r.GetOrdinal("GameFolder")),
        GameFolder = r.GetString(r.GetOrdinal("GameFolder")),
    };
}