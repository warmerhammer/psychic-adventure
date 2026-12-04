using ImageViewer_AVN.Data.Database;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Repos.LocalDB;

/// <summary>
/// Base for the catalog repos (VNDB mirror, F95zone mirror, combined catalog).
/// <para>
/// They open their own short-lived connections (pooled by Microsoft.Data.Sqlite) instead of the shared one from
/// <see cref="IDbConnectionFactory"/>, because the syncs write from background threads and a single
/// SqliteConnection is not thread-safe. The schema is still created at startup by the factory.
/// </para>
/// </summary>
public abstract class CatalogDbBase(string connectionString)
{
    protected async Task<SqliteConnection> OpenAsync(CancellationToken ct = default)
    {
        var db = new SqliteConnection(connectionString);
        await db.OpenAsync(ct);
        return db;
    }

    protected static object Db(object? value) => value ?? DBNull.Value;

    /// <summary>Adds parameters @{prefix}0, @{prefix}1… and returns their names joined for an IN (…) list.</summary>
    protected static string AddInList(SqliteCommand cmd, string prefix, IEnumerable<object> values)
    {
        var names = new List<string>();
        foreach (var value in values)
        {
            var name = $"@{prefix}{names.Count}";
            cmd.Parameters.AddWithValue(name, value);
            names.Add(name);
        }

        return names.Count == 0 ? "NULL" : string.Join(",", names);
    }
}
