namespace ImageViewer_AVN.Data.Enums;

public enum ImportStatus
{
    AddContentMessage = 0,
    PendingImport = 1,
    DownloadCompleted = 2,
    Importing = 3,
    Imported = 4,
    Failed = 5,
    Cancelled = 6,
    Rejected = 7,
    IsTorrent = 8
}