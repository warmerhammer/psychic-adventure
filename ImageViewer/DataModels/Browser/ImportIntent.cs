using ImageViewer.Data.Enums;

namespace ImageViewer.DataModels.Browser;

public sealed record ImportIntent(
    Guid IntentId,
    Guid ComicId,
    string SourceUrl,
    string TargetOriginalFolder,
    ImportStatus Status,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string? DownloadedFilePath = null,
    string? FailureReason = null
);