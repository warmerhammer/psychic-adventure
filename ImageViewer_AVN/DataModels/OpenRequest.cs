namespace ImageViewer_AVN.DataModels;

/// <summary>Where an <see cref="OpenRequest"/> should show its page.</summary>
public enum OpenTarget
{
    /// <summary>In place of what the requester shows now.</summary>
    Current,

    /// <summary>A new browser tab in the same window, opened in the background.</summary>
    NewTab,

    /// <summary>A new browser tab in the same window, switched to.</summary>
    NewTabForeground,

    /// <summary>A new main window (sidebar, library, browser and import manager of its own).</summary>
    NewWindow,

    /// <summary>The Library page of the same window, with the entry selected.</summary>
    Library
}

/// <summary>
/// A request, raised by a workspace and handled by the shell or window hosting it, to open a page: a web page
/// (<see cref="Url"/>) or the gallery of a library entry (<see cref="LibraryEntryId"/>).
/// </summary>
public sealed record OpenRequest(OpenTarget Target, string? Url = null, Guid? LibraryEntryId = null)
{
    public static OpenRequest ForUrl(string url, OpenTarget target) => new(target, Url: url);
    public static OpenRequest ForEntry(Guid entryId, OpenTarget target) => new(target, LibraryEntryId: entryId);
}
