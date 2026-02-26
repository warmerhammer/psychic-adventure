using System.IO;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FluentIcons.Common;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.Browser;
using ImageViewer.Repos;

namespace ImageViewer.ViewModels.Workspaces.Browser;

public class ImportPanelViewModel : WorkspaceViewModel
{
    private bool _isVisible;
    private string _headerText;
    private string _detailText;
    private bool _showActions;
    private double _progress;
    private Symbol _selectedSymbol;
    private SolidColorBrush? _iconColor;
    private string _loaderAnimationType = "None";
    private readonly Channel<ImportQueueItem> _channel;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _consumerTask;
    private readonly ImportRepo _importRepo;

    private readonly IDictionary<Guid, ImportIntent> _byIntentId;

    public string LoaderAnimationType
    {
        get => _loaderAnimationType;
        set
        {
            if (_loaderAnimationType == value) return;
            _loaderAnimationType = value;
            OnPropertyChanged(nameof(LoaderAnimationType));
        }
    }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;
            _isVisible = value;
            OnPropertyChanged(nameof(IsVisible));
        }
    }

    private string _importStatus;

    public string CurrentImportStatus
    {
        get => _importStatus;
        set
        {
            if (_importStatus == value) return;
            _importStatus = value;
            OnPropertyChanged(nameof(CurrentImportStatus));
        }
    }

    public string Header
    {
        get => _headerText;
        set
        {
            if (_headerText == value) return;
            _headerText = value;
            OnPropertyChanged(nameof(Header));
        }
    }

    public string Detail
    {
        get => _detailText;
        set
        {
            if (_detailText == value) return;
            _detailText = value;
            OnPropertyChanged(nameof(Detail));
        }
    }

    public bool ShowActions
    {
        get => _showActions;
        set
        {
            if (_showActions == value) return;
            _showActions = value;
            OnPropertyChanged(nameof(ShowActions));
        }
    }

    public Symbol SelectedSymbol
    {
        get => _selectedSymbol;
        set
        {
            if (_selectedSymbol == value) return;
            _selectedSymbol = value;
            OnPropertyChanged(nameof(SelectedSymbol));
        }
    }

    public SolidColorBrush? IconColor
    {
        get => _iconColor;
        set
        {
            if (_iconColor == value) return;
            _iconColor = value;
            OnPropertyChanged(nameof(IconColor));
        }
    }

    public ICommand OpenDownloadFolderCommand { get; }
    public ICommand SelectFileCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ClosePanelCommand { get; }

    public ImportPanelViewModel(ImportRepo importRepo, int? boundedCapacity = null)
    {
        _importRepo = importRepo;
        _byIntentId = _importRepo.ByIntentId;
        _isVisible = true;
        _headerText = "To add content to your library";
        _progress = 0;
        _detailText =
            "Navigate to a website and download your favorite manga > ComicGallery will then add it to the Download Manager tool.";
        _selectedSymbol = Symbol.DocumentAdd;
        _iconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
        _importStatus = "AddContentMessage";
        _showActions = false;
        _channel = boundedCapacity is { } cap
            ? Channel.CreateBounded<ImportQueueItem>(new BoundedChannelOptions(cap)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false
            })
            : Channel.CreateUnbounded<ImportQueueItem>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });

        _consumerTask = Task.Run(ConsumeLoopAsync);

        OpenDownloadFolderCommand = new RelayCommand(_ => OnOpenDownloadFolder());
        SelectFileCommand = new RelayCommand(_ => OnSelectFileCommand());
        CancelCommand = new RelayCommand(_ => OnCancelCommand());
        ClosePanelCommand = new RelayCommand(_ => OnClosePanel());
    }

    public void AddImportIntent(ImportIntent intent)
    {
        _importRepo.AddImportIntent(intent);
    }

    /// <summary>
    /// Enqueue a download intent. Returns a task that completes when this intent finishes (success or failure).
    /// </summary>
    public async Task<ImportIntent> EnqueueAsync(Guid intentId, CancellationToken ct = default)
    {
        if (!_byIntentId.TryGetValue(intentId, out var intent))
            throw new Exception("Import  intent not in channel");

        var tcs = new TaskCompletionSource<ImportIntent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = new ImportQueueItem(intent, tcs);

        // Multi-producer safe; can be called anytime, even while consumer is processing.
        await _channel.Writer.WriteAsync(item, ct).ConfigureAwait(false);

        // Caller can await per-intent completion and see errors as structured results.
        return await tcs.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// Gracefully stop after draining current items (optional: call Complete and wait).
    /// </summary>
    public async Task StopAsync(bool drain = true)
    {
        if (drain)
            _channel.Writer.TryComplete();
        else
            await _cts.CancelAsync();

        try
        {
            await _consumerTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException e)
        {
            await Console.Error.WriteLineAsync($"ImportPanelViewModel.cs > StopAsync :: Exception:  {e.Message}");
        }
    }

    private async Task ConsumeLoopAsync()
    {
        try
        {
            await foreach (var item in _channel.Reader.ReadAllAsync(_cts.Token).ConfigureAwait(false))
            {
                var result = await ProcessOneAsync(item.Intent, _cts.Token).ConfigureAwait(false);

                item.Completion.TrySetResult(result);
            }
        }
        catch (OperationCanceledException)
        {
            // Cancel any remaining queued work if we stop abruptly
            while (_channel.Reader.TryRead(out var remaining))
            {
                if (!_byIntentId.TryGetValue(remaining.Intent.IntentId, out var intent))
                    return;

                await Console.Error.WriteLineAsync(
                    $"ImportPanelViewModel.cs > ConsumeLoopAsync() :: Canceled before processing: ${intent.SourceUrl}");
                intent.Status = ImportStatus.Cancelled;
                //     remaining.Completion.TrySetResult(new ImportIntent(
                //         remaining.Intent.IntentId,
                //         Success: false,
                //         Message: "Canceled before processing.",
                //         Exception: null));
            }
        }
        catch (Exception ex)
        {
            // If the consumer loop dies, fail all queued items deterministically.
            while (_channel.Reader.TryRead(out var remaining))
            {
                if (!_byIntentId.TryGetValue(remaining.Intent.IntentId, out var intent))
                    return;

                await Console.Error.WriteLineAsync(
                    $"ImportPanelViewModel.cs > ConsumeLoopAsync() :: " +
                    $"Exception was thrown while processing intent ${intent.SourceUrl}. Error message{ex.Message}");

                // remaining.Completion.TrySetResult(new ImportIntent(
                //     remaining.Intent.Id,
                //     Success: false,
                //     Message: "Queue consumer failed.",
                //     Exception: ex));
            }

            throw;
        }
    }

    // Your actual “one at a time” processing logic goes here.
    private async Task<ImportIntent> ProcessOneAsync(ImportIntent intent, CancellationToken ct)
    {
        try
        {
            intent.Status = ImportStatus.Importing;
            UpdateImportPanel(intent.Status, intent.FileName ?? "");
            await InitImport(intent);
            if (intent.Status != ImportStatus.IsTorrent)
                intent.Status = ImportStatus.Imported;
            return intent;
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync(
                $"ImportPanelViewModel.cs > ProcessOneAsync() :: Canceled before processing: ${intent.SourceUrl}");
            intent.Status = ImportStatus.Cancelled;
            UpdateImportPanel(intent.Status, intent.SourceUrl ?? "");
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync(
                $"ImportPanelViewModel.cs > ConsumeLoopAsync() :: " +
                $"Exception was thrown while processing intent ${intent.SourceUrl}. Error message{ex.Message}");
            intent.Status = ImportStatus.Failed;
            UpdateImportPanel(intent.Status, intent.SourceUrl ?? "");
        }

        return intent;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(drain: true).ConfigureAwait(false);
        _cts.Dispose();
    }

    private async Task InitImport(ImportIntent intent)
    {
        // Wait until the file is stable (size stable + not locked)
        if (string.IsNullOrEmpty(intent.DownloadedFilePath)) return;
        var stable = await WaitForFileReadyAsync(intent.DownloadedFilePath, minStableMs: 700, timeoutMs: 20_000);
        if (!stable)
        {
            throw new Exception($"Unable to import file ${intent.DownloadedFilePath}");
        }

        try
        {
            // if stable
            var isTorrent = _importRepo.TryImportFile(intent.DownloadedFilePath);
            if (isTorrent)
            {
                intent.Status = ImportStatus.IsTorrent;
                UpdateImportPanel(intent.Status, intent.DownloadedFilePath);
            }
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync("ImportPanelViewModel.cs > InitImport() :: Exception: " + ex.Message);
        }
    }

    private void OnOpenDownloadFolder()
    {
        //todo
    }

    private void OnSelectFileCommand()
    {
        //todo
    }

    private void OnCancelCommand()
    {
        //todo
    }

    private void OnClosePanel()
    {
        IsVisible = false;
    }

    private void UpdateImportPanel(ImportStatus status, string docTitle)
    {
        IsVisible = true;
        ShowActions = false;
        LoaderAnimationType = "None";

        switch (status)
        {
            case ImportStatus.AddContentMessage:
                SelectedSymbol = Symbol.DocumentAdd;
                Header = "To add content to your library";
                Detail =
                    "Navigate to a website and download content. ComicGallery will add it to your Download Manager tool where you can manage all of your downloads.";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                CurrentImportStatus = "AddContentMessage";
                break;
            case ImportStatus.IsTorrent:
                SelectedSymbol = Symbol.BookInformation;
                Header = "File Type is Torrent";
                Detail =
                    "Please navigate to the Download Manager page to manage this download.";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                CurrentImportStatus = "AddContentMessage";
                break;
            case ImportStatus.PendingImport:
                if (!IfDocumentAlreadyExists())
                {
                    SelectedSymbol = Symbol.DocumentArrowUp;
                    Header = "Import pending";
                    Detail =
                        "Downloading to default folder. The content will be automatically added to your library.";
                    IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                    CurrentImportStatus = "PendingDownload";
                    ShowActions = true;
                    // LoaderAnimationType = "Fade";
                }
                else
                {
                    SelectedSymbol = Symbol.BookInformation;
                    IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                    Header = "Content already exists in your library";
                    Detail = "This comic is already in your library. Do you want to overwrite it?";
                    CurrentImportStatus = "Rejected";
                    ShowActions = true;
                }

                break;
            case ImportStatus.DownloadCompleted:
                SelectedSymbol = Symbol.ArrowSync;
                Header = "Download complete";
                Detail = "Navigate to Download Manager page to view your list of Downloads";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                CurrentImportStatus = "DownloadCompleted";
                LoaderAnimationType = "Rotate";
                break;
            case ImportStatus.Importing:
                SelectedSymbol = Symbol.ArrowSync;
                Header = $"Importing file {docTitle}";
                Detail = "Building manifest and cover thumbnail.";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                CurrentImportStatus = "Importing";
                LoaderAnimationType = "Rotate";
                break;
            case ImportStatus.Imported:
                SelectedSymbol = Symbol.CheckmarkCircle;
                Header = $"{docTitle} Ready";
                Detail = "Click to view in Reader";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Green500ColorBrush"]!;
                CurrentImportStatus = "Imported";
                break;
            case ImportStatus.Failed:
                SelectedSymbol = Symbol.ErrorCircle;
                Header = $"Import of {docTitle} failed";
                Detail = "The file format is not supported. Please select valid EPUB file.";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Red500ColorBrush"]!;
                ShowActions = true;
                CurrentImportStatus = "Failed";
                break;
        }
    }

    private bool IfDocumentAlreadyExists()
    {
        return false;
    }

    private static async Task<bool> WaitForFileReadyAsync(string path, int minStableMs, int timeoutMs)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        long? lastSize = null;
        var stableFor = 0;

        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists)
                {
                    await Task.Delay(150);
                    continue;
                }

                var size = fi.Length;
                if (lastSize.HasValue && size == lastSize.Value)
                    stableFor += 150;
                else
                    stableFor = 0;

                lastSize = size;

                // Try open exclusively to ensure download writer released the handle
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    //todo
                }

                if (stableFor >= minStableMs)
                    return true;
            }
            catch
            {
                // still being written/locked
            }

            await Task.Delay(150);
        }

        return false;
    }
}