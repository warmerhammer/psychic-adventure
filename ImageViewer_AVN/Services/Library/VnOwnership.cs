using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Steam;

namespace ImageViewer_AVN.Services.Library;

/// <summary>
/// Whether a visual novel is in the library, and where. Owned means a local visual novel is in the sync directory, or
/// the Steam app is installed. A Steam link to an app that isn't installed doesn't count.
/// </summary>
/// <param name="Collections">Collections holding it: local visual novels, and links to an installed Steam app.</param>
/// <param name="IsInstalledOnSteam">The Steam app is installed.</param>
/// <param name="HasLocalCopy">A local visual novel (a folder in the sync directory) matches.</param>
/// <param name="LocalEntryId">The library entry of a matching local visual novel (what "Play" starts first).</param>
/// <param name="InstalledSteamAppId">The installed Steam app that matches, if any.</param>
public sealed record VnOwnership(
    IReadOnlyList<string> Collections,
    bool IsInstalledOnSteam,
    bool HasLocalCopy,
    Guid? LocalEntryId = null,
    long? InstalledSteamAppId = null)
{
    public static VnOwnership None { get; } = new([], false, false);

    public bool IsOwned => HasLocalCopy || IsInstalledOnSteam;

    /// <summary>Where it is: collection names, then "Steam" when installed there.</summary>
    public IReadOnlyList<string> Locations => IsInstalledOnSteam ? [.. Collections, "Steam"] : Collections;

    /// <summary>
    /// The badge's tooltip: "In library: Read Later", "Installed on Steam", "Installed on Steam, in: Favorites", or
    /// both kinds joined. Empty when not owned.
    /// </summary>
    public string Description
    {
        get
        {
            if (!IsOwned) return "";
            var collections = string.Join(", ", Collections);
            if (!IsInstalledOnSteam) return $"In library: {collections}";
            if (Collections.Count == 0) return "Installed on Steam";
            return HasLocalCopy ? $"In library: {collections}. Also installed on Steam" : $"Installed on Steam, in: {collections}";
        }
    }
}

/// <summary>
/// The one place that answers "is this visual novel in the library?", for every card's ownership badge. It combines
/// the library's local visual novels and Steam links with the visual novels installed through Steam, and matches by
/// VNDB id or any source id (a Steam app id also matches the VNDB entries the catalog links it to, and the same for
/// F95zone threads).
/// </summary>
public interface IVnOwnershipService
{
    VnOwnership GetOwnership(VnSourceIds ids);

    VnOwnership GetOwnership(VnKey key);

    /// <summary>Raised on the UI thread when the library or the Steam installs changed (ownership may have changed).</summary>
    event EventHandler? Changed;
}

/// <summary>
/// Default <see cref="IVnOwnershipService"/>. Rebuilds an index from <see cref="LibraryService"/> and
/// <see cref="SteamLibraryService"/> whenever either changes (both raise on the UI thread); lookups read the latest index
/// and are safe from any thread.
/// </summary>
public sealed class VnOwnershipService : IVnOwnershipService
{
    private readonly LibraryService _library;
    private readonly SteamLibraryService? _steam;
    private volatile Index _index = Index.Empty;

    public VnOwnershipService(LibraryService library, SteamLibraryService? steam = null)
    {
        _library = library;
        _steam = steam;
        library.Changed += (_, _) => Rebuild();
        if (steam != null) steam.Changed += (_, _) => Rebuild();
        Rebuild();
    }

    public event EventHandler? Changed;

    public VnOwnership GetOwnership(VnSourceIds ids) => Lookup(KeysOf(ids));

    public VnOwnership GetOwnership(VnKey key) => Lookup([key.Value]);

