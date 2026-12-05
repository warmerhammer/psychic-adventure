using System.Text;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Interfaces.Library;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.ViewModels.Workspaces.Library;

namespace ImageViewer_AVN.Tests;

internal sealed class FakePicker : IExecutablePicker
{
    public Func<string, string?, string?> Answer { get; set; } = (_, suggested) => suggested;
    public int Calls { get; private set; }
    public string? LastSuggested { get; private set; }

    public string? PickExecutable(string title, string folder, string? suggested)
    {
        Calls++;
        LastSuggested = suggested;
        return Answer(folder, suggested);
    }
}

internal sealed class FakeLauncher : IVnLauncher
{
    public HashSet<Guid> Running { get; } = [];
    public List<Guid> Launched { get; } = [];

    public Task<bool> LaunchAsync(LibraryEntry entry, CancellationToken ct = default)
    {
        Launched.Add(entry.Id);
        return Task.FromResult(true);
    }

    public List<long> LaunchedSteamApps { get; } = [];

    public Task<bool> ChooseExecutableAsync(LibraryEntry entry) => Task.FromResult(false);

    public Task LaunchSteamAppAsync(long appId)
    {
        LaunchedSteamApps.Add(appId);
        return Task.CompletedTask;
    }

    public bool IsRunning(Guid entryId) => Running.Contains(entryId);
}

/// <summary>A temporary sync directory with a started library.</summary>
public abstract class LibraryFixture : IDisposable
{
    protected readonly string Sync;
    protected readonly FakeRecycleBin RecycleBin = new();
    protected readonly TestSettings Settings;
    protected readonly LibraryService Library;
    private readonly string _root;

    protected LibraryFixture()
    {
        _root = Directory.CreateTempSubdirectory("vnlib2-").FullName;
        Sync = Path.Combine(_root, "Sync");
        Settings = new TestSettings(Sync);
        Library = new LibraryService(Settings, new InlineDispatcher(), RecycleBin);
    }

