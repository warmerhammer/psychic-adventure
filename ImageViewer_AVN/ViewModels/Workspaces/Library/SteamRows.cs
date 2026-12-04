using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.Services.Steam;

namespace ImageViewer_AVN.ViewModels.Workspaces.Library;

// The Steam section of the Library nav (docs/ARCHITECTURE.md, "Steam"): read-only. It lists the visual novels
// installed through Steam, below the collections; games the catalog doesn't know are under "Other Steam games"
// (collapsed). Its rows can be dragged into a collection (which writes a Steam link there) but accept no drops, and
// can't be renamed, moved or deleted. Nothing in a Steam folder is ever changed.

/// <summary>A nav row that expands to show the rows under it.</summary>
public interface IExpandableRow
{
    bool IsExpanded { get; set; }
}

/// <summary>The "Steam" header: a count badge and the installed visual novels under it.</summary>
public sealed class SteamSectionRowViewModel : LibraryNavRow, IExpandableRow
{
    private static readonly Guid SectionId = new("6b0c5a3e-6a76-4f0e-9a8f-5e7a1d3c0001");
    private bool _isExpanded = true;

    public SteamSectionRowViewModel(LibraryShellViewModel shell) : base(shell)
    {
        ToggleExpandCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        RefreshCommand = new AsyncRelayCommand(() => Shell.RunActionAsync("Refreshing the Steam library",
            () => Shell.Steam!.RefreshAsync(reloadCatalog: true)));
        SelectCommand = new RelayCommand(() => Shell.Select(this));
    }

    public override Guid Id => SectionId;
    public override int Level => 1;
    public override string AccessibleName => $"Steam, {Count} visual {(Count == 1 ? "novel" : "novels")} installed";

    /// <summary>The installed visual novels, by name.</summary>
    public List<SteamAppRowViewModel> Apps { get; private set; } = [];

    public int Count => Apps.Count;
    public bool IsEmpty => Apps.Count == 0;
    public string? SteamPath => Shell.Steam?.SteamPath;

    internal void SetApps(List<SteamAppRowViewModel> apps)
    {
        Apps = apps;
        OnPropertyChanged(nameof(Apps));
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(AccessibleName));
        OnPropertyChanged(nameof(SteamPath));
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!SetProperty(ref _isExpanded, value)) return;
            if (!value)
                foreach (var app in Apps) app.IsSelected = false;
            Shell.RebuildRows();
        }
    }

    public ICommand ToggleExpandCommand { get; }

    /// <summary>"Refresh Steam library": reads Steam's folders (and the catalog) again.</summary>
    public ICommand RefreshCommand { get; }

    public ICommand SelectCommand { get; }
}

/// <summary>"Other Steam games": installed games the catalog doesn't list as visual novels. Collapsed at first.</summary>
public sealed class OtherSteamRowViewModel : LibraryNavRow, IExpandableRow
{
    private static readonly Guid SectionId = new("6b0c5a3e-6a76-4f0e-9a8f-5e7a1d3c0002");
    private bool _isExpanded;

    public OtherSteamRowViewModel(LibraryShellViewModel shell) : base(shell)
    {
        ToggleExpandCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        SelectCommand = new RelayCommand(() => Shell.Select(this));
    }

    public override Guid Id => SectionId;
    public override int Level => 2;
    public override string AccessibleName => $"Other Steam games, {Count}";

    public List<SteamAppRowViewModel> Apps { get; private set; } = [];
    public int Count => Apps.Count;
    public bool IsEmpty => Apps.Count == 0;

    internal void SetApps(List<SteamAppRowViewModel> apps)
    {
        Apps = apps;
        OnPropertyChanged(nameof(Apps));
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(AccessibleName));
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!SetProperty(ref _isExpanded, value)) return;
            if (!value)
                foreach (var app in Apps) app.IsSelected = false;
            Shell.RebuildRows();
        }
    }

    public ICommand ToggleExpandCommand { get; }
    public ICommand SelectCommand { get; }
}

/// <summary>One installed Steam app in the Steam section (a visual novel, or under "Other Steam games").</summary>
public sealed class SteamAppRowViewModel : LibraryNavRow
{
    private CollectionRowViewModel? _linkedCollection;

    public SteamAppRowViewModel(LibraryShellViewModel shell, SteamApp app) : base(shell)
    {
        App = app;
        app.PropertyChanged += (_, e) =>
        {
            OnPropertyChanged(e.PropertyName);
            if (e.PropertyName is nameof(SteamApp.Name)) OnPropertyChanged(nameof(Title));
            if (e.PropertyName is nameof(SteamApp.IsVn) or nameof(SteamApp.Override) or nameof(SteamApp.IsCatalogMatch))
            {
                OnPropertyChanged(nameof(CanMarkAsVn));
                OnPropertyChanged(nameof(CanUnmarkAsVn));
                OnPropertyChanged(nameof(KindLabel));
            }
        };

        PlayCommand = new AsyncRelayCommand(PlayAsync);
        ShowInExplorerCommand = new AsyncRelayCommand(() => Shell.RunActionAsync("Opening Explorer", () =>
        {
            LibraryShellViewModel.OpenFolder(App.InstallFolder);
            return Task.CompletedTask;
        }));
        StorePageCommand = new AsyncRelayCommand(() => Shell.RunActionAsync("Opening the store page", () =>
        {
            LibraryShellViewModel.OpenUrl(SteamUrls.StorePage(AppId));
            return Task.CompletedTask;
        }));
        MarkAsVnCommand = new AsyncRelayCommand(() => SetIsVnAsync(true));
        UnmarkAsVnCommand = new AsyncRelayCommand(() => SetIsVnAsync(false));
        RemoveFromCollectionCommand = new AsyncRelayCommand(RemoveFromCollectionAsync);
        SelectCommand = new RelayCommand(() => Shell.Select(this));
    }

