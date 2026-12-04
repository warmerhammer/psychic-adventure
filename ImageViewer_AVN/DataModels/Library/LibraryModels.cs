using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ImageViewer_AVN.DataModels.Library;

public enum LibraryEntryKind
{
    /// <summary>A folder holding a visual novel, with a ".vnlib.json" sidecar.</summary>
    LocalVn,

    /// <summary>A "&lt;Title&gt;.url" Internet Shortcut to steam://rungameid/&lt;appid&gt;.</summary>
    SteamLink
}

/// <summary>One visual novel in a collection. Identity is <see cref="Id"/> (from the sidecar or the .url's [VnLibrary] Id).</summary>
public sealed class LibraryEntry(Guid id, LibraryEntryKind kind) : ObservableObject
{
    private string _title = "";
    private string _path = "";
    private Guid _collectionId;
    private long? _steamAppId;
    private VnSidecar? _sidecar;

    public Guid Id { get; } = id;
    public LibraryEntryKind Kind { get; } = kind;

    /// <summary>Display title: the sidecar title for a local visual novel, the file name for a Steam link.</summary>
    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    /// <summary>The visual novel's folder, or the .url file for a Steam link.</summary>
    public string Path
    {
        get => _path;
        set => SetProperty(ref _path, value);
    }

    public Guid CollectionId
    {
        get => _collectionId;
        set => SetProperty(ref _collectionId, value);
    }

    /// <summary>Steam app id: the link's app for a Steam link, sourceIds.steam for a local visual novel.</summary>
    public long? SteamAppId
    {
        get => _steamAppId;
        set
        {
            if (SetProperty(ref _steamAppId, value)) OnPropertyChanged(nameof(VnKey));
        }
    }

    /// <summary>The sidecar for a local visual novel; null for a Steam link.</summary>
    public VnSidecar? Sidecar
    {
        get => _sidecar;
        set
        {
            if (SetProperty(ref _sidecar, value)) OnPropertyChanged(nameof(VnKey));
        }
    }

    /// <summary>The key metadata is stored under (VNDB id first, see <see cref="Library.VnKey"/>).</summary>
    public VnKey VnKey => VnKey.FromSources(Sidecar?.SourceIds)
                          ?? (Kind == LibraryEntryKind.SteamLink && SteamAppId is { } appId ? VnKey.Steam(appId) : VnKey.Local(Id));
}

/// <summary>A folder directly under the sync directory, with a ".vncollection.json" marker.</summary>
public sealed class LibraryCollection(Guid id) : ObservableObject
{
    private string _name = "";
    private string _path = "";
    private bool _isSystem;

    public Guid Id { get; } = id;

    /// <summary>The folder name.</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string Path
    {
        get => _path;
        set => SetProperty(ref _path, value);
    }

    /// <summary>"Read Later": can be renamed, never deleted, tracked by id.</summary>
    public bool IsSystem
    {
        get => _isSystem;
        set => SetProperty(ref _isSystem, value);
    }

    public ObservableCollection<LibraryEntry> Entries { get; } = [];
}
