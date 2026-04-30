using System.IO;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Data.Database;

public interface IDbConnectionFactory
{
    Task<SqliteConnection> CreateOpenConnectionAsync();
}

public class SqliteConnectionFactory(string connectionString) : IDbConnectionFactory
{
    public async Task<SqliteConnection> CreateOpenConnectionAsync()
    {
        var db = new SqliteConnection(connectionString);
        await db.OpenAsync();

        var schemaPath = Path.Combine(AppContext.BaseDirectory, "Data/Database/schema.sql");

        if (!File.Exists(schemaPath))
            throw new FileNotFoundException($"schema.sql not found at: {schemaPath}");

        var schemaSql = await File.ReadAllTextAsync(schemaPath);

        await using var cmd = db.CreateCommand();
        cmd.CommandText = schemaSql;
        await cmd.ExecuteNonQueryAsync();

        return db;
    }
}