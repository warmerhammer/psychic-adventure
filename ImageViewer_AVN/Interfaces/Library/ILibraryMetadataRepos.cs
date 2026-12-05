using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.Interfaces.Library;

// Metadata the filesystem doesn't hold, stored locally (SQLite) and keyed by VnKey (VNDB id first, see VnKey).
// The wishlist, ratings, notes and reviews are in Services/Library (IWishlistService, IReviewService).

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
    string? Engine = null,
    string? Note = null);

public interface IImportHistoryRepo
{
    Task AddAsync(ImportHistoryRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<ImportHistoryRecord>> ListAsync(VnKey? vn = null, int limit = 100, CancellationToken ct = default);
}
