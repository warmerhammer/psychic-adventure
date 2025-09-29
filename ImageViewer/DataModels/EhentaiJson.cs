using Newtonsoft.Json;

namespace ImageViewer.DataModels;

public class EhentaiJson
{
    [JsonProperty("gmetadata")] public List<Gmetadata> Gmetadata { get; set; }
}

public class Gmetadata
{
    [JsonProperty("gid")] public long Gid { get; set; }

    [JsonProperty("token")] public string Token { get; set; }

    [JsonProperty("archiver_key")] public string ArchiverKey { get; set; }

    [JsonProperty("title")] public string Title { get; set; }

    [JsonProperty("title_jpn")] public string TitleJpn { get; set; }

    [JsonProperty("category")] public string Category { get; set; }

    [JsonProperty("thumb")] public string Thumb { get; set; }

    [JsonProperty("uploader")] public string Uploader { get; set; }

    [JsonProperty("posted")] public string Posted { get; set; } // could be long if you want epoch time

    [JsonProperty("filecount")] public string FileCount { get; set; }

    [JsonProperty("filesize")] public long FileSize { get; set; }

    [JsonProperty("expunged")] public bool Expunged { get; set; }

    [JsonProperty("rating")] public string Rating { get; set; }

    [JsonProperty("torrentcount")] public string TorrentCount { get; set; }

    [JsonProperty("torrents")] public List<Torrent> Torrents { get; set; }

    [JsonProperty("tags")] public List<string> Tags { get; set; }

    [JsonProperty("parent_gid")] public string ParentGid { get; set; }

    [JsonProperty("parent_key")] public string ParentKey { get; set; }

    [JsonProperty("first_gid")] public string FirstGid { get; set; }

    [JsonProperty("first_key")] public string FirstKey { get; set; }
}

public class Torrent
{
    [JsonProperty("hash")] public string Hash { get; set; }

    [JsonProperty("added")] public string Added { get; set; } // could be long if you want epoch

    [JsonProperty("name")] public string Name { get; set; }

    [JsonProperty("tsize")] public string Tsize { get; set; }

    [JsonProperty("fsize")] public string Fsize { get; set; }
}