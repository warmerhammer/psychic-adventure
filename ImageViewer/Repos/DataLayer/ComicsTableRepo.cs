using ImageViewer.Data.Database;
using ImageViewer.DataModels;

namespace ImageViewer.Repos.DataLayer;

public class ComicsTableRepo(IDbConnectionFactory factory)
{
    public async Task SaveNewComic(ImageViewerBook book)
    {
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO Comics (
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


    // public async Task<> GetAllComics()
    // {
    //     
    // }
}