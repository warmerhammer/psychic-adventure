namespace ImageViewer.Data.Enums;

public enum ImportStatus
{
    AddContentMessage = 0,
    PendingDownload = 1,
    DownloadCompleted = 2,
    Importing = 3,
    Imported = 4,
    Failed = 5,
    Cancelled = 6,
    Rejected = 7
}