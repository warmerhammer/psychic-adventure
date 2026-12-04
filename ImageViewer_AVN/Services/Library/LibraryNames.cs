using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ImageViewer_AVN.Services.Library;

/// <summary>File and folder names for collections and entries: invalid characters, reserved names and collisions.</summary>
public static partial class LibraryNames
{
    /// <summary>
    /// Characters Windows doesn't allow in a file name: the same set <see cref="Path.GetInvalidFileNameChars"/> returns
    /// on Windows, listed here so the rules don't change on other systems (on Linux it returns only '/' and '\0').
    /// </summary>
    private static readonly HashSet<char> Invalid =
        [.. Enumerable.Range(0, 32).Select(i => (char)i), '"', '<', '>', '|', ':', '*', '?', '\\', '/'];

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>Longest name used, leaving room for " (99)", the extension and a deep sync directory.</summary>
    private const int MaxLength = 120;

    /// <summary>True for CON, PRN, AUX, NUL, COM1..9, LPT1..9, with or without an extension.</summary>
    public static bool IsReservedDeviceName(string name) => Reserved.Contains(name.Split('.')[0].TrimEnd(' '));

    /// <summary>
    /// A valid Windows file name for <paramref name="name"/>: invalid characters dropped (":" and "/" become " - "),
    /// trailing dots and spaces trimmed, reserved device names suffixed. Throws when nothing usable is left.
    /// </summary>
    public static string Sanitize(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name.Trim())
        {
            if (c is ':' or '/' or '\\' or '|') builder.Append(" - ");
            else if (!Invalid.Contains(c)) builder.Append(c);
        }

        var clean = MultiSpace().Replace(builder.ToString(), " ").Trim().TrimEnd('.', ' ');
        while (clean.StartsWith('.')) clean = clean[1..].TrimStart(); // a leading dot would hide it like our own files
        if (clean.Length > MaxLength) clean = clean[..MaxLength].TrimEnd('.', ' ');
        if (clean.Length == 0) throw new ArgumentException("The name has no usable characters.", nameof(name));

        var stem = clean.Split('.')[0];
        if (Reserved.Contains(stem)) clean = "_" + clean;
        return clean;
    }

    /// <summary>
    /// Why <paramref name="name"/> isn't a usable folder name as typed, or null when it is. Unlike <see cref="Sanitize"/>
    /// this doesn't fix anything: it's for telling the user while they type.
    /// </summary>
    public static string? Validate(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return "Enter a name.";

        var bad = trimmed.Where(Invalid.Contains).Distinct().ToList();
        if (bad.Count > 0)
            return bad.All(c => !char.IsControl(c))
                ? $"A name can't contain {string.Join(" ", bad)}"
                : "A name can't contain control characters.";

        if (trimmed.StartsWith('.')) return "A name can't start with a dot.";
        if (trimmed.EndsWith('.')) return "A name can't end with a dot.";
        if (trimmed.Length > MaxLength) return $"Use at most {MaxLength} characters.";
        if (Reserved.Contains(trimmed.Split('.')[0])) return $"“{trimmed}” is reserved by Windows.";
        return null;
    }

    /// <summary>
    /// <paramref name="baseName"/> + <paramref name="extension"/> in <paramref name="directory"/>, with " (2)", " (3)"...
    /// added when that file or folder exists. <paramref name="self"/> (the item being renamed) doesn't count as a
    /// collision, so a case-only rename keeps its name.
    /// </summary>
    public static string UniquePath(string directory, string baseName, string extension = "", string? self = null)
    {
        for (var n = 1; ; n++)
        {
            var candidate = Path.Combine(directory, (n == 1 ? baseName : $"{baseName} ({n})") + extension);
            var taken = File.Exists(candidate) || Directory.Exists(candidate);
            if (!taken || (self != null && string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(self),
                    StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
    }

    /// <summary>
    /// A readable title from a visual novel's folder name: "Some_Game-0.5.2-pc" gives "Some Game". Falls back to the
    /// folder name when the clean-up leaves nothing.
    /// </summary>
    public static string GuessTitle(string folderName)
    {
        var title = folderName;
        title = Brackets().Replace(title, " ");
        title = PlatformSuffix().Replace(title, "");
        title = VersionSuffix().Replace(title, "");
        if (!title.Contains(' ')) title = WordDot().Replace(title.Replace('_', ' '), " "); // keep "1.0"
        title = title.Replace('_', ' ');
        title = MultiSpace().Replace(title, " ").Trim(' ', '-', '.');
        return title.Length > 0 ? title : folderName;
    }

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultiSpace();

    [GeneratedRegex(@"(?<!\d)\.|\.(?!\d)")]
    private static partial Regex WordDot();

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"[-_ ](pc|win|windows|win64|win32|linux|mac|market|android)$", RegexOptions.IgnoreCase)]
    private static partial Regex PlatformSuffix();

    // "-0.5.2", " v1.2a", "_1.0-final": a separator, an optional v, digits with at least one dot, a release word.
    [GeneratedRegex(@"[-_ ]+v?\d+(\.\d+)+[a-z]?([-_ .]?(final|fix|beta|alpha|public|patreon))*$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionSuffix();
}
