using System.IO;

namespace ImageViewer_AVN.Data.Enums;

/// <summary>
/// Settings stored as key/value rows (UserSettingValues in schema.sql), read and written through
/// <c>GlobalContext.GetSetting</c> / <c>SetSetting</c> like the older settings.
/// </summary>
public static class SettingsKeys
{
    /// <summary>JSON array of folders browsers download into (inputs). Default: the user's Downloads folder.</summary>
    public const string WatchFolders = "WatchFolders";

    /// <summary>The library root: &lt;VnSyncDirectory&gt;/&lt;Collection&gt;/&lt;entry&gt;.</summary>
    public const string VnSyncDirectory = "VnSyncDirectory";

    /// <summary>Collection id imports go to. Empty means "Read Later" (resolved by id at runtime).</summary>
    public const string DefaultDestinationCollectionId = "DefaultDestinationCollectionId";

    /// <summary>"Move" or "Copy" (<see cref="Enums.ImportMode"/>).</summary>
    public const string ImportMode = "ImportMode";

    /// <summary>"true" keeps the archive after extracting; "false" sends it to the Recycle Bin.</summary>
    public const string KeepArchiveAfterExtract = "KeepArchiveAfterExtract";

    /// <summary>
    /// JSON object: watch folder → when it was added (ISO 8601). Only files that arrive after that are picked up
    /// automatically, so adding a folder doesn't list every old download in it.
    /// </summary>
    public const string WatchFoldersAddedAt = "WatchFoldersAddedAt";

    /// <summary>Largest total an archive may extract to, in GB (a guard against archive bombs).</summary>
    public const string MaxExtractSizeGb = "MaxExtractSizeGb";

    public const int DefaultMaxExtractSizeGb = 50;

    /// <summary>"true" (default) shows the Steam library; "false" hides every Steam UI (links in collections stay).</summary>
    public const string SteamLibraryEnabled = "SteamLibraryEnabled";

    /// <summary>Steam's install folder chosen by the user. Empty: found in the registry.</summary>
    public const string SteamPath = "SteamPath";

    /// <summary>"true" adds newly installed Steam visual novels to the default collection. Default "false".</summary>
    public const string SteamAutoAddNewVns = "SteamAutoAddNewVns";

    /// <summary>When auto-add was turned on (ISO 8601); only installs first seen after that are added.</summary>
    public const string SteamAutoAddEnabledAt = "SteamAutoAddEnabledAt";

    /// <summary>"true" hides visual novels already in the library from the Wishlist page. Default "false".</summary>
    public const string WishlistHideOwned = "WishlistHideOwned";

    /// <summary>"true" keeps the store browser's filter row open (the filters toggle) until the user turns it off.</summary>
    public const string StoreFiltersOpen = "StoreFiltersOpen";

    public static string DownloadsFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>Used when there is no sync directory and no old "Import destination" to migrate.</summary>
    public static string DefaultSyncDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Visual Novels");

    /// <summary>Every key with its default value.</summary>
    public static IReadOnlyDictionary<string, string> Defaults => new Dictionary<string, string>
    {
        [WatchFolders] = System.Text.Json.JsonSerializer.Serialize(new[] { DownloadsFolder }),
        [VnSyncDirectory] = "",
        [DefaultDestinationCollectionId] = "",
        [ImportMode] = nameof(Enums.ImportMode.Move),
        [KeepArchiveAfterExtract] = "false",
        [WatchFoldersAddedAt] = "{}",
        [MaxExtractSizeGb] = DefaultMaxExtractSizeGb.ToString(),
        [SteamLibraryEnabled] = "true",
        [SteamPath] = "",
        [SteamAutoAddNewVns] = "false",
        [SteamAutoAddEnabledAt] = "",
        [WishlistHideOwned] = "false",
        [StoreFiltersOpen] = "false"
    };
}

public enum ImportMode
{
    Move,
    Copy
}
