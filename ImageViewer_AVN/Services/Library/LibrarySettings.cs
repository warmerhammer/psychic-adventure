using System.Text.Json;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.Services.ScrapingEngine;
using ImageViewer_AVN.Services.Steam;

namespace ImageViewer_AVN.Services.Library;

/// <summary><see cref="ILibrarySettings"/> and <see cref="ISteamSettings"/> over the app's settings (<see cref="GlobalContext"/>).</summary>
public sealed class LibrarySettings(GlobalContext global) : ILibrarySettings, ISteamSettings, IWishlistPageSettings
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

    // ---- Steam (ISteamSettings)

    public bool SteamLibraryEnabled
    {
        get => !bool.TryParse(global.GetSetting(SettingsKeys.SteamLibraryEnabled), out var on) || on;
        set => global.SetSetting(SettingsKeys.SteamLibraryEnabled, value ? "true" : "false");
    }

    public string? SteamPathOverride
    {
        get => global.GetSetting(SettingsKeys.SteamPath) is { Length: > 0 } path ? path : null;
        set => global.SetSetting(SettingsKeys.SteamPath, value?.Trim() ?? "");
    }

    public bool AutoAddNewSteamVns
    {
        get => bool.TryParse(global.GetSetting(SettingsKeys.SteamAutoAddNewVns), out var on) && on;
        set
        {
            if (value == AutoAddNewSteamVns) return;
            global.SetSetting(SettingsKeys.SteamAutoAddEnabledAt,
                value ? DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture) : "");
            global.SetSetting(SettingsKeys.SteamAutoAddNewVns, value ? "true" : "false");
        }
    }

    // ---- Wishlist page (IWishlistPageSettings)

    public bool HideOwnedOnWishlist
    {
        get => bool.TryParse(global.GetSetting(SettingsKeys.WishlistHideOwned), out var on) && on;
        set => global.SetSetting(SettingsKeys.WishlistHideOwned, value ? "true" : "false");
    }

    public DateTimeOffset? AutoAddEnabledAt =>
        AutoAddNewSteamVns && DateTimeOffset.TryParse(global.GetSetting(SettingsKeys.SteamAutoAddEnabledAt),
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var at)
            ? at
            : null;
}
