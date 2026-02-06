using System.IO;
using ImageViewer.DataModels;
using ImageViewer.DataModels.Browser;
using ImageViewer.Interfaces;
using ImageViewer.Services;

namespace ImageViewer.Repos;

public class ImportRepo
{
    private HashSet<string> _allowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cbz", ".zip", ".pdf", ".torrent"
    };

    public static bool LooksLikeTorrent(string path)
        => string.Equals(Path.GetExtension(path), ".torrent", StringComparison.OrdinalIgnoreCase);

    public async Task TryImportFile(string path)
    {
        if (LooksLikeTorrent(path))
        {
            var metaData = ReadMetadata(path);
            Console.WriteLine(metaData);
        }
    }

    private TorrentMetadata ReadMetadata(string torrentPath)
    {
        if (!LooksLikeTorrent(torrentPath))
            throw new ArgumentException("Not a .torrent file.", nameof(torrentPath));

        var bytes = File.ReadAllBytes(torrentPath);

        var decoder = new BencodeDecoder(bytes);
        var root = decoder.ReadValue();

        if (root is not BDict dict)
            throw new InvalidDataException("Invalid torrent: root is not a dictionary.");

        // Trackers: "announce" (string) and/or "announce-list" (list of list of strings)
        var trackers = new List<string>();

        if (dict.TryGetString("announce", out var announce) && !string.IsNullOrWhiteSpace(announce))
            trackers.Add(announce);

        if (dict.TryGetValue("announce-list", out var al) && al is BList tiers)
        {
            foreach (var tier in tiers.Values.OfType<BList>())
            {
                foreach (var tr in tier.Values.OfType<BString>())
                {
                    var s = tr.AsUtf8String();
                    if (!string.IsNullOrWhiteSpace(s))
                        trackers.Add(s);
                }
            }
        }

        trackers = trackers.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // created by, creation date
        dict.TryGetString("created by", out var createdBy);

        DateTimeOffset? creationDate = null;
        if (dict.TryGetInt64("creation date", out var unixSeconds))
            creationDate = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToUniversalTime();

        // info dictionary is mandatory
        if (!dict.TryGetValue("info", out var infoVal) || infoVal is not BDict info)
            throw new InvalidDataException("Invalid torrent: missing 'info' dictionary.");

        info.TryGetString("name", out var name);
        name ??= Path.GetFileNameWithoutExtension(torrentPath);

        int? pieceLength = null;
        if (info.TryGetInt64("piece length", out var pl) && pl <= int.MaxValue && pl > 0)
            pieceLength = (int)pl;

        int? pieceCount = null;
        if (info.TryGetValue("pieces", out var piecesVal) && piecesVal is BString piecesBytes)
        {
            // 'pieces' is a concatenation of 20-byte SHA1 hashes; count = len / 20
            var len = piecesBytes.Bytes.Length;
            if (len % 20 == 0) pieceCount = len / 20;
        }

        // Single-file vs multi-file
        var files = new List<TorrentFileEntry>();
        long totalBytes = 0;

        if (info.TryGetInt64("length", out var singleLen))
        {
            // single-file torrent
            totalBytes = singleLen;
            files.Add(new TorrentFileEntry(name!, singleLen));
        }
        else if (info.TryGetValue("files", out var filesVal) && filesVal is BList fileList)
        {
            foreach (var f in fileList.Values.OfType<BDict>())
            {
                if (!f.TryGetInt64("length", out var len)) continue;
                if (!f.TryGetValue("path", out var pathVal) || pathVal is not BList pathParts) continue;

                var parts = pathParts.Values.OfType<BString>()
                    .Select(p => p.AsUtf8String())
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .ToArray();

                var relPath = parts.Length == 0 ? "(unknown)" : string.Join("/", parts);

                totalBytes += len;
                files.Add(new TorrentFileEntry(relPath, len));
            }
        }

        return new TorrentMetadata(
            DisplayName: name!,
            IsMetadataOnly: true, // <- the flag your UI can use
            TotalBytes: totalBytes,
            Files: files,
            Trackers: trackers,
            PieceLength: pieceLength,
            PieceCount: pieceCount,
            CreatedBy: string.IsNullOrWhiteSpace(createdBy) ? null : createdBy,
            CreationDateUtc: creationDate
        );
    }
}