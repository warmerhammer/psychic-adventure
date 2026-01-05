using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Windows.UI.Composition;
using FluentIcons.Common;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.View.Browser;
using Microsoft.Web.WebView2.Core;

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
    private ObservableCollection<ImportIntentRowViewModel> _activeIntents;
    private string _loaderAnimationType = "None";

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
    public ICommand UpdateImportStatusCommand { get; }
    public ICommand ClosePanelCommand { get; }

    public ImportPanelViewModel()
    {
        _isVisible = true;
        _headerText = "Add content to your library";
        _progress = 0;
        _detailText =
            "Navigate to a website and download content > ComicGallery will automatically add it to your library.";
        _selectedSymbol = Symbol.DocumentAdd;
        _iconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
        _importStatus = "AddContentMessage";
        _showActions = false;
        OpenDownloadFolderCommand = new RelayCommand(_ => OnOpenDownloadFolder());
        SelectFileCommand = new RelayCommand(_ => OnSelectFileCommand());
        CancelCommand = new RelayCommand(_ => OnCancelCommand());
        ClosePanelCommand = new RelayCommand(_ => OnClosePanel());
        UpdateImportStatusCommand = new RelayCommand(status => OnUpdateImportPanel((ImportStatus)status!));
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

    private void OnUpdateImportPanel(ImportStatus status)
    {
        IsVisible = true;
        ShowActions = false;
        LoaderAnimationType = "None";

        switch (status)
        {
            case ImportStatus.AddContentMessage:
                SelectedSymbol = Symbol.DocumentAdd;
                Header = "Add content to your library";
                Detail =
                    "Navigate to a website and download content. ComicGallery will then add it to your library.";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                CurrentImportStatus = "AddContentMessage";
                break;
            case ImportStatus.PendingDownload:
                if (!IfDocumentAlreadyExists())
                {
                    SelectedSymbol = Symbol.DocumentArrowUp;
                    Header = "Import pending";
                    Detail = "Downloading to default folder. The content will be automatically added to your library.";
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
                Detail = "Preparing import...";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                CurrentImportStatus = "DownloadCompleted";
                LoaderAnimationType = "Rotate";
                break;
            case ImportStatus.Importing:
                SelectedSymbol = Symbol.ArrowSync;
                Header = "Importing...";
                Detail = "Building manifest and cover thumbnail.";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Blue500ColorBrush"]!;
                CurrentImportStatus = "Importing";
                LoaderAnimationType = "Rotate";
                break;
            case ImportStatus.Imported:
                SelectedSymbol = Symbol.CheckmarkCircle;
                Header = "Ready";
                Detail = "Click to view in Reader";
                IconColor = (SolidColorBrush)Application.Current?.Resources["Green500ColorBrush"]!;
                CurrentImportStatus = "Imported";
                break;
            case ImportStatus.Failed:
                SelectedSymbol = Symbol.ErrorCircle;
                Header = "Import failed";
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
}