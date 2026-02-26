using System.IO;
using ImageViewer.Data.Database;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels;
using ImageViewer.DataModels.Browser;
using ImageViewer.Services;
using Microsoft.Data.Sqlite;

namespace ImageViewer.Repos;

public class ImportRepo(IDbConnectionFactory factory)
{
    public readonly IDictionary<Guid, ImportIntent> ByIntentId =
        new Dictionary<Guid, ImportIntent>();

    public static bool LooksLikeTorrent(string path)
        => string.Equals(Path.GetExtension(path), ".torrent", StringComparison.OrdinalIgnoreCase);

    public async void AddImportIntent(ImportIntent intent)
    {
        try
        {
            var ext = Path.GetExtension(intent.FileName) ?? string.Empty;
            intent.FileType = ext switch
            {
                ".torrent" => FileTypes.Torrent,
                ".pdf" => FileTypes.PDF,
                ".zip" => FileTypes.ZIP,
                ".cbz" => FileTypes.CBZ,
                _ => FileTypes.UnsupportedFileType
            };

            ByIntentId.Add(intent.IntentId, intent);
            await SaveImportIntent(intent);
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ImportRepo.cs > AddImportIntent.cs :: " + e.Message);
        }
    }

    public async Task<List<ImportIntent>> GetAllImports()
    {
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = "SELECT * FROM ImportIntents";

        await using var reader = await cmd.ExecuteReaderAsync();

        var importIntents = new List<ImportIntent>();
        while (await reader.ReadAsync())
        {
            importIntents.Add(MapRow(reader));
        }

        foreach (var importIntent in importIntents)
            ByIntentId.Add(importIntent.IntentId, importIntent);

        return importIntents;
    }

    private async Task SaveImportIntent(ImportIntent intent)
    {
        await using var db = await factory.CreateOpenConnectionAsync();
        await using var cmd = db.CreateCommand();

        cmd.CommandText = """
                          INSERT INTO ImportIntents (
                              IntentId, ComicId, FileName, SourceUrl, FileType, Status,
                              BytesReceived, TotalBytesToReceive, CreatedAtUtc, UpdatedAtUtc,
                              TargetOriginalFolder, DownloadedFilePath, FailureReason
                          ) VALUES (
                              @IntentId, @ComicId, @FileName, @SourceUrl, @FileType, @Status,
                                @BytesReceived, @TotalBytesToReceive, @CreatedAtUtc, @UpdatedAtUtc,
                                @TargetOriginalFolder, @DownloadedFilePath, @FailureReason
                          )
                          """;

        var now = DateTime.UtcNow.ToString("o");
        cmd.Parameters.AddWithValue("@IntentId", intent.IntentId);
        cmd.Parameters.AddWithValue("@ComicId", intent.ComicId);
        cmd.Parameters.AddWithValue("@FileName", intent.FileName);
        cmd.Parameters.AddWithValue("@SourceUrl", intent.SourceUrl);
        cmd.Parameters.AddWithValue("@FileType", (int)intent.FileType);
        cmd.Parameters.AddWithValue("@Status", (int)intent.Status);
        cmd.Parameters.AddWithValue("@BytesReceived", intent.BytesReceived);
        cmd.Parameters.AddWithValue("@TotalBytesToReceive", intent.TotalBytesToReceive);
        cmd.Parameters.AddWithValue("@CreatedAtUtc", now);
        cmd.Parameters.AddWithValue("@UpdatedAtUtc", now);
        cmd.Parameters.AddWithValue("@TargetOriginalFolder", intent.TargetOriginalFolder);
        cmd.Parameters.AddWithValue("@DownloadedFilePath", (object?)intent.DownloadedFilePath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@FailureReason", (object?)intent.FailureReason ?? DBNull.Value);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("ImportRepo.cs > SaveImportIntent() :: " + e.Message);
        }
    }

    public bool TryImportFile(string path)
    {
        if (LooksLikeTorrent(path))
        {
            return true;
            // var metaData = ReadMetadata(path);
            // Console.WriteLine(metaData);
        }

        return false;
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


    private static ImportIntent MapRow(SqliteDataReader r) => new()
    {
        IntentId = Guid.Parse(r.GetString(r.GetOrdinal("IntentId"))),
        ComicId = Guid.Parse(r.GetString(r.GetOrdinal("ComicId"))),
        FileName = r.GetString(r.GetOrdinal("FileName")),
        SourceUrl = r.GetString(r.GetOrdinal("SourceUrl")),
        FileType = (FileTypes)r.GetInt32(r.GetOrdinal("FileType")),
        Status = (ImportStatus)r.GetInt32(r.GetOrdinal("Status")),
        BytesReceived = r.GetInt64(r.GetOrdinal("BytesReceived")),
        TotalBytesToReceive = r.GetInt64(r.GetOrdinal("TotalBytesToReceive")),
        CreatedAtUtc = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAtUtc"))),
        UpdatedAtUtc = DateTime.Parse(r.GetString(r.GetOrdinal("UpdatedAtUtc"))),
        TargetOriginalFolder = r.GetString(r.GetOrdinal("TargetOriginalFolder")),
        DownloadedFilePath = r.IsDBNull(r.GetOrdinal("DownloadedFilePath"))
            ? null
            : r.GetString(r.GetOrdinal("DownloadedFilePath")),
        FailureReason = r.IsDBNull(r.GetOrdinal("FailureReason"))
            ? null
            : r.GetString(r.GetOrdinal("FailureReason")),
    };
}