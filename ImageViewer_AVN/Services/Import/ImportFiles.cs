using System.IO;
using System.Text.RegularExpressions;

namespace ImageViewer_AVN.Services.Import;

public enum ImportFileKind
{
    /// <summary>A .zip, .7z or .rar to extract into the library.</summary>
    Archive,

    /// <summary>A program or installer (.exe, .msi). Listed so the user knows it arrived; never run or imported.</summary>
    Installer
}

/// <summary>Which downloaded files the Import Manager lists, and which it leaves alone.</summary>
public static partial class ImportFiles
{
    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase) { ".zip", ".7z", ".rar" };
    private static readonly HashSet<string> InstallerExtensions = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".msi" };

    /// <summary>Downloads still in progress, and temporary or lock files.</summary>
    private static readonly HashSet<string> PartialExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".crdownload", ".part", ".partial", ".tmp", ".opdownload", ".download"
    };

    /// <summary>The kind of file, or null when it isn't one the Import Manager lists.</summary>
    public static ImportFileKind? KindOf(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Length == 0 || IsPartialOrTemporary(name)) return null;
        var extension = Path.GetExtension(name);
        if (ArchiveExtensions.Contains(extension)) return ImportFileKind.Archive;
        if (InstallerExtensions.Contains(extension)) return ImportFileKind.Installer;
        return null;
    }

    /// <summary>
    /// Files the in-app browser may download: visual novel archives (.zip, .7z, .rar), including the volumes of a
    /// multi-part archive. Ren'Py, Godot and Unreal games are distributed in these archives; anything else (installers,
    /// documents, torrents) is cancelled.
    /// </summary>
    public static bool IsAllowedDownload(string fileName)
    {
        var name = Path.GetFileName(fileName);
        if (name.Length == 0) return false;
        return ArchiveExtensions.Contains(Path.GetExtension(name)) || MultiPartName().IsMatch(name);
    }

    /// <summary>A download in progress (.crdownload, .part, ...), a temporary file or an Office-style "~$" lock file.</summary>
    public static bool IsPartialOrTemporary(string fileName) =>
        fileName.StartsWith("~$", StringComparison.Ordinal) ||
        PartialExtensions.Contains(Path.GetExtension(fileName));

    /// <summary>
    /// True while a browser is still writing this file under a temporary name next to it. (Firefox keeps an empty
    /// placeholder with the final name beside "name.zip.part" until the download finishes.)
    /// </summary>
    public static bool HasPartialSibling(string path) =>
        PartialExtensions.Any(extension => File.Exists(path + extension));

    /// <summary>The short badge shown next to the name: ZIP, 7Z, RAR, EXE, MSI.</summary>
    public static string Badge(string path) => Path.GetExtension(path).TrimStart('.').ToUpperInvariant();

    /// <summary>
    /// True when the file is one volume of a multi-part archive (Name.part1.rar, Name.r00, Name.z01, Name.7z.001), or a
    /// .zip / .rar whose other volumes sit next to it. Those can't be imported one file at a time.
    /// </summary>
    public static bool IsMultiPartName(string path)
    {
        var name = Path.GetFileName(path);
        if (MultiPartName().IsMatch(name)) return true;

        var dir = Path.GetDirectoryName(path);
        var stem = Path.GetFileNameWithoutExtension(name);
        if (dir == null || !Directory.Exists(dir)) return false;
        var extension = Path.GetExtension(name).ToLowerInvariant();
        var sibling = extension switch
        {
            ".zip" => ".z01",
            ".rar" => ".r00",
            _ => null
        };
        return sibling != null && File.Exists(Path.Combine(dir, stem + sibling));
    }

    [GeneratedRegex(@"(\.part\d+\.rar|\.r\d{2}|\.z\d{2}|\.(7z|zip|rar)\.\d{3})$", RegexOptions.IgnoreCase)]
    private static partial Regex MultiPartName();
}

/// <summary>
/// Identifies one version of a file: the same path with a different size or time is a new download (a re-download of
/// an update), so a dismissal doesn't hide it.
/// </summary>
public readonly record struct ImportFingerprint
{
    public ImportFingerprint(string path, long size, DateTime modifiedUtc)
    {
        Path = System.IO.Path.GetFullPath(path);
        Size = size;
        ModifiedTicks = modifiedUtc.Ticks;
    }

    public string Path { get; }
    public long Size { get; }
    public long ModifiedTicks { get; }

    public static ImportFingerprint Of(FileInfo file) => new(file.FullName, file.Length, file.LastWriteTimeUtc);

    public bool Equals(ImportFingerprint other) =>
        string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase) && Size == other.Size &&
        ModifiedTicks == other.ModifiedTicks;

    public override int GetHashCode() =>
        HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Path), Size, ModifiedTicks);
}
