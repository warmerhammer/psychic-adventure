namespace ImageViewer_AVN.Services.Steam;

/// <summary>
/// Steam installs that aren't games: Steam's own runtimes and tools. They are never listed, not even under "Other Steam
/// games".
/// </summary>
public static class SteamAppFilter
{
    /// <summary>Known tool app ids (names can be localized or change, ids don't).</summary>
    private static readonly HashSet<long> ToolAppIds =
    [
        228980,  // Steamworks Common Redistributables
        250820,  // SteamVR
        1070560, // Steam Linux Runtime 1.0 (scout)
        1391110, // Steam Linux Runtime 2.0 (soldier)
        1628350, // Steam Linux Runtime 3.0 (sniper)
        1161040, // Proton BattlEye Runtime
        1826330  // Proton EasyAntiCheat Runtime
    ];

    /// <summary>Name prefixes of tools with many app ids (every Proton version, every runtime).</summary>
    private static readonly string[] ToolNamePrefixes =
    [
        "Steamworks Common Redistributables",
        "Proton ",
        "Steam Linux Runtime",
        "SteamVR"
    ];

    /// <summary>True for Steam's own runtimes and tools, which are never listed.</summary>
    public static bool IsTool(long appId, string? name)
    {
        if (ToolAppIds.Contains(appId)) return true;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();
        return trimmed.Equals("Proton", StringComparison.OrdinalIgnoreCase) ||
               ToolNamePrefixes.Any(p => trimmed.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }
}
