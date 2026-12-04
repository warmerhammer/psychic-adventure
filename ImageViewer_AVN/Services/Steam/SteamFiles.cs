using System.IO;
using System.Text;

namespace ImageViewer_AVN.Services.Steam;

/// <summary>
/// Reads the Steam client's files: its library folders (<c>steamapps/libraryfolders.vdf</c>) and each game's install
/// manifest (<c>appmanifest_&lt;appid&gt;.acf</c>). Read-only: nothing in a Steam folder is ever written. Finding Steam
/// itself (the registry) is in <c>SteamLibrary</c>.
/// </summary>
public static class SteamFiles
{
    public const string ManifestPattern = "appmanifest_*.acf";

    /// <summary>Every Steam library folder (the main install plus any added on other drives).</summary>
    public static List<string> GetLibraryFolders(string steamPath)
    {
        var folders = new List<string> { Path.GetFullPath(steamPath) };
        var vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        var root = TryParseFile(vdfPath);
        if (root?.Get("libraryfolders") is not VdfObject libraries) return folders;

        // New format: "0" { "path" "D:\\SteamLibrary" ... }. Old format: "1" "D:\\SteamLibrary".
        foreach (var (_, value) in libraries.Children)
        {
            var path = value switch
            {
                VdfObject entry => entry.GetString("path"),
                string s => s,
                _ => null
            };
            if (string.IsNullOrWhiteSpace(path)) continue;
            path = Path.GetFullPath(path);
            if (Directory.Exists(path) && !folders.Contains(path, StringComparer.OrdinalIgnoreCase))
                folders.Add(path);
        }

        return folders;
    }

    /// <summary>The app's manifest from whichever library holds it, or null when it isn't installed or queued.</summary>
    public static SteamAppManifest? FindManifest(IEnumerable<string> libraryFolders, int appId)
    {
        foreach (var library in libraryFolders)
        {
            var manifest = ReadManifest(Path.Combine(library, "steamapps", $"appmanifest_{appId}.acf"), library);
            if (manifest != null) return manifest;
        }

        return null;
    }

    /// <summary>
    /// Every app manifest in one library folder (installed or not; see <see cref="SteamAppManifest.IsInstalled"/>).
    /// Files that can't be read right now (Steam mid-write) are skipped; the next read picks them up.
    /// </summary>
    public static List<SteamAppManifest> ReadManifests(string libraryFolder)
    {
        var result = new List<SteamAppManifest>();
        var steamapps = Path.Combine(libraryFolder, "steamapps");
        if (!Directory.Exists(steamapps)) return result;

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(steamapps, ManifestPattern).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return result;
        }

        foreach (var file in files)
            if (ReadManifest(file, libraryFolder) is { } manifest)
                result.Add(manifest);
        return result;
    }

    /// <summary>One manifest, or null when the file is missing, locked, half-written or has no usable app id.</summary>
    public static SteamAppManifest? ReadManifest(string file, string libraryFolder)
    {
        var appState = TryParseFile(file)?.Get("AppState") as VdfObject;
        if (appState == null) return null;

        var appId = appState.GetLong("appid");
        if (appId <= 0 && !TryAppIdFromFileName(file, out appId)) return null;
        if (appId > int.MaxValue) return null;

        var installDir = appState.GetString("installdir") ?? "";
        return new SteamAppManifest(
            (int)appId,
            appState.GetString("name") ?? "",
            (SteamAppState)appState.GetLong("StateFlags"),
            Path.Combine(libraryFolder, "steamapps", "common", installDir),
            appState.GetLong("BytesToDownload"),
            appState.GetLong("BytesDownloaded"),
            appState.GetLong("SizeOnDisk"),
            libraryFolder);
    }

    /// <summary>"appmanifest_1234.acf" gives 1234.</summary>
    public static bool TryAppIdFromFileName(string file, out long appId)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        appId = 0;
        return name.StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase) &&
               long.TryParse(name["appmanifest_".Length..], out appId) && appId > 0;
    }

    internal static VdfObject? TryParseFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            // Steam rewrites these files while running; share read/write so we never block it.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return VdfParser.Parse(reader.ReadToEnd());
        }
        catch (Exception)
        {
            return null; // locked or half-written
        }
    }
}

/// <summary>Steam's own URLs: run, install, store page. Opened through the shell; Steam handles steam:// links.</summary>
public static class SteamUrls
{
    public static string Run(long appId) => DataModels.Library.InternetShortcut.SteamRunUrl(appId);
    public static string Install(long appId) => $"steam://install/{appId}";
    public static string StorePage(long appId) => $"https://store.steampowered.com/app/{appId}";
}

