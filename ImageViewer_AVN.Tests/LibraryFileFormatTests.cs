using System.Text;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;

namespace ImageViewer_AVN.Tests;

public class InternetShortcutTests
{
    // What Steam writes for a desktop shortcut.
    private const string SteamDesktopShortcut =
        "[{000214A0-0000-0000-C000-000000000046}]\r\n" +
        "Prop3=19,0\r\n" +
        "[InternetShortcut]\r\n" +
        "IDList=\r\n" +
        "IconIndex=0\r\n" +
        "URL=steam://rungameid/1234560\r\n" +
        "IconFile=C:\\Program Files (x86)\\Steam\\steam\\games\\abc.ico\r\n";

    private static InternetShortcut Parse(string text) => InternetShortcut.Parse(Encoding.Latin1.GetBytes(text));

    [Fact]
    public void Reads_the_steam_app_id()
    {
        var shortcut = Parse(SteamDesktopShortcut);
        Assert.Equal("steam://rungameid/1234560", shortcut.Url);
        Assert.Equal(1234560, shortcut.SteamAppId);
        Assert.Null(shortcut.LibraryId);
    }

    [Theory]
    [InlineData("https://store.steampowered.com/app/1/")]
    [InlineData("steam://store/123")]
    [InlineData("steam://rungameid/abc")]
    [InlineData("steam://rungameid/0")]
    public void Other_urls_are_not_steam_links(string url) =>
        Assert.Null(Parse($"[InternetShortcut]\r\nURL={url}\r\n").SteamAppId);

    [Fact]
    public void Adding_the_library_id_keeps_the_rest_of_the_file_byte_for_byte()
    {
        var id = Guid.Parse("0b6f8c1e-6a39-4bb2-9a24-2a0a1c3b4d5e");
        var updated = Parse(SteamDesktopShortcut).WithLibraryId(id);

        Assert.Equal(SteamDesktopShortcut + "[VnLibrary]\r\nId=0b6f8c1e-6a39-4bb2-9a24-2a0a1c3b4d5e\r\n", updated.ToString());
        Assert.Equal(id, InternetShortcut.Parse(updated.ToBytes()).LibraryId);
        Assert.Equal(1234560, InternetShortcut.Parse(updated.ToBytes()).SteamAppId);
    }

    [Fact]
    public void Adds_a_newline_before_the_section_when_the_file_has_none_at_the_end()
    {
        var updated = Parse("[InternetShortcut]\r\nURL=steam://rungameid/5").WithLibraryId(Guid.Empty);
        Assert.Equal("[InternetShortcut]\r\nURL=steam://rungameid/5\r\n[VnLibrary]\r\nId=00000000-0000-0000-0000-000000000000\r\n",
            updated.ToString());
    }

    [Fact]
    public void Replaces_an_existing_id_in_place()
    {
        var text = "[InternetShortcut]\nURL=steam://rungameid/5\n[VnLibrary]\nOther=1\nId=not-a-guid\n[Later]\nId=keep\n";
        var id = Guid.NewGuid();
        var updated = Parse(text).WithLibraryId(id);
        Assert.Equal(text.Replace("Id=not-a-guid", $"Id={id}"), updated.ToString());
    }

    [Fact]
    public void Adds_the_key_to_an_existing_section_without_one()
    {
        var text = "[VnLibrary]\nOther=1\n[InternetShortcut]\nURL=steam://rungameid/5\n";
        var id = Guid.NewGuid();
        Assert.Equal($"[VnLibrary]\nId={id}\nOther=1\n[InternetShortcut]\nURL=steam://rungameid/5\n",
            Parse(text).WithLibraryId(id).ToString());
    }

    [Fact]
    public void Non_ascii_bytes_survive_a_rewrite()
    {
        // UTF-8 "é" and a cp1252 "é" in the icon path: neither may change.
        var bytes = Encoding.Latin1.GetBytes("[InternetShortcut]\r\nURL=steam://rungameid/7\r\nIconFile=C:\\").Concat(
            new byte[] { 0xC3, 0xA9, 0xE9 }).Concat(Encoding.ASCII.GetBytes(".ico\r\n")).ToArray();
        var updated = InternetShortcut.Parse(bytes).WithLibraryId(Guid.NewGuid()).ToBytes();
        Assert.Equal(bytes, updated.Take(bytes.Length).ToArray());
    }

