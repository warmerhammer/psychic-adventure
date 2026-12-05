using System.Globalization;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Services.Import;

public enum ImportSeenReason
{
    Dismissed,
    Imported
}

/// <summary>What the Import Manager remembers between runs: files not to list again, and the import history.</summary>
public interface IImportStore : IImportHistoryRepo
{
    Task<IReadOnlySet<ImportFingerprint>> LoadSeenAsync(CancellationToken ct = default);
    Task MarkSeenAsync(ImportFingerprint file, ImportSeenReason reason, CancellationToken ct = default);
}

/// <summary><see cref="IImportStore"/> in the app's SQLite database (tables ImportSeenFiles and ImportHistory).</summary>
public sealed class SqliteImportStore(IDbConnectionFactory factory) : IImportStore
{
    // The app shares one connection; commands from this store don't overlap each other.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IReadOnlySet<ImportFingerprint>> LoadSeenAsync(CancellationToken ct = default)
    {
        var seen = new HashSet<ImportFingerprint>();
        await RunAsync(async cmd =>
        {
            cmd.CommandText = "SELECT Path, Size, ModifiedTicks FROM ImportSeenFiles";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                seen.Add(new ImportFingerprint(reader.GetString(0), reader.GetInt64(1), new DateTime(reader.GetInt64(2), DateTimeKind.Utc)));
        }, ct);
        return seen;
    }

    public Task MarkSeenAsync(ImportFingerprint file, ImportSeenReason reason, CancellationToken ct = default) =>
        RunAsync(async cmd =>
        {
            cmd.CommandText = """
                INSERT INTO ImportSeenFiles (Path, Size, ModifiedTicks, Reason, SeenUtc)
                VALUES ($path, $size, $ticks, $reason, $seen)
                ON CONFLICT (Path, Size, ModifiedTicks) DO UPDATE SET Reason = excluded.Reason, SeenUtc = excluded.SeenUtc
                """;
            cmd.Parameters.AddWithValue("$path", file.Path);
            cmd.Parameters.AddWithValue("$size", file.Size);
            cmd.Parameters.AddWithValue("$ticks", file.ModifiedTicks);
            cmd.Parameters.AddWithValue("$reason", reason == ImportSeenReason.Imported ? "imported" : "dismissed");
            cmd.Parameters.AddWithValue("$seen", DateTime.UtcNow.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task AddAsync(ImportHistoryRecord record, CancellationToken ct = default) =>
        RunAsync(async cmd =>
        {
            cmd.CommandText = """
                INSERT OR REPLACE INTO ImportHistory
                    (Id, VnKey, LibraryEntryId, Title, SourcePath, DestinationPath, Engine, Outcome, FailureReason, AtUtc)
                VALUES ($id, $vn, $entry, $title, $source, $dest, $engine, $outcome, $failure, $at)
                """;
            cmd.Parameters.AddWithValue("$id", record.Id.ToString("D"));
            cmd.Parameters.AddWithValue("$vn", (object?)record.Vn?.Value ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$entry", (object?)record.LibraryEntryId?.ToString("D") ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$title", record.Title);
            cmd.Parameters.AddWithValue("$source", record.SourcePath);
            cmd.Parameters.AddWithValue("$dest", (object?)record.DestinationPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$engine", (object?)record.Engine ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$outcome", (int)record.Outcome);
            cmd.Parameters.AddWithValue("$failure", (object?)record.FailureReason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$at", record.At.UtcDateTime.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct);
            if (record.Note == null) return;

            cmd.CommandText = "INSERT OR REPLACE INTO ImportHistoryNotes (HistoryId, Note) VALUES ($id, $note)";
            cmd.Parameters.AddWithValue("$note", record.Note);
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public async Task<IReadOnlyList<ImportHistoryRecord>> ListAsync(VnKey? vn = null, int limit = 100, CancellationToken ct = default)
    {
        var records = new List<ImportHistoryRecord>();
        await RunAsync(async cmd =>
        {
            cmd.CommandText = """
                SELECT h.Id, h.VnKey, h.LibraryEntryId, h.Title, h.SourcePath, h.DestinationPath, h.Engine, h.Outcome,
                       h.FailureReason, h.AtUtc, n.Note
                FROM ImportHistory h LEFT JOIN ImportHistoryNotes n ON n.HistoryId = h.Id
                WHERE $vn IS NULL OR h.VnKey = $vn
                ORDER BY h.AtUtc DESC
                LIMIT $limit
                """;
            cmd.Parameters.AddWithValue("$vn", (object?)vn?.Value ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$limit", limit);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
                records.Add(new ImportHistoryRecord(
                    Guid.Parse(reader.GetString(0)),
                    Text(1) is { } key ? VnKey.FromStored(key) : null,
                    Text(2) is { } entry ? Guid.Parse(entry) : null,
                    reader.GetString(4),
                    Text(5),
                    (ImportOutcome)reader.GetInt32(7),
                    Text(8),
                    DateTimeOffset.Parse(reader.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                    reader.GetString(3),
                    Text(6),
                    Text(10)));
            }
        }, ct);
        return records;
    }

    private async Task RunAsync(Func<SqliteCommand, Task> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var connection = await factory.CreateOpenConnectionAsync();
            await using var cmd = connection.CreateCommand();
            await action(cmd);
        }
        finally
        {
            _gate.Release();
        }
    }
}