    public virtual void Dispose()
    {
        Library.Dispose();
        // A program a test launched may still be exiting; give it a moment before deleting its folder.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Directory.Delete(_root, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    protected string MakeCollection(string name)
    {
        var path = Path.Combine(Sync, name);
        Directory.CreateDirectory(path);
        return path;
    }

    protected static string MakeVn(string collection, string name)
    {
        var path = Path.Combine(collection, name);
        Directory.CreateDirectory(Path.Combine(path, "game"));
        File.WriteAllText(Path.Combine(path, "game", "script.rpy"), "label start:");
        return path;
    }

    protected static string MakeSteamLink(string collection, string title, long appId)
    {
        var path = Path.Combine(collection, title + ".url");
        File.WriteAllText(path, $"[InternetShortcut]\r\nURL=steam://rungameid/{appId}\r\n", Encoding.Latin1);
        return path;
    }

    protected LibraryCollection Collection(string name) => Library.Collections.Single(c => c.Name == name);
    protected LibraryEntry Entry(string title) => Library.Collections.SelectMany(c => c.Entries).Single(e => e.Title == title);
}

public class LibraryServicePhase2Tests : LibraryFixture
{
    [Fact]
    public async Task Moving_several_entries_moves_the_free_ones_and_leaves_a_locked_one_whole()
    {
        var a = MakeCollection("A");
        MakeCollection("B");
        var free = MakeVn(a, "Free VN");
        var locked = MakeVn(a, "Locked VN");
        MakeSteamLink(a, "Steam VN", 5);
        await Library.StartAsync();
        var ids = Collection("A").Entries.Select(e => e.Id).ToList();

        // A file held open with no sharing, like a running game's files.
        await using (new FileStream(Path.Combine(locked, "game", "script.rpy"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = await Library.MoveEntriesAsync(ids, Collection("B").Id);

            Assert.Equal(2, result.Moved.Count);
            var failure = Assert.Single(result.Failed);
            Assert.Equal("Locked VN", failure.Title);
            Assert.Contains("in use", failure.Reason);
        }

        Assert.Equal(["Locked VN"], Collection("A").Entries.Select(e => e.Title));
        Assert.Equal(2, Collection("B").Entries.Count);
        Assert.True(File.Exists(Path.Combine(locked, "game", "script.rpy"))); // nothing half-moved
        Assert.False(Directory.Exists(Path.Combine(Sync, "B", "Locked VN")));
        Assert.False(Directory.Exists(free));
    }

    [Fact]
    public async Task Moving_skips_entries_the_caller_says_are_running()
    {
        var a = MakeCollection("A");
        MakeCollection("B");
        MakeVn(a, "Running VN");
        await Library.StartAsync();
        var id = Entry("Running VN").Id;

        var result = await Library.MoveEntriesAsync([id], Collection("B").Id, isBusy: x => x == id);

        Assert.Empty(result.Moved);
        Assert.Contains("running", Assert.Single(result.Failed).Reason);
        Assert.Single(Collection("A").Entries);
    }

    [Theory]
    [InlineData("Bad/Name", "can't contain")]
    [InlineData("What?", "can't contain")]
    [InlineData("   ", "Enter a name")]
    [InlineData("CON", "reserved")]
    [InlineData("trailing.", "end with a dot")]
    [InlineData(".hidden", "start with a dot")]
    [InlineData("romance", "already a collection")]
    public async Task Collection_names_are_validated(string name, string error)
    {
        MakeCollection("Romance");
        await Library.StartAsync();
        Assert.Contains(error, Library.ValidateCollectionName(name));
    }

    [Fact]
    public async Task A_collection_can_keep_its_name_or_change_its_case()
    {
        MakeCollection("Romance");
        await Library.StartAsync();
        var id = Collection("Romance").Id;
        Assert.Null(Library.ValidateCollectionName("Romance", id));
        Assert.Null(Library.ValidateCollectionName("ROMANCE", id));
        Assert.Null(Library.ValidateCollectionName("Drama", id));
    }

    [Fact]
    public async Task A_folder_that_isnt_a_collection_still_blocks_its_name()
    {
        var loose = Path.Combine(Sync, "Loose Game");
        Directory.CreateDirectory(loose);
        File.WriteAllText(Path.Combine(loose, "Game.exe"), "");
        await Library.StartAsync();
        Assert.Contains("already in the library folder", Library.ValidateCollectionName("Loose Game"));
    }

    [Fact]
    public async Task Any_file_makes_a_collection_non_empty()
    {
        var a = MakeCollection("A");
        await Library.StartAsync();
        var id = Collection("A").Id;
        Assert.True(Library.IsCollectionEmpty(id));

        File.WriteAllText(Path.Combine(a, "Website.url"), "[InternetShortcut]\r\nURL=https://example.com/\r\n");
        Assert.False(Library.IsCollectionEmpty(id));
        Assert.Empty(Collection("A").Entries); // not listed, but still content
    }

    [Fact]
    public async Task The_chosen_executable_is_saved_in_the_sidecar()
    {
        var vn = MakeVn(MakeCollection("A"), "VN");
        File.WriteAllText(Path.Combine(vn, "Game.exe"), "");
        await Library.StartAsync();
        var id = Entry("VN").Id;

        await Library.SetExecutableAsync(id, "Game.exe", "RenPy");

        var sidecar = LibraryJson.TryRead<VnSidecar>(Path.Combine(vn, VnSidecar.FileName))!;
        Assert.Equal("Game.exe", sidecar.ExecutableRelativePath);
        Assert.Equal("RenPy", sidecar.Engine);
        Assert.Equal("Game.exe", Entry("VN").Sidecar!.ExecutableRelativePath);
        await Assert.ThrowsAsync<ArgumentException>(() => Library.SetExecutableAsync(id, @"..\..\evil.exe"));
    }

    [Fact]
    public async Task A_confirmed_catalog_match_is_saved_in_the_sidecar()
    {
        var vn = MakeVn(MakeCollection("A"), "VN");
        await Library.StartAsync();
        var id = Entry("VN").Id;
        var path = Path.Combine(vn, VnSidecar.FileName);
        var before = LibraryJson.TryRead<VnSidecar>(path)!;
        before.SourceIds.Itch = "https://dev.itch.io/vn";
        LibraryJson.Write(path, before);

        await Library.SetSourceIdsAsync(id, "V17", 555, null);

        var sidecar = LibraryJson.TryRead<VnSidecar>(path)!;
        Assert.Equal("v17", sidecar.SourceIds.Vndb);
        Assert.Equal(555, sidecar.SourceIds.F95);
        Assert.Null(sidecar.SourceIds.Steam);
        Assert.Equal("https://dev.itch.io/vn", sidecar.SourceIds.Itch); // kept
        Assert.Equal(id, sidecar.Id);
        Assert.Equal("v17", Entry("VN").Sidecar!.SourceIds.Vndb);
    }

    [Fact]
    public async Task Removing_a_steam_link_recycles_only_the_url_file()
    {
        var a = MakeCollection("A");
        var link = MakeSteamLink(a, "Steam VN", 7);
        var vn = MakeVn(a, "Local VN");
        await Library.StartAsync();

        await Library.RemoveSteamLinkAsync(Entry("Steam VN").Id);

        Assert.Equal([link], RecycleBin.Recycled);
        Assert.True(Directory.Exists(vn));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Library.RemoveSteamLinkAsync(Entry("Local VN").Id));
    }
}

public class VnLauncherTests : LibraryFixture
{
    private readonly FakePicker _picker = new();

