using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageViewer_AVN.Services.Steam;

namespace ImageViewer_AVN.ViewModels.Workspaces.ImportManager;

/// <summary>
/// The Steam settings in the Import Manager's settings strip: turn the Steam library on or off, point it at Steam's
/// folder when the registry doesn't know it, auto-add new installs, and refresh. They live here (not on the Library
/// page) so they stay reachable when Steam isn't found and the Steam section is hidden.
/// </summary>
public sealed class SteamSettingsViewModel : ObservableObject
{
    private readonly ISteamSettings _settings;
    private readonly SteamLibraryService _steam;
    private readonly IImportDialogs _dialogs;
    private bool _isOpen;
    private string? _error;
    private bool _busy;

    public SteamSettingsViewModel(ISteamSettings settings, SteamLibraryService steam, IImportDialogs dialogs)
    {
        _settings = settings;
        _steam = steam;
        _dialogs = dialogs;
        ChooseSteamPathCommand = new AsyncRelayCommand(ChooseSteamPathAsync);
        UseDetectedSteamPathCommand = new AsyncRelayCommand(UseDetectedSteamPathAsync);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        steam.Changed += (_, _) => NotifyState();
    }

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (SetProperty(ref _isOpen, value) && value) NotifyState();
        }
    }

    /// <summary>"Enable Steam library". Off hides every Steam UI; links in collections still show.</summary>
    public bool SteamLibraryEnabled
    {
        get => _settings.SteamLibraryEnabled;
        set
        {
            if (value == _settings.SteamLibraryEnabled) return;
            _settings.SteamLibraryEnabled = value;
            OnPropertyChanged();
            _ = ApplyAsync();
        }
    }

    /// <summary>"Automatically add newly installed Steam VNs to the default collection" (only installs after turning it on).</summary>
    public bool AutoAddNewSteamVns
    {
        get => _settings.AutoAddNewSteamVns;
        set
        {
            if (value == _settings.AutoAddNewSteamVns) return;
            _settings.AutoAddNewSteamVns = value;
            OnPropertyChanged();
        }
    }

    public string SteamPathText =>
        _steam.SteamPath ?? _settings.SteamPathOverride ?? _steam.DetectedSteamPath ?? "Not found";

    public bool HasSteamPathOverride => _settings.SteamPathOverride != null;

    /// <summary>What the toggle in the strip says.</summary>
    public string Summary => !_settings.SteamLibraryEnabled
        ? "Off"
        : !_steam.IsAvailable
            ? "Steam not found"
            : VnCount switch
            {
                1 => "1 visual novel installed",
                var n => $"{n} visual novels installed"
            };

    public string StatusText => !_settings.SteamLibraryEnabled
        ? "The Steam library is off. Steam links already in your collections still show."
        : !_steam.IsAvailable
            ? "Steam wasn't found. Choose its folder (the one that holds \"steamapps\")."
            : $"Reading {_steam.LibraryFolders.Count} Steam library folder{(_steam.LibraryFolders.Count == 1 ? "" : "s")}: " +
              $"{VnCount} visual novel{(VnCount == 1 ? "" : "s")} and {_steam.Apps.Count - VnCount} other game{(_steam.Apps.Count - VnCount == 1 ? "" : "s")}.";

    private int VnCount => _steam.Apps.Count(a => a.IsVn);

    public string? Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    public ICommand ChooseSteamPathCommand { get; }
    public ICommand UseDetectedSteamPathCommand { get; }
    public ICommand RefreshCommand { get; }

    private async Task ChooseSteamPathAsync()
    {
        var picked = _dialogs.PickFolder("Choose Steam's folder (the one that holds \"steamapps\")",
            _steam.SteamPath ?? _steam.DetectedSteamPath);
        if (picked == null) return;
        if (!Directory.Exists(Path.Combine(picked, "steamapps")))
        {
            Error = "That folder has no \"steamapps\" folder. Choose Steam's own folder, for example C:\\Program Files (x86)\\Steam.";
            return;
        }

        _settings.SteamPathOverride = picked;
        await ApplyAsync();
    }

    private async Task UseDetectedSteamPathAsync()
    {
        _settings.SteamPathOverride = null;
        await ApplyAsync();
    }

    private Task RefreshAsync() => RunAsync(() => _steam.RefreshAsync(reloadCatalog: true));

    private Task ApplyAsync() => RunAsync(_steam.ApplySettingsAsync);

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        Error = null;
        try
        {
            await action();
        }
        catch (Exception e)
        {
            Error = $"Couldn't read Steam: {e.Message}";
        }
        finally
        {
            _busy = false;
            NotifyState();
        }
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(SteamLibraryEnabled));
        OnPropertyChanged(nameof(SteamPathText));
        OnPropertyChanged(nameof(HasSteamPathOverride));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(StatusText));
    }
}
