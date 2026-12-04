using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.Interfaces.Library;

// Metadata the filesystem doesn't hold, stored locally (SQLite) and keyed by VnKey (VNDB id first, see VnKey).
// Interfaces only for now; implementations come in a later phase. A backend can replace the local ones later.

public sealed record VnNote(VnKey Vn, string Text, DateTimeOffset UpdatedAt);

/// <summary>Score 1..10.</summary>
public sealed record VnRating(VnKey Vn, int Score, DateTimeOffset RatedAt);

public sealed record VnReview(VnKey Vn, string Text, bool ContainsSpoilers, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record WishlistItem(VnKey Vn, string Title, DateTimeOffset AddedAt);

public enum ImportOutcome
{
    Imported,
    Failed,
    Cancelled
}

/// <summary>One import: where it came from, where it went. <see cref="Vn"/> is null when it couldn't be identified.</summary>
public sealed record ImportHistoryRecord(
    Guid Id,
    VnKey? Vn,
    Guid? LibraryEntryId,
    string SourcePath,
    string? DestinationPath,
    ImportOutcome Outcome,
    string? FailureReason,
    DateTimeOffset At,
    string Title = "",
    string? Engine = null);

public interface IVnNotesRepo
{
    Task<VnNote?> GetAsync(VnKey vn, CancellationToken ct = default);

    /// <summary>Saves the note; empty text deletes it.</summary>
    Task SetAsync(VnKey vn, string text, CancellationToken ct = default);
}

public interface IVnRatingsRepo
{
    Task<VnRating?> GetAsync(VnKey vn, CancellationToken ct = default);
    Task SetAsync(VnKey vn, int score, CancellationToken ct = default);
    Task ClearAsync(VnKey vn, CancellationToken ct = default);
}

public interface IVnReviewsRepo
{
    Task<VnReview?> GetAsync(VnKey vn, CancellationToken ct = default);
    Task SaveAsync(VnKey vn, string text, bool containsSpoilers, CancellationToken ct = default);
    Task DeleteAsync(VnKey vn, CancellationToken ct = default);
}

/// <summary>
/// The wishlist changes only when the user adds or removes an entry: nothing calls Add or Remove on their behalf
/// (not an import, not a purchase, not a sync).
/// </summary>
public interface IWishlistRepo
{
    Task<IReadOnlyList<WishlistItem>> ListAsync(CancellationToken ct = default);
    Task<bool> ContainsAsync(VnKey vn, CancellationToken ct = default);
    Task AddAsync(VnKey vn, string title, CancellationToken ct = default);
    Task RemoveAsync(VnKey vn, CancellationToken ct = default);
}

public interface IImportHistoryRepo
{
    Task AddAsync(ImportHistoryRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<ImportHistoryRecord>> ListAsync(VnKey? vn = null, int limit = 100, CancellationToken ct = default);
}