    private VnLauncher Launcher => new(Library, _picker);

    [Fact]
    public void Suggests_the_renpy_launcher_one_level_down()
    {
        var folder = Path.Combine(MakeCollection("A"), "Game-1.0-pc");
        var inner = Path.Combine(folder, "Game-1.0-pc");
        Directory.CreateDirectory(Path.Combine(inner, "renpy"));
        foreach (var file in new[] { "Game.exe", "Game-32.exe", "Game.py", "UnityCrashHandler64.exe" })
            File.WriteAllText(Path.Combine(inner, file), "");
        File.WriteAllText(Path.Combine(folder, "vc_redist.x64.exe"), "");

        Assert.Equal(Path.Combine(inner, "Game.exe"), VnLauncher.SuggestExecutable(folder));
    }

    [Fact]
    public void Suggests_the_godot_export()
    {
        var folder = Path.Combine(MakeCollection("A"), "Godot Game");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "aaa_helper.exe"), "");
        File.WriteAllText(Path.Combine(folder, "[Win]Game.exe"), "");
        File.WriteAllText(Path.Combine(folder, "[Win]Game.pck"), "");

        Assert.Equal(Path.Combine(folder, "[Win]Game.exe"), VnLauncher.SuggestExecutable(folder));
        Assert.Equal(Data.Enums.VNEngine.Godot, VnLauncher.DetectEngine(Path.Combine(folder, "[Win]Game.exe")));
    }

    [Fact]
    public async Task A_missing_executable_is_asked_for_once_then_remembered()
    {
        var vn = MakeVn(MakeCollection("A"), "VN");
        File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), Path.Combine(vn, "VN.exe"));
        File.WriteAllText(Path.Combine(vn, "VN.py"), "");
        await Library.StartAsync();
        var launcher = Launcher;

        Assert.True(await launcher.LaunchAsync(Entry("VN")));
        Assert.Equal(1, _picker.Calls);
        Assert.Equal(Path.Combine(vn, "VN.exe"), _picker.LastSuggested);
        Assert.Equal("VN.exe", Entry("VN").Sidecar!.ExecutableRelativePath);
        Assert.Equal("RenPy", Entry("VN").Sidecar!.Engine);

        Assert.True(await launcher.LaunchAsync(Entry("VN")));
        Assert.Equal(1, _picker.Calls); // not asked again
    }

    [Fact]
    public async Task Cancelling_the_choice_launches_nothing_and_saves_nothing()
    {
        var vn = MakeVn(MakeCollection("A"), "VN");
        await Library.StartAsync();
        _picker.Answer = (_, _) => null;

        Assert.False(await Launcher.LaunchAsync(Entry("VN")));
        Assert.Null(LibraryJson.TryRead<VnSidecar>(Path.Combine(vn, VnSidecar.FileName))!.ExecutableRelativePath);
    }

    [Fact]
    public async Task A_program_outside_the_folder_is_refused()
    {
        MakeVn(MakeCollection("A"), "VN");
        await Library.StartAsync();
        _picker.Answer = (_, _) => Path.Combine(Environment.SystemDirectory, "hostname.exe");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Launcher.LaunchAsync(Entry("VN")));
        Assert.Null(Entry("VN").Sidecar!.ExecutableRelativePath);
    }
}

