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

public class AvnTableRepo(IDbConnectionFactory factory)
{
    private readonly IDictionary<Guid, CoverThumb> ByBookId =
        new Dictionary<Guid, CoverThumb>();

    private static ILogger<AvnTableRepo> Logger => App.ServiceProvider!.GetRequiredService<ILogger<AvnTableRepo>>();

    public async Task SaveNewAvn(ImageViewerBook book)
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
            await Console.Error.WriteLineAsync("AvnTableRepo.cs > SaveNewAvnFromImportIntent() :: " + e.Message);
            return false;
        }

        return true;
    }

    /// <summary>Updates an existing AVN row. Returns false if no row has that AVNId.</summary>
    public async Task<bool> UpdateAvn(ImageViewerBook ivb)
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
            await Console.Error.WriteLineAsync("AvnTableRepo.cs > UpdateAvn() :: " + e.Message);
            return false;
        }
    }

    public async Task<ImageViewerBook?> GetAvnById(Guid avnId)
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
            Logger.LogError(ex, " AvnTableRepo.cs > GetAvnById() :: ");
            await Console.Error.WriteLineAsync("AvnTableRepo.cs > GetAVnyById() :: EXCEPTION : " + ex.Message);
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
            await Console.Error.WriteLineAsync("AvnTableRepo.cs > GetCoverThumbs() :: " + ex.Message);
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
            Logger.LogError(ex, " AvnTableRepo.cs GetCoverThumbById() EXCEPTION ");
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
            await Console.Error.WriteLineAsync("AvnTableRepo.cs > DeleteAVN() :: " + ex.Message);
            Logger.LogError(ex, "AvnTableRepo.cs > DeleteAVN() :: ");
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

    private static ImageViewerBook MapAvnRow(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(r.GetOrdinal("AVNId"))),
        Title = r.GetString(r.GetOrdinal("DisplayTitle")),
        GameFolder = r.GetString(r.GetOrdinal("GameFolder")),
        CoverThumbnailPath = r.GetString(r.GetOrdinal("CoverThumbnailPath")),
        ExtractedFilesPath = r.GetString(r.GetOrdinal("ExtractedFilesPath")),
        Playtime = TimeSpan.FromSeconds(r.GetInt64(r.GetOrdinal("Playtime"))),
        IsFavorite = r.GetInt32(r.GetOrdinal("IsFavorite")) != 1
    };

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