    [Fact]
    public void Utf16_files_stay_utf16()
    {
        var bytes = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes("[InternetShortcut]\r\nURL=steam://rungameid/9\r\n")).ToArray();
        var shortcut = InternetShortcut.Parse(bytes);
        Assert.Equal(9, shortcut.SteamAppId);
        var updated = shortcut.WithLibraryId(Guid.NewGuid()).ToBytes();
        Assert.Equal(bytes, updated.Take(bytes.Length).ToArray());
        Assert.Equal(9, InternetShortcut.Parse(updated).SteamAppId);
    }

    [Fact]
    public void Created_links_open_steam()
    {
        var shortcut = InternetShortcut.Create(InternetShortcut.SteamRunUrl(42)).WithLibraryId(Guid.Empty);
        Assert.StartsWith("[InternetShortcut]\r\nURL=steam://rungameid/42\r\n", shortcut.ToString());
    }
}

public class SidecarTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("vnlib-sidecar-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Round_trips_and_keeps_unknown_fields()
    {
        var path = Path.Combine(_dir, VnSidecar.FileName);
        File.WriteAllText(path, """
            {
              "id": "6f9619ff-8b86-d011-b42d-00cf4fc964ff",
              "title": "Some Visual Novel",
              "sourceIds": { "vndb": "v17", "steam": 123, "futureSource": "x" },
              "engine": "RenPy",
              "executableRelativePath": "Game.exe",
              "importedAt": "2026-01-02T03:04:05+00:00",
              "addedByNewerVersion": [1, 2]
            }
            """);

        var sidecar = LibraryJson.TryRead<VnSidecar>(path)!;
        Assert.Equal(Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff"), sidecar.Id);
        Assert.Equal("v17", sidecar.SourceIds.Vndb);
        Assert.Equal(123, sidecar.SourceIds.Steam);
        Assert.Equal("v17", VnKey.FromSources(sidecar.SourceIds)!.Value.Value);

        sidecar.Title = "Renamed";
        LibraryJson.Write(path, sidecar);

        var text = File.ReadAllText(path);
        Assert.Contains("addedByNewerVersion", text);
        Assert.Contains("futureSource", text);
        Assert.Equal("Renamed", LibraryJson.TryRead<VnSidecar>(path)!.Title);
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    public void Can_rewrite_a_hidden_file()
    {
        var path = Path.Combine(_dir, CollectionMarker.FileName);
        LibraryJson.Write(path, new CollectionMarker { Id = Guid.NewGuid() });
        var id = Guid.NewGuid();
        LibraryJson.Write(path, new CollectionMarker { Id = id, IsSystem = true }); // CREATE_ALWAYS would fail here
        var marker = LibraryJson.TryRead<CollectionMarker>(path)!;
        Assert.Equal(id, marker.Id);
        Assert.True(marker.IsSystem);
    }

    [Fact]
    public void Invalid_json_reads_as_null()
    {
        var path = Path.Combine(_dir, VnSidecar.FileName);
        File.WriteAllText(path, "{ not json");
        Assert.Null(LibraryJson.TryRead<VnSidecar>(path));
    }

    [Theory]
    [InlineData("v17", "v17")]
    [InlineData(null, "steam:5")]
    public void VnKey_prefers_vndb(string? vndb, string expected) =>
        Assert.Equal(expected, VnKey.FromSources(new VnSourceIds { Vndb = vndb, Steam = 5, F95 = 9 })!.Value.Value);
}

public class LibraryNamesTests
{
    [Theory]
    [InlineData("Some_Game-0.5.2-pc", "Some Game")]
    [InlineData("SomeGame-1.0-market", "SomeGame")]
    [InlineData("Cool Story v1.2a", "Cool Story")]
    [InlineData("[Dev] Title (Ch.3)", "Title")]
    [InlineData("Plain Title", "Plain Title")]
    [InlineData("1.0", "1.0")]
    public void Guesses_titles_from_folder_names(string folder, string title) =>
        Assert.Equal(title, LibraryNames.GuessTitle(folder));

    [Theory]
    [InlineData("Fate/Stay Night", "Fate - Stay Night")]
    [InlineData("Re:Zero", "Re - Zero")]
    [InlineData("What?*\"<>", "What")]
    [InlineData("trailing dots...", "trailing dots")]
    [InlineData(".hidden", "hidden")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    public void Sanitizes_names(string input, string expected) => Assert.Equal(expected, LibraryNames.Sanitize(input));

    [Theory]
    [InlineData("")]
    [InlineData("???")]
    [InlineData(" . ")]
    public void Rejects_names_with_nothing_usable(string input) =>
        Assert.Throws<ArgumentException>(() => LibraryNames.Sanitize(input));
}