/// <summary>Bits of an app manifest's <c>StateFlags</c>.</summary>
[Flags]
public enum SteamAppState : long
{
    None = 0,
    Invalid = 1,
    UpdateRequired = 2,
    FullyInstalled = 4,
    UpdateRunning = 256,
    UpdatePaused = 512,
    UpdateStarted = 1024,
    Uninstalling = 2048,
    Downloading = 1048576,
    Staging = 2097152,
    Committing = 4194304
}

/// <summary>What one <c>appmanifest_&lt;appid&gt;.acf</c> says about an install.</summary>
public record SteamAppManifest(
    int AppId,
    string Name,
    SteamAppState State,
    string InstallFolder,
    long BytesToDownload,
    long BytesDownloaded,
    long SizeOnDisk,
    string LibraryFolder = "")
{
    /// <summary>
    /// Installed, for the library: the FullyInstalled flag (4) is set. An update in progress doesn't change that (the
    /// game is still on disk); see <see cref="IsFullyInstalled"/> for "ready, nothing pending".
    /// </summary>
    public bool IsInstalled => State.HasFlag(SteamAppState.FullyInstalled);

    private const SteamAppState Busy = SteamAppState.UpdateRequired | SteamAppState.UpdateRunning |
                                       SteamAppState.UpdatePaused | SteamAppState.UpdateStarted |
                                       SteamAppState.Uninstalling | SteamAppState.Downloading |
                                       SteamAppState.Staging | SteamAppState.Committing;

    /// <summary>Installed and not mid-update, and the game folder is on disk.</summary>
    public bool IsFullyInstalled =>
        State.HasFlag(SteamAppState.FullyInstalled) && (State & Busy) == 0 && Directory.Exists(InstallFolder);

    public bool IsPaused => State.HasFlag(SteamAppState.UpdatePaused);
}

/// <summary>A KeyValues object: ordered children whose values are strings or nested objects. Keys ignore case.</summary>
public sealed class VdfObject
{
    public List<(string Key, object Value)> Children { get; } = [];

    public object? Get(string key) =>
        Children.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    public string? GetString(string key) => Get(key) as string;

    public long GetLong(string key) => long.TryParse(GetString(key), out var v) ? v : 0;
}

/// <summary>Parser for Valve's text KeyValues format (.vdf / .acf).</summary>
public static class VdfParser
{
    public static VdfObject Parse(string text)
    {
        var pos = 0;
        return ParseObject(text, ref pos, topLevel: true);
    }

    private static VdfObject ParseObject(string text, ref int pos, bool topLevel)
    {
        var obj = new VdfObject();
        while (true)
        {
            SkipWhitespaceAndComments(text, ref pos);
            if (pos >= text.Length)
            {
                if (topLevel) return obj;
                throw new FormatException("Unexpected end of VDF");
            }

            if (text[pos] == '}')
            {
                pos++;
                return obj;
            }

            var key = ReadToken(text, ref pos);
            SkipWhitespaceAndComments(text, ref pos);
            if (pos >= text.Length) throw new FormatException("Missing VDF value");

            if (text[pos] == '{')
            {
                pos++;
                obj.Children.Add((key, ParseObject(text, ref pos, topLevel: false)));
            }
            else
            {
                obj.Children.Add((key, ReadToken(text, ref pos)));
            }
        }
    }

    private static string ReadToken(string text, ref int pos)
    {
        var sb = new StringBuilder();
        if (text[pos] == '"')
        {
            pos++;
            while (pos < text.Length && text[pos] != '"')
            {
                if (text[pos] == '\\' && pos + 1 < text.Length)
                {
                    pos++;
                    sb.Append(text[pos] switch { 'n' => '\n', 't' => '\t', _ => text[pos] });
                }
                else
                {
                    sb.Append(text[pos]);
                }
                pos++;
            }
            if (pos >= text.Length) throw new FormatException("Unterminated VDF string");
            pos++; // closing quote
        }
        else
        {
            while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && text[pos] is not ('{' or '}' or '"'))
                sb.Append(text[pos++]);
        }

        return sb.ToString();
    }

    private static void SkipWhitespaceAndComments(string text, ref int pos)
    {
        while (pos < text.Length)
        {
            if (char.IsWhiteSpace(text[pos]))
                pos++;
            else if (text[pos] == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
                while (pos < text.Length && text[pos] != '\n') pos++;
            else
                return;
        }
    }
}
