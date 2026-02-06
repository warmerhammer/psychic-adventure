namespace ImageViewer.DataModels;

public sealed record TorrentFileEntry(string Path, long Length);

public sealed record TorrentMetadata(
    string DisplayName,
    bool IsMetadataOnly,
    long TotalBytes,
    IReadOnlyList<TorrentFileEntry> Files,
    IReadOnlyList<string> Trackers,
    int? PieceLength,
    int? PieceCount,
    string? CreatedBy,
    DateTimeOffset? CreationDateUtc
);