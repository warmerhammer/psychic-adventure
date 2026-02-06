namespace ImageViewer.DataModels.Browser;

public sealed record ImportQueueItem(ImportIntent Intent, TaskCompletionSource<ImportIntent> Completion);