using System.Windows.Media.Imaging;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.View;
using ImageViewer_AVN.DataModels.Browser;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ImageViewer_AVN.Repos.DataLayer;

public class AvnTableRepo(IDbConnectionFactory factory)
{
    private readonly IDictionary<Guid, CoverThumb> ByBookId =
        new Dictionary<Guid, CoverThumb>();

    private ILogger<AvnTableRepo> _logger => App.ServiceProvider!.GetRequiredService<ILogger<AvnTableRepo>>();

    public async Task SaveNewAvn(ImageViewerBook book)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO AVN (
                              ComicId, DisplayTitle, OriginalTitle, SourceUrl, LibraryRootPath, OriginalPath, 
                                              CoverThumbnailPath, PageCount, FirstPageWidth, FirstPageHeight, AddedAtUtc, 
                                              UpdatedAtUtc, IsFavorite
                          ) VALUES (
                             @ComicId, @DisplayTitle, @OriginalTitle, @SourceUrl, @LibraryRootPath, @OriginalPath,
                                    @CoverThumbnailPath, @PageCount, @FirstPageWidth, @FirstPageHeight, 
                                    @AddedAtUtc, @UpdatedAtUtc, @IsFavorite
                          )
                          """;
        var now = DateTime.UtcNow.ToString("o");
        cmd.Parameters.AddWithValue("@ComicId", book.Id);
        cmd.Parameters.AddWithValue("@DisplayTitle", book?.Title?.Pretty);
        cmd.Parameters.AddWithValue("@OriginalTitle", book?.Title?.English);
        cmd.Parameters.AddWithValue("@SourceUrl", book?.SourceUrl);
        cmd.Parameters.AddWithValue("@LibraryRootPath", book?.FilePath);
        cmd.Parameters.AddWithValue("@OriginalPath", book?.FilePath);
        cmd.Parameters.AddWithValue("@CoverThumbnailPath", book?.CoverThumb);
        cmd.Parameters.AddWithValue("@PageCount", book?.NumPages);
        cmd.Parameters.AddWithValue("@FirstPageWidth", book?.Images?.Pages[0].Width);
        cmd.Parameters.AddWithValue("@FirstPageHeight", book?.Images?.Pages[0].Height);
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


    public async Task SaveNewAvnFromImportIntent(ImportIntent ii)
    {
        var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO AVN (
                              AVNId, DisplayTitle, OriginalTitle, SourceUrl, LibraryRootPath, OriginalPath, 
                                              CoverThumbnailPath, ExtractedFilesPath, PageCount, GameResolutionWidth, GameResolutionHeight, AddedAtUtc, 
                                              UpdatedAtUtc, IsFavorite
                          ) VALUES (
                             @AVNId, @DisplayTitle, @OriginalTitle, @SourceUrl, @LibraryRootPath, @OriginalPath,
                                    @CoverThumbnailPath, @ExtractedFilesPath, @PageCount, @GameResolutionWidth, @GameResolutionHeight, 
                                    @AddedAtUtc, @UpdatedAtUtc, @IsFavorite
                          )
                          """;
        var now = DateTime.UtcNow.ToString("o");
        cmd.Parameters.AddWithValue("@AVNId", ii.AvnId);
        cmd.Parameters.AddWithValue("@DisplayTitle", ii.FileName);
        cmd.Parameters.AddWithValue("@OriginalTitle", ii.FileName);
        cmd.Parameters.AddWithValue("@SourceUrl", ii.SourceUrl);
        cmd.Parameters.AddWithValue("@LibraryRootPath", ii.DownloadedFilePath);
        cmd.Parameters.AddWithValue("@OriginalPath", ii.DownloadedFilePath);
        cmd.Parameters.AddWithValue("@CoverThumbnailPath", ii.CoverThumbPath);
        cmd.Parameters.AddWithValue("@ExtractedFilesPath", ii.ExtractedFilesPath);
        cmd.Parameters.AddWithValue("@PageCount", ii.TotalPages);
        cmd.Parameters.AddWithValue("@GameResolutionWidth", ii.GameResolutionWidth);
        cmd.Parameters.AddWithValue("@GameResolutionHeight", ii.GameResolutionHeight);
        cmd.Parameters.AddWithValue("@AddedAtUtc", now);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", now);
        cmd.Parameters.AddWithValue("@IsFavorite", 0);
        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("AvnTableRepo.cs > SaveNewAvnFromImportIntent() :: " + e.Message);
        }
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
            cmd.CommandText = "SELECT * FROM Comics WHERE ComicId = @ComicId";
            cmd.Parameters.AddWithValue("@ComicId", bookId);

            await using var reader = await cmd.ExecuteReaderAsync();

            if (await reader.ReadAsync())
                return MapRow(reader);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, " ComicsTableRepo.cs GetDirectoryPathById() EXCEPTION ");
        }

        return null;
    }


    private static CoverThumb MapRow(SqliteDataReader r) => new()
    {
        BookId = Guid.Parse(r.GetString(r.GetOrdinal("AVNId"))),
        Title = r.GetString(r.GetOrdinal("DisplayTitle")),
        Pages = r.GetInt32(r.GetOrdinal("PageCount")),
        IsFavorite = r.GetInt32(r.GetOrdinal("IsFavorite")) == 1,
        UploadDate = DateTime.Parse(r.GetString(r.GetOrdinal("AddedAtUtc"))),
        Thumbnail = r.IsDBNull(r.GetOrdinal("CoverThumbnailPath"))
            ? null
            : new BitmapImage(new Uri(r.GetString(r.GetOrdinal("CoverThumbnailPath")))),
        DirectoryPath = r.GetString(r.GetOrdinal("LibraryRootPath")),
    };
}