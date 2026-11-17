using System.Data;
using System.IO;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Data.Database;

public interface IDbConnectionFactory
{
    Task<SqliteConnection> CreateOpenConnectionAsync();
}

public class SqliteConnectionFactory(string connectionString) : IDbConnectionFactory
{
    private SqliteConnection? _connection;

    public async Task<SqliteConnection> CreateOpenConnectionAsync()
    {
        if (_connection is not null && _connection.State == ConnectionState.Open)
            return _connection; // return cached connection

        if (_connection is not null && _connection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync();
            return _connection;
        }

        _connection = new SqliteConnection(connectionString);
        await _connection.OpenAsync();

        await using (var pragma = _connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            await pragma.ExecuteNonQueryAsync();
        }

        var schemaPath = Path.Combine(AppContext.BaseDirectory, "Data/Database/schema.sql");
        if (!File.Exists(schemaPath))
            throw new FileNotFoundException($"schema.sql not found at: {schemaPath}");

        var schemaSql = await File.ReadAllTextAsync(schemaPath);
        await using var cmd = _connection.CreateCommand();
        cmd.CommandText = schemaSql;
        await cmd.ExecuteNonQueryAsync();

        return _connection;
    }
}