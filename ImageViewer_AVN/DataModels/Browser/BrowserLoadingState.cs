using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.DataModels.Browser;

public record BrowserLoadingState(
    bool IsLoading,
    double Progress, // 0–100; -1 = indeterminate
    BrowserLoadSource Source
);