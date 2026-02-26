using Microsoft.Data.Sqlite;
using ImageViewer.DataModels;
using NHentaiAPI.Models.Books;

namespace ImageViewer.Repos;

public class LocalLibraryRepo
{
    private readonly string _connectionString;

    public LocalLibraryRepo(string dbPath)
    {
        _connectionString = $"Data Source={dbPath}";
    }

    public IEnumerable<ImageViewer_Book> GetAll()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = new SqliteCommand("SELECT * FROM Comics", connection);
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            yield return new ImageViewer_Book
            {
                Id = reader.GetInt32(0),
                Title = new Title
                {
                    English = reader.GetString(1),
                },
                FilePath = reader.GetString(2),
                UploadDate = DateTime.Parse(reader.GetString(3))
            };
        }
    }
}