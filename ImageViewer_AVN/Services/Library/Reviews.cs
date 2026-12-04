using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.Services.Library;

/// <summary>A review shown on the details page. <see cref="IsSample"/> marks made-up sample data.</summary>
/// <param name="Rating">1..5 stars.</param>
public sealed record VnReview(Guid Id, VnKey Vn, string Author, int Rating, string Text, bool IsSample, DateTimeOffset CreatedAt);

/// <summary>The user's own rating (1..5, null = not rated) and private notes. Never shared.</summary>
public sealed record VnPersonalReview(VnKey Vn, int? Rating, string Notes, DateTimeOffset UpdatedAt)
{
    public static VnPersonalReview Empty(VnKey vn) => new(vn, null, "", DateTimeOffset.MinValue);
}

/// <summary>
/// Ratings, notes and reviews for the details page. Local only for now (<see cref="LocalReviewService"/>); a backend
/// with shared reviews replaces it later (Phase 7).
/// </summary>
public interface IReviewService
{
    public const int MinRating = 1;
    public const int MaxRating = 5;

    Task<VnPersonalReview> GetPersonalAsync(VnKey vn, CancellationToken ct = default);

    /// <summary>Sets the user's rating, 1..5; null clears it.</summary>
    Task SetRatingAsync(VnKey vn, int? rating, CancellationToken ct = default);

    /// <summary>Saves the user's private notes; empty text clears them.</summary>
    Task SetNotesAsync(VnKey vn, string notes, CancellationToken ct = default);

    /// <summary>Reviews of the visual novel, newest first.</summary>
    Task<IReadOnlyList<VnReview>> ListReviewsAsync(VnKey vn, CancellationToken ct = default);
}

/// <summary>
/// <see cref="IReviewService"/> over the app's SQLite database (VnPersonal, VnReviews). There are no real reviews
/// yet: the first time a visual novel's reviews are listed, a few clearly fake sample reviews are generated for it
/// (always the same ones for the same key) and stored, so they persist across restarts.
/// </summary>
public sealed class LocalReviewService(IDbConnectionFactory factory) : SharedConnectionStore(factory), IReviewService
{
    public async Task<VnPersonalReview> GetPersonalAsync(VnKey vn, CancellationToken ct = default)
    {
        var result = VnPersonalReview.Empty(vn);
        await RunAsync(async cmd =>
        {
            cmd.CommandText = "SELECT Rating, Notes, UpdatedUtc FROM VnPersonal WHERE VnKey = $key";
            cmd.Parameters.AddWithValue("$key", vn.Value);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                result = new VnPersonalReview(vn, reader.IsDBNull(0) ? null : reader.GetInt32(0), reader.GetString(1),
                    ParseUtc(reader.GetString(2)));
        }, ct);
        return result;
    }

    public Task SetRatingAsync(VnKey vn, int? rating, CancellationToken ct = default)
    {
        if (rating is < IReviewService.MinRating or > IReviewService.MaxRating)
            throw new ArgumentOutOfRangeException(nameof(rating), rating, "A rating is 1 to 5 stars.");
        return UpsertAsync(vn, "Rating", (object?)rating ?? DBNull.Value, ct);
    }

    public Task SetNotesAsync(VnKey vn, string notes, CancellationToken ct = default) =>
        UpsertAsync(vn, "Notes", notes.Trim().Length == 0 ? "" : notes, ct);

