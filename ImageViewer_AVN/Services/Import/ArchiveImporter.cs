using System.IO;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace ImageViewer_AVN.Services.Import;

/// <summary>An import that can't go ahead; <see cref="Exception.Message"/> says why, in words for the user.</summary>
public sealed class ImportProblemException(string message, Exception? inner = null) : Exception(message, inner);

public enum ArchiveDisposition
{
    Recycled,
    Kept,

    /// <summary>Copy mode: the archive stays where it was.</summary>
    LeftInPlace,

    /// <summary>It should have gone to the Recycle Bin but couldn't (it's kept; see the log).</summary>
    RecycleFailed
}

public sealed record ImportResult(LibraryEntry Entry, VnDetection Detection, ArchiveDisposition Archive);

/// <summary>
/// Imports a downloaded archive as a local visual novel:
/// <list type="number">
/// <item>extracts it into a staging folder inside the sync directory (same volume, so the final move is one rename),
/// rejecting entries that would land outside it, links, and more data than the size cap or the free space allows;</item>
/// <item>copies the archive's Mark of the Web to runnable files, and never runs anything;</item>
/// <item>uses a single top-level folder as the visual novel's folder, so there's no double nesting;</item>
/// <item>detects the engine and program, writes the sidecar and moves the folder into the collection;</item>
/// <item>recycles, keeps or leaves the archive, as the settings say.</item>
/// </list>
/// Password-protected and multi-part archives are refused with a reason. On failure or cancellation the staging folder
/// is deleted.
/// </summary>
public sealed class ArchiveImporter(
    LibraryService library,
    ILibrarySettings settings,
    IRecycleBin recycleBin,
    ILogger<ArchiveImporter>? logger = null)
{
    /// <summary>Free space left on the drive after an import, so it never fills the disk.</summary>
    public const long FreeSpaceReserve = 1L * 1024 * 1024 * 1024;

    private const int CopyBufferSize = 1024 * 1024;
    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;

    /// <summary>Free bytes on the drive holding <c>path</c>. Replaceable in tests.</summary>
    public Func<string, long> FreeSpace { get; init; } = path => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;

    public async Task<ImportResult> ImportAsync(string archivePath, Guid collectionId, IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        archivePath = Path.GetFullPath(archivePath);
        if (!File.Exists(archivePath)) throw new ImportProblemException("The file is no longer there.");
        if (ImportFiles.KindOf(archivePath) != ImportFileKind.Archive)
            throw new ImportProblemException("Only .zip, .7z and .rar archives can be imported.");
        if (ImportFiles.IsMultiPartName(archivePath))
            throw new ImportProblemException(
                "This is one part of a multi-part archive. Join the parts with an archive tool first, then import the result.");

        var staging = Path.Combine(library.EnsureStagingDirectory(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            await Task.Run(() => Extract(archivePath, staging, progress, ct), ct);
            ct.ThrowIfCancellationRequested();

            var (root, name) = ChooseRoot(staging, archivePath);
            var detection = VnDetector.Detect(root);
            var title = LibraryNames.GuessTitle(name);
            LibraryJson.Write(Path.Combine(root, VnSidecar.FileName), new VnSidecar
            {
                Id = Guid.NewGuid(),
                Title = title,
                Engine = detection.Engine == VNEngine.Unknown ? null : detection.Engine.ToString(),
                ExecutableRelativePath = detection.ExecutableRelativePath,
                ImportedAt = DateTimeOffset.Now
            });

            ct.ThrowIfCancellationRequested();
            var entry = await library.AddStagedEntryAsync(root, collectionId, title);
            DeleteQuietly(staging); // what's left when the visual novel was a subfolder (e.g. __MACOSX)
            progress?.Report(1);

            return new ImportResult(entry, detection, DisposeOfArchive(archivePath));
        }
        catch
        {
            DeleteQuietly(staging);
            throw;
        }
    }

    private void Extract(string archivePath, string staging, IProgress<double>? progress, CancellationToken ct)
    {
        var zone = ZoneIdentifier.Read(archivePath);
        var stagingRoot = Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        IArchive archive;
        try
        {
            archive = ArchiveFactory.OpenArchive(archivePath, new ReaderOptions());
        }
        catch (Exception e) when (IsPasswordProblem(e))
        {
            throw PasswordProtected(e);
        }
        catch (Exception e) when (e is SharpCompressException or InvalidOperationException or NotSupportedException or IOException)
        {
            throw new ImportProblemException("The archive couldn't be opened. It may be damaged or not fully downloaded.", e);
        }

        using (archive)
        {
            List<IArchiveEntry> entries;
            try
            {
                entries = archive.Entries.ToList();
                if (archive.IsEncrypted || entries.Any(e => e.IsEncrypted)) throw PasswordProtected(null);
                // (Not VolumeIndexLast: for 7z SharpCompress fills it with the entry number.)
                if (!archive.IsComplete || archive.Volumes.Count() > 1 || entries.Any(e => e.IsSplitAfter))
                    throw new ImportProblemException(
                        "This archive is split into several parts. Join the parts with an archive tool first, then import the result.");
            }
            catch (Exception e) when (IsPasswordProblem(e))
            {
                throw PasswordProtected(e);
            }

            // Check every name before writing anything, so a bad archive leaves nothing behind.
            foreach (var entry in entries) TargetPath(stagingRoot, entry);

            var declared = entries.Where(e => !e.IsDirectory).Sum(e => Math.Max(0, e.Size));
            CheckRoom(staging, declared);

            var budget = new WriteBudget(this, staging, settings.MaxExtractBytes, declared, progress);
            try
            {
                // Solid archives (and 7z) must be read front to back; others are read entry by entry.
                if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
                {
                    using var reader = archive.ExtractAllEntries();
                    while (reader.MoveToNextEntry())
                        WriteEntry(reader.Entry, stagingRoot, zone, budget, reader.WriteEntryTo, ct);
                }
                else
                {
                    foreach (var entry in entries)
                        WriteEntry(entry, stagingRoot, zone, budget, output =>
                        {
                            using var input = entry.OpenEntryStream();
                            input.CopyTo(output, CopyBufferSize);
                        }, ct);
                }
            }
            catch (Exception e) when (IsPasswordProblem(e))
            {
                throw PasswordProtected(e);
            }
            catch (Exception e) when (e is SharpCompressException or InvalidDataException or EndOfStreamException)
            {
                throw new ImportProblemException("The archive is damaged or incomplete, so it couldn't be extracted.", e);
            }
        }
    }

    private static void WriteEntry(IEntry entry, string stagingRoot, byte[]? zone, WriteBudget budget, Action<Stream> write,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = TargetPath(stagingRoot, entry);
        if (target == null) return;

        if (entry.IsDirectory)
        {
            Directory.CreateDirectory(target);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, CopyBufferSize))
        using (var counted = new CountingStream(output, budget, ct))
            write(counted);

        if (entry.LastModifiedTime is { } modified) TrySetTime(target, modified);
        if (zone != null && ZoneIdentifier.RunnableExtensions.Contains(Path.GetExtension(target)))
            ZoneIdentifier.Write(target, zone);
    }

    /// <summary>
    /// Where an entry goes inside the staging folder. Throws for a name that would end up outside it (zip-slip: "..",
    /// absolute paths, drive letters), uses a stream or device name, or is a link. Null for an entry to skip silently.
    /// </summary>
    private static string? TargetPath(string stagingRoot, IEntry entry)
    {
        var key = entry.Key ?? "";
        if (key.Length == 0) return null;
        if (!string.IsNullOrEmpty(entry.LinkTarget))
            throw Unsafe($"it contains a link (“{key}”), which could point outside the visual novel's folder");

        var relative = key.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(relative) || relative.Contains(':'))
            throw Unsafe($"“{key}” is an absolute path or names a stream");

        var full = Path.GetFullPath(Path.Combine(stagingRoot, relative));
        if (!full.StartsWith(stagingRoot, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(full + Path.DirectorySeparatorChar, stagingRoot, StringComparison.OrdinalIgnoreCase))
            throw Unsafe($"“{key}” would be written outside the import folder");

        foreach (var part in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            if (LibraryNames.IsReservedDeviceName(part))
                throw Unsafe($"“{key}” uses a name Windows reserves for devices");

        return full.Length + 1 == stagingRoot.Length ? null : full;
    }

    private static ImportProblemException Unsafe(string why) =>
        new($"This archive isn't safe to import: {why}. Nothing was imported.");

    private void CheckRoom(string staging, long bytes)
    {
        if (bytes > settings.MaxExtractBytes)
            throw new ImportProblemException(
                $"It would extract to {Size(bytes)}, more than the {Size(settings.MaxExtractBytes)} limit. Nothing was imported.");
        var free = FreeSpace(staging);
        if (bytes + FreeSpaceReserve > free)
            throw new ImportProblemException(
                $"Not enough free space: it needs {Size(bytes)} and the library drive has {Size(Math.Max(0, free - FreeSpaceReserve))} to spare.");
    }

    /// <summary>
    /// The folder that becomes the visual novel, and the name its title comes from. An archive holding one folder (and
    /// nothing else that matters) uses that folder; otherwise the extracted files themselves, named after the archive.
    /// </summary>
    private static (string Root, string Name) ChooseRoot(string staging, string archivePath)
    {
        static bool IsNoise(string name) =>
            name.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase) || name.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

        var dirs = Directory.GetDirectories(staging).Where(d => !IsNoise(Path.GetFileName(d))).ToList();
        var files = Directory.GetFiles(staging).Where(f => !IsNoise(Path.GetFileName(f))).ToList();
        if (dirs.Count + files.Count == 0) throw new ImportProblemException("The archive is empty.");

        if (dirs.Count == 1 && files.Count == 0) return (dirs[0], Path.GetFileName(dirs[0]));
        return (staging, Path.GetFileNameWithoutExtension(archivePath));
    }

    private ArchiveDisposition DisposeOfArchive(string archivePath)
    {
        if (settings.ImportMode == ImportMode.Copy) return ArchiveDisposition.LeftInPlace;
        if (settings.KeepArchiveAfterExtract) return ArchiveDisposition.Kept;
        try
        {
            recycleBin.Recycle(archivePath);
            return ArchiveDisposition.Recycled;
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Couldn't send {Archive} to the Recycle Bin", archivePath);
            return ArchiveDisposition.RecycleFailed;
        }
    }

    private static bool IsPasswordProblem(Exception e) =>
        e is CryptographicException ||
        e.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
        e.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase);

    private static ImportProblemException PasswordProtected(Exception? inner) =>
        new("This archive is password-protected. Extract it with an archive tool and the password, then add the folder to the library.", inner);

    private static void TrySetTime(string path, DateTime modified)
    {
        try
        {
            File.SetLastWriteTime(path, modified);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
    }

    private void DeleteQuietly(string path)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (attempt == 4) _logger.LogWarning(e, "Couldn't delete staging folder {Path}", path);
                else Thread.Sleep(200);
            }
        }
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.#} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.#} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.#} KB",
        _ => $"{bytes} bytes"
    };

    /// <summary>
    /// Counts bytes as they're written, stopping the import when it passes the size cap (the archive's own sizes can
    /// lie) or the drive runs low, and reports progress.
    /// </summary>
    private sealed class WriteBudget(ArchiveImporter owner, string staging, long cap, long declared, IProgress<double>? progress)
    {
        private const long FreeSpaceCheckEvery = 256L * 1024 * 1024;
        private long _written;
        private long _nextFreeSpaceCheck = FreeSpaceCheckEvery;
        private double _lastReported = -1;

        public void Add(long count)
        {
            _written += count;
            if (_written > cap)
                throw new ImportProblemException(
                    $"It extracts to more than the {Size(cap)} limit, so it was stopped. Nothing was imported.");

            if (_written >= _nextFreeSpaceCheck)
            {
                _nextFreeSpaceCheck = _written + FreeSpaceCheckEvery;
                if (owner.FreeSpace(staging) < FreeSpaceReserve)
                    throw new ImportProblemException("The library drive is almost full, so the import was stopped. Nothing was imported.");
            }

            if (progress == null || declared <= 0) return;
            var fraction = Math.Min(0.99, (double)_written / declared);
            if (fraction - _lastReported < 0.005) return;
            _lastReported = fraction;
            progress.Report(fraction);
        }
    }

    private sealed class CountingStream(Stream inner, WriteBudget budget, CancellationToken ct) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ct.ThrowIfCancellationRequested();
            budget.Add(buffer.Length);
            inner.Write(buffer);
        }

        public override void WriteByte(byte value) => Write([value]);
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
