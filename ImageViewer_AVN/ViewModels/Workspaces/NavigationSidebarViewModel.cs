using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Messaging;
using FluentIcons.Common;
using ImageViewer_AVN.Commands;
using ImageViewer_AVN.DataModels;
using Wpf.Ui.Controls;

namespace ImageViewer_AVN.ViewModels.Workspaces;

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


    public ObservableCollection<NavMenuItem> MenuItems { get; } = [];

    public NavigationSidebarViewModel(IMessenger messenger)
    {
        messenger.Register<NavigateTo>(this,
            (n, msg) =>
            {
                var menuItem = MenuItems.FirstOrDefault(x => x.Title == msg.NavigateName);
                OnNavigate(this, menuItem ?? _selectedMenuItem);
            }
        );
        DisplayName = "Navigation Sidebar";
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

        var localLibrary = new NavMenuItem
        {
            Title = "Library",
            Icon = Symbol.Library,
            IsLibrary = true
        };

        var importManager = new NavMenuItem
        {
            Title = "Import Manager",
            Icon = Symbol.ArrowDownload
        };

        // attach NavCommands
        browserPage.NavigateCommand = new RelayCommand(_ => OnNavigate(this, browserPage));
        importManager.NavigateCommand = new RelayCommand(_ => OnNavigate(this, importManager));
        localLibrary.NavigateCommand = new RelayCommand(_ => OnNavigate(this, localLibrary));
        localLibrary.IsSelected = true;
        _selectedMenuItem = localLibrary;

        // Add to menu
        MenuItems.Add(browserPage);
        MenuItems.Add(importManager);
        MenuItems.Add(localLibrary);
    }

    /// <summary>Shows a page in this window only (a NavigateTo message reaches the sidebar of every window).</summary>
    public void Navigate(string title) => OnNavigate(this, MenuItems.FirstOrDefault(x => x.Title == title));

    private void OnNavigate(object sender, NavMenuItem? navMenuItem)
    {
        if (navMenuItem is null || _selectedMenuItem == null) return;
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