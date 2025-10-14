using Microsoft.Data.Sqlite;
using System.Collections.Generic;
using System.IO;

namespace ImageViewer.Data;

public static class DataAccess
{
    // Change these to your org/app
    private const string AppName = "ImageViewer";
    private const string DbFileName = "imageViewer.db";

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
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate, // create if missing
            Cache = SqliteCacheMode.Shared
        }.ToString();

        await using var db = new SqliteConnection(cs);
        await db.OpenAsync();

        // Optional: better multi-process behavior
        await using (var pragmas = db.CreateCommand())
        {
            pragmas.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            await pragmas.ExecuteNonQueryAsync();
        }


        const string bookTableCommand = "CREATE TABLE IF NOT " +
                                        "EXISTS BookTable(id INTEGER PRIMARY KEY, " +
                                        " sha256 TEXT UNIQUE, file_path TEXT, " +
                                        "cloud_url TEXT, width INT, height INT, " +
                                        "created_date TEXT DEFAULT CURRENT_TIMESTAMP,  " +
                                        "source TEXT,  rating INT, tags TEXT)";

        const string thumbnailTableCommand = "CREATE TABLE IF NOT " +
                                             "EXISTS ThumbnailTable(book_id INTEGER UNIQUE REFERENCES BookTable(id) ON DELETE CASCADE, " +
                                             "path TEXT NOT NULL, " +
                                             "size_px INT NOT NULL)";

        var createBookTable = new SqliteCommand(bookTableCommand, db);
        var createThumbnailTable = new SqliteCommand(thumbnailTableCommand, db);

        await createBookTable.ExecuteNonQueryAsync();
        await createThumbnailTable.ExecuteNonQueryAsync();
    }
}