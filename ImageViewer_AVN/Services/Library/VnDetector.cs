using System.IO;
using System.Text;
using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.Services.Library;

/// <summary>What a visual novel's folder holds: its engine and the program that starts it.</summary>
/// <param name="ExecutableRelativePath">Relative to the folder. An HTML visual novel's is its index.html.</param>
public sealed record VnDetection(VNEngine Engine, string? ExecutableRelativePath);

/// <summary>
/// Reads a visual novel's folder (and one level below it, since archives often extract to "Name-1.0-pc/Name-1.0-pc/")
/// to find its engine and main program. Only looks at file names and, for Godot, the last bytes of a program; never
/// runs anything.
/// </summary>
public static class VnDetector
{
    /// <summary>The engine and program of the visual novel in <paramref name="folder"/>.</summary>
    public static VnDetection Detect(string folder)
    {
        if (!Directory.Exists(folder)) return new VnDetection(VNEngine.Unknown, null);

        var exe = SuggestExecutable(folder);
        if (exe != null)
        {
            var engine = DetectEngine(exe) ?? EngineOfFolder(Path.GetDirectoryName(exe)!) ?? EngineOfFolder(folder);
            return new VnDetection(engine ?? VNEngine.Unknown, Path.GetRelativePath(folder, exe));
        }

        // No program: an HTML visual novel opens its index.html.
        foreach (var (dir, _) in RootAndChildren(folder))
        {
            var index = Path.Combine(dir, "index.html");
            if (File.Exists(index))
                return new VnDetection(EngineOfFolder(dir) is VNEngine.TyranoBuilder ? VNEngine.TyranoBuilder : VNEngine.Html,
                    Path.GetRelativePath(folder, index));
        }

        return new VnDetection(EngineOfFolder(folder) ?? VNEngine.Unknown, null);
    }

