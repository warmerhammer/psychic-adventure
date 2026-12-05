using ImageViewer_AVN.Data.Database;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Repos.LocalDB;
using Microsoft.Data.Sqlite;

namespace ImageViewer_AVN.Tests;

/// <summary>Play time of library visual novels: kept in the AVN table, one row per library entry.</summary>
public sealed class PlaytimeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ivavn-playtime-" + Guid.NewGuid().ToString("N"));
    private readonly string _sync;
    private readonly VnTableRepo _repo;

    public PlaytimeTests()
    {
        _sync = Path.Combine(_dir, "Sync");
        Directory.CreateDirectory(_sync);
        _repo = new VnTableRepo(new SqliteConnectionFactory($"Data Source={Path.Combine(_dir, "test.db")};Pooling=False"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // the shared connection can still hold the file; it's in %TEMP%
        }
    }

    private LibraryAvn Entry(string title) => new(Guid.NewGuid(), title, Path.Combine(_sync, "Collection", title));

    [Fact]
    public void Play_time_reads_in_hours_and_minutes()
    {
        Assert.Equal("Not played yet", PlaytimeText.Format(null));
        Assert.Equal("Not played yet", PlaytimeText.Format(TimeSpan.Zero));
        Assert.Equal("Under a minute", PlaytimeText.Format(TimeSpan.FromSeconds(40)));
        Assert.Equal("45 m", PlaytimeText.Format(TimeSpan.FromMinutes(45)));
        Assert.Equal("12 h 34 m", PlaytimeText.Format(new TimeSpan(12, 34, 10)));
        Assert.Equal("26 h 0 m", PlaytimeText.Format(TimeSpan.FromHours(26)));
    }

    [Fact]
    public void Last_played_reads_as_a_day()
    {
        var now = DateTime.Today.AddHours(12).ToUniversalTime(); // local noon: no midnight in reach
        Assert.Null(PlaytimeText.FormatLastPlayed(null, now));
        Assert.Equal("Today", PlaytimeText.FormatLastPlayed(now.AddMinutes(-5), now));
        Assert.Equal("Yesterday", PlaytimeText.FormatLastPlayed(now.AddDays(-1), now));
        Assert.Equal("3 days ago", PlaytimeText.FormatLastPlayed(now.AddDays(-3), now));
    }

    [Fact]
    public async Task Library_entries_get_an_AVN_row_that_adds_up_play_time()
    {
        var entry = Entry("First");
        await _repo.SyncLibraryAvnsAsync([entry], _sync);

        var fresh = await _repo.GetPlayStatsAsync(entry.Id);
        Assert.NotNull(fresh);
        Assert.Equal(TimeSpan.Zero, fresh.Playtime);
        Assert.Null(fresh.LastPlayedUtc);

        Assert.True(await _repo.AddPlaytimeAsync(entry.Id, TimeSpan.FromMinutes(30)));
        Assert.True(await _repo.AddPlaytimeAsync(entry.Id, TimeSpan.FromMinutes(15)));

        var played = await _repo.GetPlayStatsAsync(entry.Id);
        Assert.Equal(TimeSpan.FromMinutes(45), played!.Playtime);
        Assert.NotNull(played.LastPlayedUtc);

        // VnProcessService reads the row by id to launch it.
        var row = await _repo.GetAvnById(entry.Id);
        Assert.Equal(entry.Folder, row!.GameFolder);
        Assert.Equal(TimeSpan.FromMinutes(45), row.Playtime);
    }

    [Fact]
    public async Task Renames_and_moves_keep_play_time()
    {
        var entry = Entry("Before");
        await _repo.SyncLibraryAvnsAsync([entry], _sync);
        await _repo.AddPlaytimeAsync(entry.Id, TimeSpan.FromHours(2));

        var moved = entry with { Title = "After", Folder = Path.Combine(_sync, "Other", "After") };
        await _repo.SyncLibraryAvnsAsync([moved], _sync);

        var row = await _repo.GetAvnById(entry.Id);
        Assert.Equal("After", row!.Title);
        Assert.Equal(moved.Folder, row.GameFolder);
        Assert.Equal(TimeSpan.FromHours(2), row.Playtime);
    }

    [Fact]
    public async Task Entries_that_leave_the_library_lose_their_row_but_older_imports_stay()
    {
        var kept = Entry("Kept");
        var removed = Entry("Removed");
        await _repo.SyncLibraryAvnsAsync([kept, removed], _sync);

        // A row from the older import flow, outside the sync directory.
        var import = new LibraryAvn(Guid.NewGuid(), "Imported", Path.Combine(_dir, "Elsewhere", "Imported"));
        await _repo.SyncLibraryAvnsAsync([import], syncDirectory: null);

        await _repo.SyncLibraryAvnsAsync([kept], _sync);

        Assert.NotNull(await _repo.GetPlayStatsAsync(kept.Id));
        Assert.Null(await _repo.GetPlayStatsAsync(removed.Id));
        Assert.NotNull(await _repo.GetPlayStatsAsync(import.Id));
    }

    [Fact]
    public async Task Without_a_sync_directory_nothing_is_deleted()
    {
        var entry = Entry("Only");
        await _repo.SyncLibraryAvnsAsync([entry], _sync);
        await _repo.SyncLibraryAvnsAsync([], syncDirectory: null);
        Assert.NotNull(await _repo.GetPlayStatsAsync(entry.Id));
    }
}
