using ImageViewer.Data.Enums;

namespace ImageViewer.DataModels.Browser;

public record BrowserLoadingState(
    bool IsLoading,
    double Progress, // 0–100; -1 = indeterminate
    BrowserLoadSource Source
);