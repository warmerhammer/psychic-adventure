namespace ImageViewer_AVN.DataModels.Browser.Catalog;

/// <summary>
/// Sent (on a background thread, through WeakReferenceMessenger.Default) while a catalog sync writes data.
/// <paramref name="Completed"/> is true once a whole pass has finished.
/// </summary>
public record CatalogUpdatedMessage(string Source, int Processed, bool Completed);

/// <summary>Sent when F95zone starts or stops needing the user to finish its security check.</summary>
public record F95AccessChangedMessage(bool NeedsVerification);
