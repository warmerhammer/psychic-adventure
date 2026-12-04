using System.IO;
using Microsoft.Win32;

namespace ImageViewer_AVN.Services.Steam;

/// <summary>
/// Where the Steam client is installed, from the Windows registry. Reading Steam's files (library folders and app
/// manifests) is in <see cref="SteamFiles"/>, which doesn't need Windows.
/// </summary>
public static class SteamLibrary
{
    /// <summary>Steam's install folder from the registry, or null when Steam isn't installed.</summary>
    public static string? FindSteamPath()
    {
        try
        {
            var path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                       ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            if (string.IsNullOrWhiteSpace(path)) return null;
            path = Path.GetFullPath(path.Replace('/', Path.DirectorySeparatorChar));
            return Directory.Exists(path) ? path : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Every Steam library folder (the main install plus any added on other drives).</summary>
    public static List<string> GetLibraryFolders(string steamPath) => SteamFiles.GetLibraryFolders(steamPath);

    /// <summary>The app's manifest from whichever library holds it, or null when it isn't installed or queued.</summary>
    public static SteamAppManifest? FindManifest(IEnumerable<string> libraryFolders, int appId) =>
        SteamFiles.FindManifest(libraryFolders, appId);
}