    /// <summary>Builds the index again (UI thread). Normally runs on its own when the library or Steam changes.</summary>
    public void Rebuild()
    {
        var catalog = _steam?.Catalog ?? SteamCatalogSnapshot.Empty;
        var links = new CatalogLinks(catalog);
        var holdings = new Dictionary<string, List<Holding>>(StringComparer.Ordinal);

        void Add(IEnumerable<string> keys, Holding holding)
        {
            foreach (var key in links.Expand(keys))
            {
                if (!holdings.TryGetValue(key, out var list)) holdings[key] = list = [];
                list.Add(holding);
            }
        }

        foreach (var collection in _library.Collections)
        {
            foreach (var entry in collection.Entries)
            {
                if (entry.Kind == LibraryEntryKind.LocalVn)
                    Add([.. KeysOf(entry.Sidecar?.SourceIds), VnKey.Local(entry.Id).Value],
                        new Holding(HoldingKind.Local, collection.Name, null, entry.Id));
                else if (entry.SteamAppId is { } appId)
                    Add([VnKey.Steam(appId).Value], new Holding(HoldingKind.SteamLink, collection.Name, appId));
            }
        }

        if (_steam is { IsAvailable: true })
            foreach (var app in _steam.Apps)
                Add([VnKey.Steam(app.AppId).Value], new Holding(HoldingKind.SteamInstall, null, app.AppId));

        var installed = _steam is { IsAvailable: true } ? _steam.Apps.Select(a => a.AppId).ToHashSet() : [];
        _index = new Index(holdings, installed);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private VnOwnership Lookup(IEnumerable<string> keys)
    {
        var index = _index;
        var found = keys.SelectMany(k => index.Holdings.TryGetValue(k, out var list) ? list : []).Distinct().ToList();
        if (found.Count == 0) return VnOwnership.None;

        var hasLocal = found.Any(h => h.Kind == HoldingKind.Local);
        var steamInstalled = found.Any(h => h.Kind == HoldingKind.SteamInstall);
        var collections = found
            .Where(h => h.Kind == HoldingKind.Local ||
                        (h.Kind == HoldingKind.SteamLink && h.AppId is { } id && index.Installed.Contains(id)))
            .Select(h => h.Collection!)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new VnOwnership(collections, steamInstalled, hasLocal,
            found.FirstOrDefault(h => h.Kind == HoldingKind.Local)?.EntryId,
            found.FirstOrDefault(h => h.Kind == HoldingKind.SteamInstall)?.AppId);
    }

    /// <summary>Every key a set of source ids stands for (VNDB id, steam:, itch:, f95:).</summary>
    public static IReadOnlyList<string> KeysOf(VnSourceIds? ids)
    {
        if (ids == null) return [];
        var keys = new List<string>();
        if (!string.IsNullOrWhiteSpace(ids.Vndb))
        {
            try
            {
                keys.Add(VnKey.Vndb(ids.Vndb).Value);
            }
            catch (ArgumentException)
            {
                // not a VNDB id: ignore it
            }
        }

        if (ids.Steam is { } steam) keys.Add(VnKey.Steam(steam).Value);
        if (!string.IsNullOrWhiteSpace(ids.Itch)) keys.Add(VnKey.Itch(ids.Itch).Value);
        if (ids.F95 is { } f95) keys.Add(VnKey.F95(f95).Value);
        return keys;
    }

    private enum HoldingKind
    {
        Local,
        SteamLink,
        SteamInstall
    }

    private sealed record Holding(HoldingKind Kind, string? Collection, long? AppId, Guid? EntryId = null);

    private sealed record Index(IReadOnlyDictionary<string, List<Holding>> Holdings, IReadOnlySet<long> Installed)
    {
        public static Index Empty { get; } = new(new Dictionary<string, List<Holding>>(), new HashSet<long>());
    }

    /// <summary>The catalog's links between ids of one visual novel: Steam app ↔ VNDB, F95zone thread ↔ VNDB.</summary>
    private sealed class CatalogLinks
    {
        private readonly Dictionary<string, HashSet<string>> _related = new(StringComparer.Ordinal);

        public CatalogLinks(SteamCatalogSnapshot catalog)
        {
            foreach (var (appId, vnIds) in catalog.VndbBySteamApp)
                foreach (var vnId in vnIds)
                    Link(VnKey.Steam(appId).Value, vnId);
            foreach (var (threadId, vnId) in catalog.VndbByF95Thread)
                Link(VnKey.F95(threadId).Value, vnId);
        }

        private void Link(string a, string b)
        {
            if (!_related.TryGetValue(a, out var ra)) _related[a] = ra = [];
            if (!_related.TryGetValue(b, out var rb)) _related[b] = rb = [];
            ra.Add(b);
            rb.Add(a);
        }

        /// <summary>The keys plus the keys the catalog links them to, two steps out (Steam app → VNDB → F95 thread).</summary>
        public HashSet<string> Expand(IEnumerable<string> keys)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            var frontier = keys.ToList();
            for (var step = 0; step < 3 && frontier.Count > 0; step++)
            {
                var next = new List<string>();
                foreach (var key in frontier)
                {
                    if (!result.Add(key)) continue;
                    if (_related.TryGetValue(key, out var related)) next.AddRange(related);
                }

                frontier = next;
            }

            return result;
        }
    }
}
