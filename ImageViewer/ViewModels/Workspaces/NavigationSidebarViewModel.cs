using System.Collections.ObjectModel;
using System.Windows.Input;
using FluentIcons.Common;
using ImageViewer.Commands;
using ImageViewer.DataModels;

namespace ImageViewer.ViewModels.Workspaces;

public class NavigationSidebarViewModel : WorkspaceViewModel
{
    private NavMenuItem? _selectedMenuItem;
    public new ICommand CloseCommand { get; }
    public ICommand OpenCommand { get; }
    public event EventHandler<string>? NavigateEvent;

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
        DisplayName = "Navigation Sidebar";
        MenuItems = [];
        CloseCommand = new RelayCommand(_ => OnClose());
        OpenCommand = new RelayCommand(_ => OnOpen());

        ConstructMenu();
    }

    private void ConstructMenu()
    {
        // instantiate menu items
        var browserPage = new NavMenuItem
        {
            Title = "Browser",
            Icon = Symbol.Globe
        };

        var downloadManager = new NavMenuItem
        {
            Title = "Download Manager",
            Icon = Symbol.ArrowDownload
        };


        // attach NavCommands
        browserPage.NavigateCommand = new RelayCommand(_ => OnNavigate(this, browserPage));
        browserPage.IsSelected = true;
        _selectedMenuItem = browserPage;

        downloadManager.NavigateCommand = new RelayCommand(_ => OnNavigate(this, downloadManager));

        // Add to menu
        MenuItems.Add(browserPage);
        MenuItems.Add(downloadManager);
    }

    private void OnNavigate(object sender, NavMenuItem navMenuItem)
    {
        if (_selectedMenuItem is null) return;
        _selectedMenuItem.IsSelected = false;
        navMenuItem.IsSelected = true;
        _selectedMenuItem = navMenuItem;
        NavigateEvent?.Invoke(sender, navMenuItem.Title);
        OnClose();
    }

    private void OnOpen()
    {
        IsOpen = true;
        OnPropertyChanged(nameof(IsOpen));
    }

    private void OnClose()
    {
        IsOpen = false;
        OnPropertyChanged(nameof(IsOpen));
    }
}