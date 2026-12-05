using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.DataModels.Browser;

public record BrowserLoadingState(
    bool IsLoading,
    double Progress, // 0–100; -1 = indeterminate
    BrowserLoadSource Source,
    object? Sender = null // the workspace loading, so only the shell (window) showing it reacts
);