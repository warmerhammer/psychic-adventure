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

    /// <summary>The thumbtack: pins the menu open beside the page, or unpins (and closes) it.</summary>
    public ICommand TogglePinCommand { get; }
    public event EventHandler<string>? NavigateEvent;

    private bool _isOpen;
    private bool _isPinned;

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (_isOpen == value) return;
            _isOpen = value;
            OnPropertyChanged(nameof(IsOpen));
            OnPropertyChanged(nameof(IsOverlayOpen));
        }
    }

    /// <summary>
    /// Pinned: the menu stays open in its own column and the window lays the page out beside it, so nothing is
    /// under it. Unpinned: it slides out over the page when opened and closes after navigating.
    /// </summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            OnPropertyChanged(nameof(IsPinned));
            OnPropertyChanged(nameof(IsOverlayOpen));
            IsOpen = value; // pinning keeps it open; unpinning closes it
        }
    }

    /// <summary>
    /// The menu is open over the page (not pinned beside it). Web pages swap to a snapshot meanwhile: WebView2 is a
    /// native window that would otherwise draw on top of the menu.
    /// </summary>
    public bool IsOverlayOpen => IsOpen && !IsPinned;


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
        TogglePinCommand = new RelayCommand(_ => IsPinned = !IsPinned);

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

    private void OnOpen() => IsOpen = true;

    // A pinned menu stays open (navigating and the backdrop don't close it).
    private void OnClose()
    {
        if (!IsPinned) IsOpen = false;
    }
}