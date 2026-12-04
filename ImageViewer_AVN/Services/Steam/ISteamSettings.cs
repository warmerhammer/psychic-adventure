namespace ImageViewer_AVN.Services.Steam;

/// <summary>The Steam library settings (keys in <c>SettingsKeys</c>; stored with the other app settings).</summary>
public interface ISteamSettings
{
    /// <summary>Completes once stored settings are loaded.</summary>
    Task Ready { get; }

    /// <summary>"Enable Steam library". Off hides every Steam UI; links in collections still show. Default on.</summary>
    bool SteamLibraryEnabled { get; set; }

    /// <summary>Steam's install folder chosen by the user, or null to find it in the registry.</summary>
    string? SteamPathOverride { get; set; }

    /// <summary>
    /// "Automatically add newly installed Steam VNs to the default collection". Default off. Turning it on stamps
    /// <see cref="AutoAddEnabledAt"/>, so only installs first seen after that are added.
    /// </summary>
    bool AutoAddNewSteamVns { get; set; }

    /// <summary>When <see cref="AutoAddNewSteamVns"/> was last turned on; null while it's off.</summary>
    DateTimeOffset? AutoAddEnabledAt { get; }
}
