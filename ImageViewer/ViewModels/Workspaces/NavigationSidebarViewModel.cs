using System.Collections.ObjectModel;
using System.Windows.Input;
using FluentIcons.Common;
using ImageViewer.Commands;
using ImageViewer.DataModels;

namespace ImageViewer.ViewModels.Workspaces;

public class NavigationSidebarViewModel : WorkspaceViewModel
{
    public ICommand CloseCommand { get; }
    public ICommand OpenCommand { get; }
    private bool _isOpen;

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            _isOpen = value;
            OnPropertyChanged(nameof(IsOpen));
        }
    }

    public ObservableCollection<NavMenuItem> MenuItems { get; }

    public NavigationSidebarViewModel()
    {
        MenuItems = [];
        CloseCommand = new RelayCommand(_ => OnClose());
        OpenCommand = new RelayCommand(_ => OnOpen());

        ConstructMenu();
    }

    private void ConstructMenu()
    {
        var browserPage = new NavMenuItem
        {
            Title = "Browser",
            Icon = Symbol.Globe,
        };

        var downloadPage = new NavMenuItem
        {
            Title = "Download Manager",
            Icon = Symbol.ArrowDownload,
        };

        MenuItems.Add(browserPage);
        MenuItems.Add(downloadPage);
        browserPage.IsSelected = true;
    }

    public void OnOpen()
    {
        IsOpen = true;
    }

    private void OnClose()
    {
        IsOpen = false;
    }
}