    public SteamApp App { get; }
    public long AppId => App.AppId;
    public override Guid Id => RowId(App.AppId);

    /// <summary>Under the Steam header (2), or under "Other Steam games" (3).</summary>
    public override int Level => App.IsVn ? 2 : 3;

    public override string AccessibleName =>
        $"{Title}, installed on Steam{(LinkedCollection is { } c ? $", in {c.Name}" : "")}, {PositionInSet} of {SizeOfSet}";

    public string Title => App.Name;
    public string InstallFolder => App.InstallFolder;
    public string RunUrl => SteamUrls.Run(AppId);
    public string VnKey => DataModels.Library.VnKey.Steam(AppId).Value;

    public string KindLabel => App.IsVn
        ? App.Override == true && !App.IsCatalogMatch ? "Installed on Steam · marked as a visual novel" : "Installed on Steam"
        : "Installed on Steam · not listed as a visual novel";

    /// <summary>The collection its Steam link is in, or null. An app is linked in at most one collection.</summary>
    public CollectionRowViewModel? LinkedCollection
    {
        get => _linkedCollection;
        internal set
        {
            if (!SetProperty(ref _linkedCollection, value)) return;
            OnPropertyChanged(nameof(IsLinked));
            OnPropertyChanged(nameof(LinkedText));
            OnPropertyChanged(nameof(AddToCollectionHeader));
            OnPropertyChanged(nameof(AccessibleName));
        }
    }

    public bool IsLinked => LinkedCollection != null;

    /// <summary>"in Read Later", or empty.</summary>
    public string LinkedText => LinkedCollection is { } c ? $"in {c.Name}" : "";

    /// <summary>"Add to collection" until it's linked, then "Move to".</summary>
    public string AddToCollectionHeader => IsLinked ? "Move to" : "Add to collection";

    /// <summary>A linked app always counts as a visual novel, so it can't be unmarked.</summary>
    public bool CanUnmarkAsVn => App.IsVn && !IsLinked;

    public bool CanMarkAsVn => !App.IsVn;

    public ICommand PlayCommand { get; }
    public ICommand ShowInExplorerCommand { get; }
    public ICommand StorePageCommand { get; }
    public ICommand MarkAsVnCommand { get; }
    public ICommand UnmarkAsVnCommand { get; }
    public ICommand RemoveFromCollectionCommand { get; }
    public ICommand SelectCommand { get; }

    /// <summary>Only from a click on Play: Steam starts the game.</summary>
    private Task PlayAsync() => Shell.RunActionAsync($"Starting “{Title}”", async () =>
    {
        await Shell.Launcher.LaunchSteamAppAsync(AppId);
        Shell.ShowMessage($"Asked Steam to start “{Title}”.", isError: false);
    });

    private Task SetIsVnAsync(bool isVn) => Shell.RunActionAsync("Saving your choice", async () =>
    {
        var targets = Shell.SteamActionTargets(this).Where(r => isVn ? r.CanMarkAsVn : r.CanUnmarkAsVn).ToList();
        foreach (var row in targets) await Shell.Steam!.SetIsVnAsync(row.AppId, isVn);
        if (targets.Count == 0) return;
        Shell.ShowMessage(isVn
            ? targets.Count == 1 ? $"“{targets[0].Title}” is now listed with your Steam visual novels." : $"{targets.Count} games are now listed as visual novels."
            : targets.Count == 1 ? $"“{targets[0].Title}” moved to Other Steam games." : $"{targets.Count} games moved to Other Steam games.", isError: false);
    });

    /// <summary>Takes its link out of the collection (to the Recycle Bin). The game stays installed.</summary>
    private Task RemoveFromCollectionAsync() => Shell.RunActionAsync("Removing from the collection", async () =>
    {
        var links = Shell.SteamActionTargets(this)
            .Select(r => Shell.LinkEntryOf(r.AppId))
            .OfType<EntryRowViewModel>()
            .ToList();
        foreach (var link in links) await Shell.Library.RemoveSteamLinkAsync(link.Id);
        if (links.Count > 0)
            Shell.ShowMessage(links.Count == 1
                ? $"Removed “{links[0].Title}” from “{links[0].CollectionName}”. The game is still installed."
                : $"Removed {links.Count} Steam links from their collections. The games are still installed.", isError: false);
    });

    /// <summary>A stable row id for an app id (rows are kept by id across refreshes).</summary>
    public static Guid RowId(long appId)
    {
        var bytes = new byte[16];
        "steamapp"u8.CopyTo(bytes);
        BitConverter.GetBytes(appId).CopyTo(bytes, 8);
        return new Guid(bytes);
    }
}