public class LibraryShellViewModelTests : LibraryFixture
{
    private readonly FakeLauncher _launcher = new();
    private LibraryShellViewModel? _shell;

    private async Task<LibraryShellViewModel> StartAsync()
    {
        await Library.StartAsync();
        return _shell = new LibraryShellViewModel(Library, _launcher);
    }

    private CollectionRowViewModel Row(string name) => _shell!.Collections.Single(c => c.Name == name);
    private EntryRowViewModel EntryRow(string title) => _shell!.Collections.SelectMany(c => c.Entries).Single(e => e.Title == title);

    [Fact]
    public async Task Lists_read_later_first_then_alphabetically_with_counts()
    {
        var b = MakeCollection("beta");
        MakeCollection("Alpha");
        MakeVn(b, "One");
        MakeSteamLink(b, "Two", 2);
        var shell = await StartAsync();

        Assert.Equal(["Read Later", "Alpha", "beta"], shell.Collections.Select(c => c.Name));
        Assert.Equal(2, Row("beta").Count);
        Assert.True(EntryRow("Two").IsSteamLink);
        Assert.Same(Row("Read Later"), shell.Current);
    }

    [Fact]
    public async Task Changes_made_outside_keep_selection_and_expanded_state()
    {
        var a = MakeCollection("A");
        MakeVn(a, "Kept");
        MakeVn(a, "Other");
        var shell = await StartAsync();
        Row("A").IsExpanded = true;
        shell.Select(EntryRow("Kept"));
        var kept = EntryRow("Kept");

        // Explorer: rename the collection, add a visual novel, move another one away.
        Directory.Move(a, Path.Combine(Sync, "A renamed"));
        MakeVn(Path.Combine(Sync, "A renamed"), "New");
        Directory.Move(Path.Combine(Sync, "A renamed", "Other"), Path.Combine(Sync, "Read Later", "Other"));
        await Library.RescanAsync();

        var row = Row("A renamed");
        Assert.True(row.IsExpanded);
        Assert.Same(kept, EntryRow("Kept"));
        Assert.True(kept.IsSelected);
        Assert.Same(kept, shell.Current);
        Assert.Contains(EntryRow("New"), shell.Rows);
        Assert.Equal(2, row.Count);
    }

    [Fact]
    public async Task When_the_shown_entry_disappears_its_collection_is_shown()
    {
        var a = MakeCollection("A");
        var vn = MakeVn(a, "Gone");
        var shell = await StartAsync();
        shell.Select(EntryRow("Gone"));

        Directory.Delete(vn, recursive: true);
        await Library.RescanAsync();

        Assert.Same(Row("A"), shell.Current);
    }

    [Fact]
    public async Task Moves_a_multi_selection_across_collections_and_reports_running_ones()
    {
        var a = MakeCollection("A");
        var b = MakeCollection("B");
        MakeVn(a, "One");
        MakeSteamLink(a, "Two", 2);
        MakeVn(b, "Three");
        MakeVn(b, "Busy");
        var shell = await StartAsync();
        Row("A").IsExpanded = true;
        Row("B").IsExpanded = true;
        foreach (var title in new[] { "One", "Two", "Three", "Busy" }) EntryRow(title).IsSelected = true;
        _launcher.Running.Add(EntryRow("Busy").Id);

        await ((IAsyncRelayCommand)Row("Read Later").MoveSelectionHereCommand).ExecuteAsync(null);

        Assert.Equal(["One", "Three", "Two"], Row("Read Later").Entries.Select(e => e.Title).OrderBy(t => t));
        Assert.Equal(["Busy"], Row("B").Entries.Select(e => e.Title));
        Assert.True(Row("Read Later").IsExpanded);
        Assert.True(shell.MessageIsError);
        Assert.Contains("Moved 3 visual novels", shell.Message);
        Assert.Contains("“Busy”", shell.Message);
        Assert.True(File.Exists(Path.Combine(Sync, "Read Later", "Two.url")));
    }

