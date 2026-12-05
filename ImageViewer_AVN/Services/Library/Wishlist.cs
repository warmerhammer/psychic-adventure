using System.Globalization;
using System.Text.Json;
using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Library;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Services.Library;

/// <summary>The Wishlist page's saved choices.</summary>
public interface IWishlistPageSettings
{
    /// <summary>"Hide VNs I already have" (off by default).</summary>
    bool HideOwnedOnWishlist { get; set; }
}

/// <summary>One visual novel on the wishlist.</summary>
/// <param name="CoverUrl">The cover shown on the wishlist card, or null.</param>
/// <param name="SourceIds">Every id the visual novel is known by, so ownership can be matched later.</param>
public sealed record WishlistEntry(VnKey Vn, string Title, string? CoverUrl, VnSourceIds SourceIds, DateTimeOffset AddedAt);

/// <summary>
/// The wishlist: visual novels the user saved and doesn't have yet. It changes only through the user's own Add and
/// Remove: nothing calls them on the user's behalf (not an import, a purchase, a Steam install or a sync). See
/// docs/ARCHITECTURE.md.
/// </summary>
public interface IWishlistService
{
    Task<IReadOnlyList<WishlistEntry>> ListAsync(CancellationToken ct = default);
    Task<bool> ContainsAsync(VnKey vn, CancellationToken ct = default);

    /// <summary>Adds the visual novel, or updates its title, cover and ids if it's already there (its added time stays).</summary>
    Task AddAsync(WishlistEntry entry, CancellationToken ct = default);

    Task RemoveAsync(VnKey vn, CancellationToken ct = default);

    /// <summary>Raised after an add or remove, with the key that changed.</summary>
    event EventHandler<VnKey>? Changed;
}

/// <summary>Runs commands on the app's one shared SQLite connection, one at a time per store.</summary>
public abstract class SharedConnectionStore(IDbConnectionFactory factory)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    protected async Task RunAsync(Func<SqliteCommand, Task> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await factory.CreateOpenConnectionAsync();
            await using var cmd = db.CreateCommand();
            await action(cmd);
        }
        finally
        {
            _gate.Release();
        }
    }

    protected static string Utc(DateTimeOffset at) => at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    protected static DateTimeOffset ParseUtc(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? at
            : DateTimeOffset.MinValue;
}

/// <summary>The wishlist in the app's SQLite database (table Wishlist).</summary>
public sealed class SqliteWishlistService(IDbConnectionFactory factory) : SharedConnectionStore(factory), IWishlistService
{
    public event EventHandler<VnKey>? Changed;

    public async Task<IReadOnlyList<WishlistEntry>> ListAsync(CancellationToken ct = default)
    {
        var result = new List<WishlistEntry>();
        await RunAsync(async cmd =>
        {
            cmd.CommandText = "SELECT VnKey, Title, CoverUrl, SourceIds, AddedUtc FROM Wishlist ORDER BY AddedUtc DESC";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                result.Add(new WishlistEntry(
                    VnKey.FromStored(reader.GetString(0)),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    ReadIds(reader.GetString(3)),
                    ParseUtc(reader.GetString(4))));
        }, ct);
        return result;
    }

    public async Task<bool> ContainsAsync(VnKey vn, CancellationToken ct = default)
    {
        var found = false;
        await RunAsync(async cmd =>
        {
            cmd.CommandText = "SELECT 1 FROM Wishlist WHERE VnKey = $key";
            cmd.Parameters.AddWithValue("$key", vn.Value);
            found = await cmd.ExecuteScalarAsync(ct) != null;
        }, ct);
        return found;
    }

    public async Task AddAsync(WishlistEntry entry, CancellationToken ct = default)
    {
        await RunAsync(async cmd =>
        {
            cmd.CommandText = """
                INSERT INTO Wishlist (VnKey, Title, CoverUrl, SourceIds, AddedUtc) VALUES ($key, $title, $cover, $ids, $at)
                ON CONFLICT (VnKey) DO UPDATE SET Title = excluded.Title, CoverUrl = excluded.CoverUrl,
                                                  SourceIds = excluded.SourceIds
                """;
            cmd.Parameters.AddWithValue("$key", entry.Vn.Value);
            cmd.Parameters.AddWithValue("$title", entry.Title);
            cmd.Parameters.AddWithValue("$cover", (object?)entry.CoverUrl ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$ids", JsonSerializer.Serialize(entry.SourceIds));
            cmd.Parameters.AddWithValue("$at", Utc(entry.AddedAt));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);
        Changed?.Invoke(this, entry.Vn);
    }

    public async Task RemoveAsync(VnKey vn, CancellationToken ct = default)
    {
        await RunAsync(async cmd =>
        {
            cmd.CommandText = "DELETE FROM Wishlist WHERE VnKey = $key";
            cmd.Parameters.AddWithValue("$key", vn.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);
        Changed?.Invoke(this, vn);
    }

    private static VnSourceIds ReadIds(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<VnSourceIds>(json) ?? new VnSourceIds();
        }
        catch (JsonException)
        {
            return new VnSourceIds();
        }
    }
}
