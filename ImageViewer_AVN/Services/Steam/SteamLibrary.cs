using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ImageViewer_AVN.Services.Steam;

/// <summary>
/// Reads the Steam client's on-disk state: where Steam is installed, its library folders
/// (<c>steamapps/libraryfolders.vdf</c>) and each game's install manifest (<c>appmanifest_&lt;appid&gt;.acf</c>).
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
    public static List<string> GetLibraryFolders(string steamPath)
    {
        var folders = new List<string> { steamPath };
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
            var file = Path.Combine(library, "steamapps", $"appmanifest_{appId}.acf");
            if (!File.Exists(file)) continue;

            var appState = TryParseFile(file)?.Get("AppState") as VdfObject;
            if (appState == null) continue; // mid-write; the next poll reads it again

            return new SteamAppManifest(
                appId,
                appState.GetString("name") ?? "",
                (SteamAppState)appState.GetLong("StateFlags"),
                Path.Combine(library, "steamapps", "common", appState.GetString("installdir") ?? ""),
                appState.GetLong("BytesToDownload"),
                appState.GetLong("BytesDownloaded"),
                appState.GetLong("SizeOnDisk"));
        }

        return null;
    }

    private static VdfObject? TryParseFile(string path)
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
    long SizeOnDisk)
{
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
