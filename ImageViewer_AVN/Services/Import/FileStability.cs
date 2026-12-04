using System.IO;

namespace ImageViewer_AVN.Services.Import;

/// <summary>
/// Decides when a downloaded file is finished: its size is the same across two checks a short time apart, it isn't
/// empty, no browser placeholder sits next to it, and it can be opened for exclusive reading (no program still has it
/// open for writing).
/// </summary>
public sealed class FileStability(TimeSpan? interval = null)
{
    public TimeSpan Interval { get; } = interval ?? TimeSpan.FromSeconds(2);

    /// <summary>One check: true when the file is complete now.</summary>
    public async Task<bool> IsCompleteAsync(string path, CancellationToken ct = default)
    {
        var first = SizeOf(path);
        if (first is null or 0) return false;
        await Task.Delay(Interval, ct);
        var second = SizeOf(path);
        return second == first && !ImportFiles.HasPartialSibling(path) && CanOpenExclusively(path);
    }

    /// <summary>
    /// Checks until the file is complete (true) or gone (false). Gives up after <paramref name="timeout"/> (default one
    /// hour, for very slow downloads), returning false.
    /// </summary>
    public async Task<bool> WaitUntilCompleteAsync(string path, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromHours(1));
        while (DateTime.UtcNow < deadline)
        {
            if (!File.Exists(path)) return false;
            if (await IsCompleteAsync(path, ct)) return true;
        }

        return false;
    }

    public static bool CanOpenExclusively(string path)
    {
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static long? SizeOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>
/// The "Mark of the Web": Windows records where a downloaded file came from in its Zone.Identifier alternate data
/// stream, and SmartScreen warns before such a program first runs. Programs extracted from a downloaded archive get the
/// archive's mark, so the warning still appears.
/// </summary>
public static class ZoneIdentifier
{
    private const string Stream = ":Zone.Identifier";

    /// <summary>Extensions that get the archive's mark: things Windows can run.</summary>
    public static readonly IReadOnlySet<string> RunnableExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".bat", ".cmd", ".com", ".scr", ".msi", ".ps1", ".vbs", ".js", ".hta", ".lnk"
    };

    /// <summary>The file's Zone.Identifier contents, or null when it has none (or the drive doesn't support streams).</summary>
    public static byte[]? Read(string path)
    {
        try
        {
            return File.Exists(path + Stream) ? File.ReadAllBytes(path + Stream) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    public static void Write(string path, byte[] zone) => File.WriteAllBytes(path + Stream, zone);
}
