using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.Services.Library;

/// <summary>Typed access to the library settings (see <see cref="SettingsKeys"/>).</summary>
public interface ILibrarySettings
{
    /// <summary>Completes once stored settings are loaded.</summary>
    Task Ready { get; }

    IReadOnlyList<string> WatchFolders { get; set; }
    string VnSyncDirectory { get; set; }

    /// <summary>Null means Read Later.</summary>
    Guid? DefaultDestinationCollectionId { get; set; }

    ImportMode ImportMode { get; set; }
    bool KeepArchiveAfterExtract { get; set; }

    /// <summary>When each watch folder was added (keys compare case-insensitively).</summary>
    IReadOnlyDictionary<string, DateTimeOffset> WatchFoldersAddedAt { get; set; }

    /// <summary>Largest total one archive may extract to.</summary>
    long MaxExtractBytes { get; set; }
}

/// <summary>Runs work on the UI thread (so observable collections bound to the UI change there).</summary>
public interface IUiDispatcher
{
    Task InvokeAsync(Action action);
}
