namespace ImageViewer_AVN.DataModels;

/// <summary>Open the Library page with this visual novel selected (sent with <see cref="CommunityToolkit.Mvvm.Messaging.IMessenger"/>).</summary>
public sealed record ShowLibraryEntry(Guid EntryId);

/// <summary>A download finished in the in-app browser: list it in the Import Manager.</summary>
public sealed record QueueImportFile(string Path);
