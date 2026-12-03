namespace ImageViewer_AVN.Data.Enums;

public enum ImportStatus
{
    AddContentMessage = 0,
    DownloadCompleted = 1,
    PendingImport = 2,
    Importing = 3,
    Extracting = 4,
    Syncing = 5,
    Imported = 6,
    Failed = 7,
    Cancelled = 8,
    Rejected = 9,
    IsTorrent = 10,

    /// <summary>Being downloaded by another program (the Steam client); imports once it finishes.</summary>
    Downloading = 11
}