using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ImageViewer_AVN.DataModels.Library;

/// <summary>
/// A Windows Internet Shortcut (.url) file: an INI file whose [InternetShortcut] section holds the URL. Edits touch only
/// the line they change, so everything else in the file (Steam's [InternetShortcut] section, its icon lines, the
/// [{000214A0-...}] property section) stays byte-for-byte the same, and Explorer still opens the shortcut.
/// </summary>
/// <remarks>
/// ANSI and UTF-8 files are decoded as Latin-1, which maps every byte to one char and back, so bytes outside ASCII
/// survive a rewrite untouched whatever the file's real code page is. A UTF-16 file (with BOM) is kept as UTF-16.
/// </remarks>
public sealed partial class InternetShortcut
{
    public const string ShortcutSection = "InternetShortcut";
    public const string LibrarySection = "VnLibrary";
    public const string LibraryIdKey = "Id";

    private static readonly Encoding Latin1 = Encoding.Latin1;
    private static readonly Encoding Utf16 = new UnicodeEncoding(bigEndian: false, byteOrderMark: false);

    private readonly bool _utf16;
    private readonly string _text;

    private InternetShortcut(string text, bool utf16)
    {
        _text = text;
        _utf16 = utf16;
    }

    public static InternetShortcut Parse(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return new InternetShortcut(Utf16.GetString(bytes, 2, bytes.Length - 2), utf16: true);
        return new InternetShortcut(Latin1.GetString(bytes), utf16: false);
    }

    /// <summary>The shortcut, or null when the file can't be read.</summary>
    public static InternetShortcut? TryRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return Parse(memory.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A new shortcut that opens <paramref name="url"/>, written the way Windows writes them.</summary>
    public static InternetShortcut Create(string url) =>
        new($"[{ShortcutSection}]\r\nURL={url}\r\n", utf16: false);

    public byte[] ToBytes()
    {
        if (!_utf16) return Latin1.GetBytes(_text);
        var body = Utf16.GetBytes(_text);
        var bytes = new byte[body.Length + 2];
        bytes[0] = 0xFF;
        bytes[1] = 0xFE;
        body.CopyTo(bytes, 2);
        return bytes;
    }

    public override string ToString() => _text;

    public string? Url => GetValue(ShortcutSection, "URL");

    /// <summary>The library id from the [VnLibrary] section, or null when missing or not a GUID.</summary>
    public Guid? LibraryId =>
        Guid.TryParse(GetValue(LibrarySection, LibraryIdKey), out var id) ? id : null;

    /// <summary>The Steam app id when the URL is steam://rungameid/&lt;appid&gt;, else null.</summary>
    public long? SteamAppId => TryParseSteamRunUrl(Url, out var appId) ? appId : null;

    public static string SteamRunUrl(long appId) => $"steam://rungameid/{appId.ToString(CultureInfo.InvariantCulture)}";

    public static bool TryParseSteamRunUrl(string? url, out long appId)
    {
        appId = 0;
        if (url == null) return false;
        var match = SteamRunPattern().Match(url.Trim());
        return match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out appId)
                             && appId > 0;
    }

    public InternetShortcut WithLibraryId(Guid id) =>
        WithValue(LibrarySection, LibraryIdKey, id.ToString("D"));

    // ---------------------------------------------------------------- INI access

    private readonly record struct Line(int Start, int Length, int EndWithNewline)
    {
        public int End => Start + Length;
    }

    private List<Line> SplitLines()
    {
        var lines = new List<Line>();
        var start = 0;
        while (start < _text.Length)
        {
            var newline = _text.IndexOf('\n', start);
            if (newline < 0)
            {
                lines.Add(new Line(start, _text.Length - start, _text.Length));
                break;
            }

            var length = newline - start;
            if (length > 0 && _text[newline - 1] == '\r') length--;
            lines.Add(new Line(start, length, newline + 1));
            start = newline + 1;
        }

        return lines;
    }

    private string LineText(Line line) => _text.Substring(line.Start, line.Length);

    private static string? SectionName(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[^1] == ']' ? trimmed[1..^1].Trim() : null;
    }

    private static bool IsKey(string line, string key, out string value)
    {
        value = "";
        var equals = line.IndexOf('=');
        if (equals < 0 || !string.Equals(line[..equals].Trim(), key, StringComparison.OrdinalIgnoreCase)) return false;
        value = line[(equals + 1)..].Trim();
        return true;
    }

    /// <summary>The first value of <paramref name="key"/> in the first section named <paramref name="section"/>.</summary>
    public string? GetValue(string section, string key)
    {
        var inSection = false;
        foreach (var line in SplitLines())
        {
            var text = LineText(line);
            if (SectionName(text) is { } name)
            {
                if (inSection) return null; // the section ended without the key
                inSection = string.Equals(name, section, StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inSection && IsKey(text, key, out var value)) return value;
        }

        return null;
    }

    /// <summary>
    /// A copy with <paramref name="key"/> set: the existing line is replaced, or a line is added after the section
    /// header, or the section is appended at the end of the file. Nothing else changes.
    /// </summary>
    public InternetShortcut WithValue(string section, string key, string value)
    {
        var newline = _text.Contains("\r\n") || !_text.Contains('\n') ? "\r\n" : "\n";
        var lines = SplitLines();
        Line? header = null;

        foreach (var line in lines)
        {
            var text = LineText(line);
            if (SectionName(text) is { } name)
            {
                if (header != null) break; // past the end of the section
                if (string.Equals(name, section, StringComparison.OrdinalIgnoreCase)) header = line;
                continue;
            }

            if (header != null && IsKey(text, key, out _))
                return new InternetShortcut(_text[..line.Start] + $"{key}={value}" + _text[line.End..], _utf16);
        }

        if (header is { } h)
        {
            // Insert after the header line (adding the header's missing newline if it is the last line).
            var insertAt = h.EndWithNewline;
            var lead = insertAt == h.End ? newline : "";
            return new InternetShortcut(_text[..insertAt] + lead + $"{key}={value}{newline}" + _text[insertAt..], _utf16);
        }

        var separator = _text.Length == 0 || _text.EndsWith('\n') ? "" : newline;
        return new InternetShortcut(_text + separator + $"[{section}]{newline}{key}={value}{newline}", _utf16);
    }

    [GeneratedRegex(@"^steam://rungameid/(\d+)/?$", RegexOptions.IgnoreCase)]
    private static partial Regex SteamRunPattern();
}
