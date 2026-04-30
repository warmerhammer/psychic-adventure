using System.IO;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Data.Database;

public static class ConnectionStringFactory
{
    private const string AppName = "ImageViewer_AVN";
    private const string DbFileName = "ImageViewer_AVN.db";

    private static string GetLocalAppFolder()
    {
        var basePath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appFolder = Path.Combine(basePath, AppName);
        Directory.CreateDirectory(appFolder); // no-op if it exists
        return appFolder;
    }

    private static string GetDbPath() => Path.Combine(GetLocalAppFolder(), DbFileName);

    public static string Build()
    {
        var dbPath = GetDbPath();

        return new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private, // ← changed from Shared
            ForeignKeys = true,
        }.ToString();
    }
}