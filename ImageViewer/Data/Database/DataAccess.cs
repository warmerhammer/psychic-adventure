using System.IO;
using Microsoft.Data.Sqlite;

namespace ImageViewer.Data.Database;

public static class DataAccess
{
    // Change these to your org/app
    private const string AppName = "ImageViewer";
    private const string DbFileName = "ImageViewer.db";

    private static string GetLocalAppFolder()
    {
        var basePath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appFolder = Path.Combine(basePath, AppName);
        Directory.CreateDirectory(appFolder); // no-op if it exists
        return appFolder;
    }

    private static string GetDbPath() => Path.Combine(GetLocalAppFolder(), DbFileName);

    public static async Task InitializeAsync()
    {
        var dbPath = GetDbPath();

        // SQLite creates the file on first connect if it doesn't exist.
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate, // create if missing
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
        }.ToString();

        await using var db = new SqliteConnection(connectionString);
        await db.OpenAsync();

        await using var cmd = db.CreateCommand();
        cmd.CommandText =
            await File.ReadAllTextAsync(
                "Data/Database/schema.sql");
        cmd.ExecuteNonQuery();
    }
}