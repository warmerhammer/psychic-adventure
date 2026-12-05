using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ImageViewer_AVN.Services.Import;

public enum ImportItemStatus
{
    Ready,
    Importing,
    NeedsAttention,
    Installer
}

/// <summary>One downloaded file listed in the Import Manager's New tab.</summary>
public sealed class ImportItem : ObservableObject
{
    private Guid? _destinationId;
    private ImportItemStatus _status;
    private bool _isWaiting;
    private double _progress;
    private string? _reason;
    private bool _isSelected;
    private TitleMatch? _suggestion;
    private TitleMatch? _match;
    private bool _isMatching;

    public ImportItem(FileInfo file, ImportFileKind kind, DateTimeOffset arrivedAt, Guid? destinationId)
    {
        Path = file.FullName;
        Size = file.Length;
        Fingerprint = ImportFingerprint.Of(file);
        Kind = kind;
        ArrivedAt = arrivedAt;
        _destinationId = destinationId;
        _status = kind == ImportFileKind.Installer ? ImportItemStatus.Installer : ImportItemStatus.Ready;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public string Path { get; }
    public string FileName => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    public long Size { get; }
    public string SizeText => ArchiveImporter.Size(Size);
    public ImportFingerprint Fingerprint { get; }
    public ImportFileKind Kind { get; }
    public bool IsArchive => Kind == ImportFileKind.Archive;
    public bool IsInstaller => Kind == ImportFileKind.Installer;
    public string Badge => ImportFiles.Badge(Path);

    /// <summary>When the file arrived (its creation or last-write time, whichever is later).</summary>
    public DateTimeOffset ArrivedAt { get; }

    /// <summary>"Today 3:12 PM", "Yesterday 9:05 AM", or a date.</summary>
    public string ArrivedText
    {
        get
        {
            var local = ArrivedAt.LocalDateTime;
            if (local.Date == DateTime.Today) return $"Today {local:t}";
            if (local.Date == DateTime.Today.AddDays(-1)) return $"Yesterday {local:t}";
            return local.ToString("d MMM yyyy");
        }
    }

    /// <summary>The collection to import into.</summary>
    public Guid? DestinationId
    {
        get => _destinationId;
        set => SetProperty(ref _destinationId, value);
    }

    public ImportItemStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value)) Notify();
        }
    }

    /// <summary>Queued behind another import (shown as "Waiting").</summary>
    public bool IsWaiting
    {
        get => _isWaiting;
        set
        {
            if (SetProperty(ref _isWaiting, value)) Notify();
        }
    }

    /// <summary>0..1 while importing.</summary>
    public double Progress
    {
        get => _progress;
        set
        {
            if (SetProperty(ref _progress, value)) OnPropertyChanged(nameof(StatusText));
        }
    }

    /// <summary>Why it needs attention.</summary>
    public string? Reason
    {
        get => _reason;
        set => SetProperty(ref _reason, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsBusy => Status == ImportItemStatus.Importing;
    public bool CanImport => Status is ImportItemStatus.Ready or ImportItemStatus.NeedsAttention && IsArchive;

    public string StatusText => Status switch
    {
        ImportItemStatus.Ready => "Ready",
        ImportItemStatus.Importing when IsWaiting => "Waiting",
        ImportItemStatus.Importing => $"Importing {Progress:P0}",
        ImportItemStatus.NeedsAttention => "Needs attention",
        ImportItemStatus.Installer => "Installer: run manually",
        _ => ""
    };

    // ---------------------------------------------------------------- which visual novel it is

    /// <summary>A suggested title, shown as a chip with Accept / Change / Clear. Never applied by itself.</summary>
    public TitleMatch? Suggestion
    {
        get => _suggestion;
        set
        {
            if (SetProperty(ref _suggestion, value)) NotifyMatch();
        }
    }

    /// <summary>The title the user confirmed. Only this is written into the visual novel's .vnlib.json on import.</summary>
    public TitleMatch? Match
    {
        get => _match;
        set
        {
            if (SetProperty(ref _match, value)) NotifyMatch();
        }
    }

    /// <summary>Looking for a suggestion.</summary>
    public bool IsMatching
    {
        get => _isMatching;
        set
        {
            if (SetProperty(ref _isMatching, value)) NotifyMatch();
        }
    }

    /// <summary>The chip: the confirmed match, else the suggestion.</summary>
    public string? MatchText => (Match ?? Suggestion)?.ChipText;

    public bool HasMatch => Match != null;
    public bool HasSuggestion => Match == null && Suggestion != null;

    /// <summary>Nothing suggested or chosen: the row offers "Link to a title…".</summary>
    public bool CanLink => IsArchive && !IsMatching && Match == null && Suggestion == null;

    private void NotifyMatch()
    {
        OnPropertyChanged(nameof(MatchText));
        OnPropertyChanged(nameof(HasMatch));
        OnPropertyChanged(nameof(HasSuggestion));
        OnPropertyChanged(nameof(CanLink));
    }

    internal CancellationTokenSource? Cancellation { get; set; }

    private void Notify()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanImport));
    }
}