    /// <summary>
    /// The most likely program: one that belongs to a recognised engine first, then one named like the folder, then
    /// the shallowest, skipping installers and helpers (crash handlers, redistributables, uninstallers).
    /// </summary>
    public static string? SuggestExecutable(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        var folderKey = NameKey(Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)));

        return RootAndChildren(folder)
            .SelectMany(d => SafeFiles(d.Dir, "*.exe").Select(exe => (Path: exe, d.Depth)))
            .Where(c => !IsHelper(Path.GetFileNameWithoutExtension(c.Path)))
            .Select(c => (c.Path, c.Depth, Engine: EngineOfProgram(c.Path), Name: NameKey(Path.GetFileNameWithoutExtension(c.Path))))
            .OrderByDescending(c => c.Engine != null)
            .ThenByDescending(c => c.Name.Length > 0 && (folderKey.StartsWith(c.Name, StringComparison.Ordinal) ||
                                                         c.Name.StartsWith(folderKey, StringComparison.Ordinal)))
            .ThenBy(c => c.Depth)
            .ThenBy(c => c.Path.EndsWith("-32.exe", StringComparison.OrdinalIgnoreCase))
            .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .Select(c => c.Path)
            .FirstOrDefault();
    }

    /// <summary>The engine a program belongs to, from the files next to it; null when it can't tell.</summary>
    public static VNEngine? DetectEngine(string exe) =>
        EngineOfProgram(exe) ?? (EngineOfFolder(Path.GetDirectoryName(exe)!) is { } engine and not VNEngine.Html ? engine : null);

    /// <summary>
    /// An engine identified by this program's own name or contents (Name.exe next to Name.py / Name.pck / Name_Data),
    /// which marks it as the main program rather than a tool that happens to sit in the same folder.
    /// </summary>
    private static VNEngine? EngineOfProgram(string exe)
    {
        var dir = Path.GetDirectoryName(exe)!;
        var stem = Path.Combine(dir, Path.GetFileNameWithoutExtension(exe));
        if (stem.EndsWith("-32", StringComparison.OrdinalIgnoreCase)) stem = stem[..^3];

        if (File.Exists(stem + ".py")) return VNEngine.RenPy;
        if (File.Exists(stem + ".pck") || HasEmbeddedGodotPack(exe)) return VNEngine.Godot;
        if (Directory.Exists(stem + "_Data") && File.Exists(Path.Combine(dir, "UnityPlayer.dll"))) return VNEngine.Unity;
        return null;
    }

    /// <summary>The engine whose files are in this folder (not counting ones identified by a program's name).</summary>
    private static VNEngine? EngineOfFolder(string dir)
    {
        bool HasDir(params string[] parts) => Directory.Exists(Path.Combine([dir, .. parts]));
        bool HasFile(params string[] parts) => File.Exists(Path.Combine([dir, .. parts]));
        bool Any(string pattern) => SafeFiles(dir, pattern).Any();

        if (HasDir("renpy") || (HasDir("game") && (SafeFiles(Path.Combine(dir, "game"), "*.rpa").Any() ||
                                                    SafeFiles(Path.Combine(dir, "game"), "*.rpy").Any() ||
                                                    SafeFiles(Path.Combine(dir, "game"), "*.rpyc").Any())))
            return VNEngine.RenPy;
        if (Any("*.pck")) return VNEngine.Godot;
        if (File.Exists(Path.Combine(dir, "UnityPlayer.dll")) && SafeDirectories(dir).Any(d => d.EndsWith("_Data", StringComparison.OrdinalIgnoreCase)))
            return VNEngine.Unity;
        if (HasFile("js", "rmmz_core.js") || HasFile("www", "js", "rmmz_core.js")) return VNEngine.RpgMakerMZ;
        if (HasDir("www") || HasFile("js", "rpg_core.js")) return VNEngine.RpgMakerMV;
        if (Any("*.rgss3a")) return VNEngine.RpgMakerVXAce;
        if (HasDir("tyrano") || HasDir("resources", "app", "tyrano") || HasDir("data", "tyrano")) return VNEngine.TyranoBuilder;
        if (Any("*.xp3")) return VNEngine.KiriKiri;
        if (HasFile("index.html") && !Any("*.exe")) return VNEngine.Html;
        return null;
    }

    /// <summary>
    /// Godot can append its data pack to the program: the file then ends with the pack's size and the magic "GDPC".
    /// </summary>
    private static bool HasEmbeddedGodotPack(string exe)
    {
        try
        {
            using var stream = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < 12) return false;
            stream.Seek(-4, SeekOrigin.End);
            Span<byte> magic = stackalloc byte[4];
            stream.ReadExactly(magic);
            return magic.SequenceEqual("GDPC"u8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IEnumerable<(string Dir, int Depth)> RootAndChildren(string folder)
    {
        yield return (folder, 0);
        foreach (var dir in SafeDirectories(folder)) yield return (dir, 1);
    }

    /// <summary>Letters and digits only, lower case: "My_Game-1.0-pc" and "MyGame" compare as "mygame10pc" / "mygame".</summary>
    private static string NameKey(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name)
            if (char.IsLetter(c)) builder.Append(char.ToLowerInvariant(c));
            else if (char.IsDigit(c)) builder.Append(c);
        return builder.ToString();
    }

    private static IEnumerable<string> SafeFiles(string dir, string pattern)
    {
        try
        {
            return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static IEnumerable<string> SafeDirectories(string dir)
    {
        try
        {
            return Directory.GetDirectories(dir).Where(d => !Path.GetFileName(d).StartsWith('.'));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>How an engine (as stored in a sidecar) is shown: "Ren'Py", "RPG Maker MV", "HTML".</summary>
    public static string DisplayName(string engine) => engine switch
    {
        nameof(VNEngine.RenPy) => "Ren'Py",
        nameof(VNEngine.RpgMakerMV) => "RPG Maker MV",
        nameof(VNEngine.RpgMakerMZ) => "RPG Maker MZ",
        nameof(VNEngine.RpgMakerVXAce) => "RPG Maker VX Ace",
        nameof(VNEngine.Html) => "HTML",
        _ => engine
    };

    private static readonly string[] HelperNames =
    [
        "unins", "crashhandler", "notification_helper", "redist", "vcredist", "dxwebsetup", "dxsetup", "setup",
        "installer", "nwjc", "payload", "zsync"
    ];

    private static bool IsHelper(string name)
    {
        var key = name.Replace("_", "").Replace("-", "").ToLowerInvariant();
        return HelperNames.Any(h => key.Contains(h.Replace("_", ""), StringComparison.Ordinal)) ||
               key is "python" or "pythonw" or "zsyncmake";
    }
}
