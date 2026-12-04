using System.Text.Json;
using System.Windows;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.Services.ScrapingEngine;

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

/// <summary><see cref="ILibrarySettings"/> over the app's settings (<see cref="GlobalContext"/>).</summary>
public sealed class LibrarySettings(GlobalContext global) : ILibrarySettings
{
    public Task Ready => global.Initialization;

    public IReadOnlyList<string> WatchFolders
    {
        get
        {
            try
            {
                return JsonSerializer.Deserialize<List<string>>(global.GetSetting(SettingsKeys.WatchFolders)) ?? [];
            }
            catch (JsonException)
            {
                return [SettingsKeys.DownloadsFolder];
            }
        }
        set => global.SetSetting(SettingsKeys.WatchFolders, JsonSerializer.Serialize(value));
    }

    public string VnSyncDirectory
    {
        get
        {
            var value = global.GetSetting(SettingsKeys.VnSyncDirectory);
            return string.IsNullOrWhiteSpace(value) ? SettingsKeys.DefaultSyncDirectory : value;
        }
        set => global.SetSetting(SettingsKeys.VnSyncDirectory, value);
    }

    public Guid? DefaultDestinationCollectionId
    {
        get => Guid.TryParse(global.GetSetting(SettingsKeys.DefaultDestinationCollectionId), out var id) ? id : null;
        set => global.SetSetting(SettingsKeys.DefaultDestinationCollectionId, value?.ToString("D") ?? "");
    }

    public ImportMode ImportMode
    {
        get => Enum.TryParse<ImportMode>(global.GetSetting(SettingsKeys.ImportMode), out var mode) ? mode : ImportMode.Move;
        set => global.SetSetting(SettingsKeys.ImportMode, value.ToString());
    }

    public bool KeepArchiveAfterExtract
    {
        get => bool.TryParse(global.GetSetting(SettingsKeys.KeepArchiveAfterExtract), out var keep) && keep;
        set => global.SetSetting(SettingsKeys.KeepArchiveAfterExtract, value ? "true" : "false");
    }

    public IReadOnlyDictionary<string, DateTimeOffset> WatchFoldersAddedAt
    {
        get
        {
            try
            {
                var stored = JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(
                    global.GetSetting(SettingsKeys.WatchFoldersAddedAt));
                return new Dictionary<string, DateTimeOffset>(stored ?? [], StringComparer.OrdinalIgnoreCase);
            }
            catch (JsonException)
            {
                return new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
            }
        }
        set => global.SetSetting(SettingsKeys.WatchFoldersAddedAt, JsonSerializer.Serialize(value));
    }

    public long MaxExtractBytes
    {
        get => (long.TryParse(global.GetSetting(SettingsKeys.MaxExtractSizeGb), out var gb) && gb > 0
            ? gb
            : SettingsKeys.DefaultMaxExtractSizeGb) * 1024L * 1024 * 1024;
        set => global.SetSetting(SettingsKeys.MaxExtractSizeGb, Math.Max(1, value / (1024L * 1024 * 1024)).ToString());
    }
}

/// <summary>Runs work on the UI thread (so observable collections bound to the UI change there).</summary>
public interface IUiDispatcher
{
    Task InvokeAsync(Action action);
}

public sealed class WpfUiDispatcher : IUiDispatcher
{
    public Task InvokeAsync(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action).Task;
    }
}
