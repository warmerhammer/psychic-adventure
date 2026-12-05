using System.IO;
using ImageViewer_AVN.DataModels.Library;

namespace ImageViewer_AVN.Tests;

// Phase 6: linking a local visual novel to a title (an accepted import match or "Link to a title…").
// Windows only (uses the library fixture).

public class LinkToTitleTests : LibraryFixture
{
    [Fact]
    public async Task Writes_the_title_and_ids_into_the_sidecar_and_keeps_the_folder()
    {
        var folder = MakeVn(MakeCollection("Read Later"), "BeingADik-0.9.1-pc");
        await Library.StartAsync();
        var entry = Entry("BeingADik-0.9.1-pc");

        await Library.LinkToTitleAsync(entry.Id, "Being a DIK", new VnSourceIds { Vndb = "v10", F95 = 301 });

        Assert.True(Directory.Exists(folder)); // the folder isn't renamed
        var sidecar = LibraryJson.TryRead<VnSidecar>(Path.Combine(folder, VnSidecar.FileName));
        Assert.NotNull(sidecar);
        Assert.Equal(entry.Id, sidecar.Id);
        Assert.Equal("Being a DIK", sidecar.Title);
        Assert.Equal("v10", sidecar.SourceIds.Vndb);
        Assert.Equal(301, sidecar.SourceIds.F95);
        Assert.Equal("Being a DIK", Library.FindEntry(entry.Id)?.Title);
    }

    [Fact]
    public async Task Relinking_replaces_the_old_ids()
    {
        MakeVn(MakeCollection("Read Later"), "Game");
        await Library.StartAsync();
        var id = Entry("Game").Id;

        await Library.LinkToTitleAsync(id, "Wrong", new VnSourceIds { Vndb = "v1", Steam = 5 });
        await Library.LinkToTitleAsync(id, "Right", new VnSourceIds { F95 = 9 });

        var sidecar = Library.FindEntry(id)?.Sidecar;
        Assert.NotNull(sidecar);
        Assert.Null(sidecar.SourceIds.Vndb);
        Assert.Null(sidecar.SourceIds.Steam);
        Assert.Equal(9, sidecar.SourceIds.F95);
    }

    [Fact]
    public async Task A_steam_link_cant_be_linked()
    {
        MakeSteamLink(MakeCollection("Read Later"), "Steam VN", 5);
        await Library.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Library.LinkToTitleAsync(Entry("Steam VN").Id, "X", new VnSourceIds()));
    }
}