    private Task UpsertAsync(VnKey vn, string column, object value, CancellationToken ct) =>
        RunAsync(async cmd =>
        {
            // column is one of two constants above, never user input.
            cmd.CommandText = $"""
                INSERT INTO VnPersonal (VnKey, {column}, UpdatedUtc) VALUES ($key, $value, $at)
                ON CONFLICT (VnKey) DO UPDATE SET {column} = excluded.{column}, UpdatedUtc = excluded.UpdatedUtc;
                DELETE FROM VnPersonal WHERE VnKey = $key AND Rating IS NULL AND Notes = '';
                """;
            cmd.Parameters.AddWithValue("$key", vn.Value);
            cmd.Parameters.AddWithValue("$value", value);
            cmd.Parameters.AddWithValue("$at", Utc(DateTimeOffset.UtcNow));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public async Task<IReadOnlyList<VnReview>> ListReviewsAsync(VnKey vn, CancellationToken ct = default)
    {
        var reviews = await ReadReviewsAsync(vn, ct);
        if (reviews.Count > 0) return reviews;

        await RunAsync(async cmd =>
        {
            cmd.CommandText = """
                INSERT INTO VnReviews (Id, VnKey, Author, Rating, Text, IsSample, CreatedUtc)
                SELECT $id, $key, $author, $rating, $text, 1, $at
                WHERE NOT EXISTS (SELECT 1 FROM VnReviews WHERE VnKey = $key AND IsSample = 1 AND Author = $author)
                """;
            var id = cmd.Parameters.Add("$id", Microsoft.Data.Sqlite.SqliteType.Text);
            cmd.Parameters.AddWithValue("$key", vn.Value);
            var author = cmd.Parameters.Add("$author", Microsoft.Data.Sqlite.SqliteType.Text);
            var rating = cmd.Parameters.Add("$rating", Microsoft.Data.Sqlite.SqliteType.Integer);
            var text = cmd.Parameters.Add("$text", Microsoft.Data.Sqlite.SqliteType.Text);
            var at = cmd.Parameters.Add("$at", Microsoft.Data.Sqlite.SqliteType.Text);
            foreach (var sample in SampleReviews.For(vn, DateTimeOffset.UtcNow))
            {
                id.Value = sample.Id.ToString("D");
                author.Value = sample.Author;
                rating.Value = sample.Rating;
                text.Value = sample.Text;
                at.Value = Utc(sample.CreatedAt);
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }, ct);
        return await ReadReviewsAsync(vn, ct);
    }

    private async Task<List<VnReview>> ReadReviewsAsync(VnKey vn, CancellationToken ct)
    {
        var result = new List<VnReview>();
        await RunAsync(async cmd =>
        {
            cmd.CommandText = """
                SELECT Id, Author, Rating, Text, IsSample, CreatedUtc FROM VnReviews WHERE VnKey = $key
                ORDER BY CreatedUtc DESC, Author
                """;
            cmd.Parameters.AddWithValue("$key", vn.Value);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                result.Add(new VnReview(Guid.Parse(reader.GetString(0)), vn, reader.GetString(1), reader.GetInt32(2),
                    reader.GetString(3), reader.GetInt32(4) != 0, ParseUtc(reader.GetString(5))));
        }, ct);
        return result;
    }
}

/// <summary>
/// Made-up reviews for trying out the details page before shared reviews exist. The names say they're samples, and
/// every review is stored with IsSample = 1 so the page labels it "Sample review".
/// </summary>
public static class SampleReviews
{
    private static readonly string[] Authors =
    [
        "SampleReader_01", "SampleReader_02", "SampleReader_03", "SampleReader_04", "SampleReader_05",
        "SampleReader_06", "SampleReader_07", "SampleReader_08"
    ];

    private static readonly (int Rating, string Text)[] Texts =
    [
        (5, "Sample review: the writing pulled me in from the first scene and the ending landed well."),
        (4, "Sample review: lovely art and music. A couple of routes drag in the middle, but worth it."),
        (4, "Sample review: likeable cast and good pacing. I'd read a sequel."),
        (3, "Sample review: solid premise, uneven execution. Fine if you like the genre."),
        (3, "Sample review: pretty, but the choices didn't feel like they mattered much."),
        (2, "Sample review: the opening hours were slow and I didn't connect with the protagonist."),
        (5, "Sample review: one of the best soundtracks I've heard in a visual novel."),
        (4, "Sample review: short and sweet. Good for an evening or two.")
    ];

    /// <summary>Three sample reviews for <paramref name="vn"/>, the same three every time for the same key.</summary>
    public static IReadOnlyList<VnReview> For(VnKey vn, DateTimeOffset now)
    {
        var seed = StableHash(vn.Value);
        var result = new List<VnReview>();
        for (var i = 0; i < 3; i++)
        {
            var author = Authors[(seed + i * 3) % Authors.Length];
            var (rating, text) = Texts[(seed / 7 + i * 5) % Texts.Length];
            var id = new Guid(System.Security.Cryptography.MD5.HashData(
                System.Text.Encoding.UTF8.GetBytes($"sample:{vn.Value}:{i}")));
            result.Add(new VnReview(id, vn, author, rating, text, true, now.AddDays(-(seed % 20) - i * 9)));
        }

        return result;
    }

    // string.GetHashCode changes between runs; this doesn't.
    private static int StableHash(string text)
    {
        var hash = 17;
        foreach (var ch in text) hash = unchecked(hash * 31 + ch);
        return hash & int.MaxValue;
    }
}
