using System.Diagnostics;
using System.Windows.Input;
using ImageViewer_AVN.DataModels.Browser.Store;
using ImageViewer_AVN.Services.Library;
using ImageViewer_AVN.View;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer_AVN.ViewModels.Workspaces.Browser;

/// <summary>
/// What a page that shows visual novel cards (<c>VnCard</c>) offers them. Every command takes the card's
/// <see cref="VnStoreItem"/>, except <see cref="OpenSourceCommand"/>, which takes a <see cref="SourceLinkRequest"/>.
/// </summary>
public interface IVnCardHost
{
    /// <summary>A click anywhere on the card but its buttons: the details page.</summary>
    ICommand OpenDetailsCommand { get; }

    /// <summary>"Get ↗": the best link (<see cref="VnLinks.BestAsync"/>) in the default browser.</summary>
    ICommand GetCommand { get; }

    /// <summary>Adds the card's visual novel to the wishlist, or removes it.</summary>
    ICommand ToggleWishlistCommand { get; }

    /// <summary>The "…" after a card's tags.</summary>
    ICommand ShowTagsCommand { get; }

    /// <summary>One of the card's site links ("F95zone · Steam").</summary>
    ICommand OpenSourceCommand { get; }
}

/// <summary>
/// The card actions shared by the store browser and the details page: Get, the wishlist toggle, and keeping cards'
/// wishlist marks up to date. Services come from the app's container; without them (tests, designer) actions do nothing.
/// </summary>
public sealed class VnCardActions
{
    private readonly VnLinks? _links;

    public VnCardActions(VnLinks? links = null, IWishlistService? wishlist = null)
    {
        var services = App.ServiceProvider;
        _links = links ?? services?.GetService<VnLinks>();
        Wishlist = wishlist ?? services?.GetService<IWishlistService>();
    }

    public IWishlistService? Wishlist { get; }

    /// <summary>Raised with a message when an action failed (shown by the page).</summary>
    public event EventHandler<string>? Failed;

    /// <summary>Opens the best link for the card in the default browser.</summary>
    public async Task GetAsync(VnStoreItem item)
    {
        Uri? url = null;
        try
        {
            if (_links != null) url = await _links.BestAsync(item.LinkSource);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnCardActions > GetAsync() :: {ex.Message}");
        }

        if (url == null)
        {
            Failed?.Invoke(this, $"No link is known for “{item.Title}” yet.");
            return;
        }

        OpenInBrowser(url);
    }

    /// <summary>Adds or removes the card's visual novel; only ever from the user's click.</summary>
    public async Task ToggleWishlistAsync(VnStoreItem item)
    {
        if (Wishlist == null || item.Key is not { } key) return;
        try
        {
            if (item.IsOnWishlist) await Wishlist.RemoveAsync(key);
            else
                await Wishlist.AddAsync(new WishlistEntry(key, item.Title,
                    string.IsNullOrEmpty(item.Thumbnail) ? null : item.Thumbnail, item.SourceIds, DateTimeOffset.UtcNow));
            item.IsOnWishlist = !item.IsOnWishlist;
        }
        catch (Exception ex)
        {
            Failed?.Invoke(this, $"Couldn't change the wishlist: {ex.Message}");
        }
    }

    /// <summary>Sets <see cref="VnStoreItem.IsOnWishlist"/> on cards from the stored wishlist.</summary>
    public async Task MarkWishlistedAsync(IEnumerable<VnStoreItem> items)
    {
        if (Wishlist == null) return;
        try
        {
            var keys = (await Wishlist.ListAsync()).Select(e => e.Vn.Value).ToHashSet(StringComparer.Ordinal);
            foreach (var item in items) item.IsOnWishlist = item.Key is { } k && keys.Contains(k.Value);
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"VnCardActions > MarkWishlistedAsync() :: {ex.Message}");
        }
    }

    /// <summary>Opens a web link in the default browser. Only allowed links (<see cref="LinkPolicy"/>) are opened.</summary>
    public static void OpenInBrowser(Uri url)
    {
        if (!LinkPolicy.IsAllowed(url.AbsoluteUri)) return;
        using var _ = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
    }
}