    [Fact]
    public async Task Delete_is_only_offered_for_empty_collections_other_than_read_later()
    {
        var full = MakeCollection("Full");
        MakeCollection("Empty");
        File.WriteAllText(Path.Combine(full, "Website.url"), "[InternetShortcut]\r\nURL=https://example.com/\r\n");
        await StartAsync();

        Assert.False(Row("Read Later").CanDelete);
        Assert.Contains("not deleted", Row("Read Later").DeleteToolTip);
        Assert.False(Row("Full").CanDelete);
        Assert.Contains("Only empty collections", Row("Full").DeleteToolTip);
        Assert.True(Row("Empty").CanDelete);

        await ((IAsyncRelayCommand)Row("Empty").DeleteCommand).ExecuteAsync(null);
        Assert.DoesNotContain(_shell!.Collections, c => c.Name == "Empty");
        Assert.False(Directory.Exists(Path.Combine(Sync, "Empty")));
    }

    [Fact]
    public async Task Inline_rename_shows_errors_and_renames_on_disk()
    {
        MakeCollection("A");
        MakeCollection("B");
        await StartAsync();
        var row = Row("A");

        row.BeginRename();
        row.EditName = "B";
        Assert.Contains("already a collection", row.EditError);
        await row.CommitRenameCommand.ExecuteAsync(null);
        Assert.True(row.IsEditing); // still open with the error

        row.EditName = "Bad:Name";
        Assert.Contains("can't contain", row.EditError);

        row.EditName = "Fresh";
        Assert.Null(row.EditError);
        await row.CommitRenameCommand.ExecuteAsync(null);
        Assert.False(row.IsEditing);
        Assert.Equal("Fresh", row.Name);
        Assert.True(Directory.Exists(Path.Combine(Sync, "Fresh")));
    }

    [Fact]
    public async Task Read_later_can_be_renamed_inline()
    {
        await StartAsync();
        var row = Row("Read Later");
        row.BeginRename();
        row.EditName = "Backlog";
        await row.CommitRenameCommand.ExecuteAsync(null);
        Assert.Equal("Backlog", row.Name);
        Assert.True(row.IsSystem);
    }

    [Fact]
    public async Task New_collection_is_validated_then_created_and_selected()
    {
        MakeCollection("Taken");
        var shell = await StartAsync();

        shell.StartNewCollectionCommand.Execute(null);
        shell.NewCollectionName = "taken";
        Assert.NotNull(shell.NewCollectionError);
        await shell.CommitNewCollectionCommand.ExecuteAsync(null);
        Assert.True(shell.IsCreatingCollection);

        shell.NewCollectionName = "Mysteries";
        await shell.CommitNewCollectionCommand.ExecuteAsync(null);
        Assert.False(shell.IsCreatingCollection);
        Assert.True(Directory.Exists(Path.Combine(Sync, "Mysteries")));
        Assert.Same(Row("Mysteries"), shell.Current);
    }

    [Fact]
    public async Task Collapsing_a_collection_hides_and_deselects_its_entries()
    {
        var a = MakeCollection("A");
        MakeVn(a, "One");
        var shell = await StartAsync();
        Row("A").IsExpanded = true;
        EntryRow("One").IsSelected = true;

        Row("A").IsExpanded = false;

        Assert.DoesNotContain(EntryRow("One"), shell.Rows);
        Assert.False(EntryRow("One").IsSelected);
        Assert.Empty(shell.SelectedEntries);
    }

    [Fact]
    public async Task Removing_a_steam_link_from_the_view_model_recycles_it()
    {
        var a = MakeCollection("A");
        var link = MakeSteamLink(a, "Steam VN", 9);
        var shell = await StartAsync();
        shell.Select(EntryRow("Steam VN"));

        EntryRow("Steam VN").RemoveFromCollectionCommand.Execute(null);
        await WaitUntil(() => RecycleBin.Recycled.Count == 1);

        Assert.Equal([link], RecycleBin.Recycled);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }
}

public class RenameCancelTests : LibraryFixture
{
    [Fact]
    public async Task Cancelling_a_rename_clears_its_error()
    {
        Directory.CreateDirectory(Path.Combine(Sync, "A"));
        await Library.StartAsync();
        var shell = new LibraryShellViewModel(Library, new FakeLauncher());
        var row = shell.Collections.Single(c => c.Name == "A");

        row.BeginRename();
        row.EditName = "Read Later";
        Assert.NotNull(row.EditError);
        row.CancelRenameCommand.Execute(null);

        Assert.False(row.IsEditing);
        Assert.Null(row.EditError);
    }
}
