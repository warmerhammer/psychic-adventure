using ImageViewer_AVN.Services.Library;

namespace ImageViewer_AVN.Tests;

public class LinkPolicyTests
{
    [Theory]
    [InlineData("https://mega.nz/file/abc#key")]
    [InlineData("https://www.mediafire.com/file/xyz/game.zip/file")]
    [InlineData("https://pixeldrain.com/u/abc123")]
    [InlineData("https://gofile.io/d/abc")]
    [InlineData("https://workupload.com/file/abc")]
    [InlineData("http://mega.co.nz/#!abc")]
    [InlineData("https://drive.google.com/file/d/abc/view")]
    [InlineData("https://cdn.pixeldrain.com/api/file/abc")] // subdomain of a file host
    [InlineData("mega.nz/file/abc")] // no scheme
    public void Rejects_file_hosts(string url)
    {
        var check = LinkPolicy.Check(url);
        Assert.False(check.IsAllowed);
        Assert.Contains("file host", check.RejectionReason);
    }

    [Theory]
    [InlineData("https://f95zone.to/masked/abc")]
    [InlineData("https://f95zone.to/attachments/cover-png.12345/")]
    [InlineData("https://f95zone.to/forums/games.2/")]
    [InlineData("https://f95zone.to/members/someone.123/")]
    [InlineData("https://f95zone.to/")]
    [InlineData("https://attachments.f95zone.to/2024/01/abc.png")]
    [InlineData("https://f95zone.to/threads/")]
    public void Rejects_f95_links_that_are_not_threads(string url)
    {
        var check = LinkPolicy.Check(url);
        Assert.False(check.IsAllowed);
        Assert.Contains("thread", check.RejectionReason);
    }

    [Theory]
    [InlineData("https://f95zone.to/threads/some-game-v0-5-dev-name.12345/", "https://f95zone.to/threads/some-game-v0-5-dev-name.12345/")]
    [InlineData("https://f95zone.to/threads/some-game.12345/page-4", "https://f95zone.to/threads/some-game.12345/")]
    [InlineData("https://f95zone.to/threads/some-game.12345/post-999", "https://f95zone.to/threads/some-game.12345/")]
    [InlineData("https://F95ZONE.to/threads/12345/?x=1#post-9", "https://f95zone.to/threads/12345/")]
    [InlineData("f95zone.to/threads/some-game.12345", "https://f95zone.to/threads/some-game.12345/")]
    public void Accepts_and_normalizes_f95_thread_pages(string url, string expected)
    {
        var check = LinkPolicy.Check(url);
        Assert.True(check.IsAllowed, check.RejectionReason);
        Assert.Equal(LinkKind.F95Thread, check.Kind);
        Assert.Equal(expected, check.Normalized!.AbsoluteUri);
    }

    [Theory]
    [InlineData("steam://rungameid/123")]
    [InlineData("ftp://example.com/game.zip")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/game.exe")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://user:pass@example.com/")]
    public void Rejects_non_web_or_unsafe_links(string url) => Assert.False(LinkPolicy.IsAllowed(url));

    [Theory]
    [InlineData("https://store.steampowered.com/app/123/", LinkKind.Steam)]
    [InlineData("https://dev.itch.io/some-game", LinkKind.Itch)]
    [InlineData("https://www.patreon.com/dev", LinkKind.Patreon)]
    [InlineData("https://subscribestar.adult/dev", LinkKind.SubscribeStar)]
    [InlineData("https://www.dlsite.com/maniax/work/=/product_id/RJ1.html", LinkKind.Store)]
    [InlineData("https://vndb.org/v17", LinkKind.Reference)]
    [InlineData("https://twitter.com/dev", LinkKind.Other)]
    public void Classifies_known_sites(string url, LinkKind kind) => Assert.Equal(kind, LinkPolicy.Check(url).Kind);

    [Fact]
    public void Ranks_official_links_first_and_drops_rejected_ones()
    {
        var ranked = LinkPolicy.Rank(
        [
            "https://f95zone.to/threads/game.1/",
            "https://mega.nz/file/abc",
            "https://vndb.org/v1",
            "https://dev-site.example/",
            "https://www.patreon.com/dev",
            "https://dev.itch.io/game",
            "https://store.steampowered.com/app/1/",
            "https://f95zone.to/masked/xyz",
            null
        ], developerSite: "https://dev-site.example");

        Assert.Equal(
            [LinkKind.Steam, LinkKind.Itch, LinkKind.Patreon, LinkKind.DeveloperSite, LinkKind.F95Thread, LinkKind.Reference],
            ranked.Select(r => r.Kind!.Value).ToArray());
    }

    [Fact]
    public void Rank_removes_duplicates()
    {
        var ranked = LinkPolicy.Rank(["https://f95zone.to/threads/game.1/page-2", "https://f95zone.to/threads/game.1/"]);
        Assert.Single(ranked);
    }

    [Fact]
    public void Best_prefers_steam_over_f95()
    {
        var best = LinkPolicy.Best(["https://f95zone.to/threads/game.1/", "https://store.steampowered.com/app/1/"]);
        Assert.Equal("store.steampowered.com", best!.Host);
    }

    [Fact]
    public void Best_is_null_when_everything_is_rejected() =>
        Assert.Null(LinkPolicy.Best(["https://mega.nz/x", "https://f95zone.to/masked/y"]));
}
