using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Messaging;
using FluentIcons.Common;
using ImageViewer_AVN.Commands;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.Services.Library;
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

    /// <summary>A library folder was clicked: show the Library page with that collection (after NavigateEvent).</summary>
    public event EventHandler<Guid>? LibraryFolderRequested;

    private readonly LibraryService? _library;
    private NavMenuItem? _libraryItem;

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
            // Both fields first, then the notifications: unpinning closes the menu (it slides out), and
            // IsOverlayOpen must never read true in between, or a web page would swap itself for a snapshot.
            var wasOpen = _isOpen;
            _isPinned = value;
            _isOpen = value; // pinning keeps it open; unpinning closes it
            OnPropertyChanged(nameof(IsPinned));
            if (wasOpen != _isOpen) OnPropertyChanged(nameof(IsOpen));
            OnPropertyChanged(nameof(IsOverlayOpen));
        }
    }

    /// <summary>
    /// The menu is open over the page (not pinned beside it). Web pages swap to a snapshot meanwhile: WebView2 is a
    /// native window that would otherwise draw on top of the menu.
    /// </summary>
    public bool IsOverlayOpen => IsOpen && !IsPinned;


    public ObservableCollection<NavMenuItem> MenuItems { get; } = [];

    public NavigationSidebarViewModel(IMessenger messenger, LibraryService? library = null)
    {
        _library = library;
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

        if (_library != null)
        {
            // Raised on the UI thread after every rescan. Weak: the service outlives this window's view model.
            System.Windows.WeakEventManager<LibraryService, EventArgs>.AddHandler(_library,
                nameof(LibraryService.Changed), (_, _) => RefreshFolders());
            RefreshFolders();
        }
    }

    /// <summary>Mirrors the library's collections under the Library item: Read Later first, then by name.</summary>
    private void RefreshFolders()
    {
        if (_library == null || _libraryItem == null) return;
        var desired = _library.Collections
            .OrderByDescending(c => c.IsSystem)
            .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var folders = _libraryItem.Folders;

        // Keep existing rows (by id) so the list doesn't flicker on every rescan.
        for (var i = folders.Count - 1; i >= 0; i--)
            if (desired.All(c => c.Id != folders[i].Id)) folders.RemoveAt(i);

        for (var i = 0; i < desired.Count; i++)
        {
            var collection = desired[i];
            var row = folders.FirstOrDefault(f => f.Id == collection.Id);
            if (row == null)
            {
                var id = collection.Id;
                row = new NavFolderItem
                {
                    Id = id,
                    IsSystem = collection.IsSystem,
                    NavigateCommand = new RelayCommand(_ => OnFolderNavigate(id))
                };
                folders.Insert(i, row);
            }
            else if (folders.IndexOf(row) != i)
            {
                folders.Move(folders.IndexOf(row), i);
            }

            row.Name = collection.Name;
            row.Count = collection.Entries.Count;
        }
    }

    private void OnFolderNavigate(Guid collectionId)
    {
        OnNavigate(this, _libraryItem); // shows the Library page (and closes an unpinned menu)
        LibraryFolderRequested?.Invoke(this, collectionId);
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
        _libraryItem = localLibrary;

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