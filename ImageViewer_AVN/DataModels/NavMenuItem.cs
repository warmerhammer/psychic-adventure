using System.Collections.ObjectModel;
using System.Windows.Input;
using FluentIcons.Common;
using ImageViewer_AVN.Commands;

namespace ImageViewer_AVN.DataModels;

/// <summary>
/// One entry in the navigation sidebar. Its look (rest / hover / selected) comes from the NavMenuItem template in
/// NavigationSidebarResources.xaml, driven by <see cref="IsSelected"/>.
/// </summary>
public class NavMenuItem : ObservableObject
{
    private bool _isSelected;

    public string Title { get; init; } = string.Empty;
    public ICommand? NavigateCommand { get; set; }

    public ICommand ToggleExpandCommand => new RelayCommand(_ =>
    {
        if (!IsLibrary) return;
        IsExpanded = !IsExpanded;
        OnPropertyChanged(nameof(IsExpanded));
    });

    public Symbol Icon { get; set; }

    public bool IsLibrary { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged(nameof(IsSelected));
        }
    }

    public bool IsExpanded { get; set; }

    /// <summary>Library only: the library's folders (collections), shown under the item while it's expanded.</summary>
    public ObservableCollection<NavFolderItem> Folders { get; } = [];
}

/// <summary>One library folder (collection) under the Library item of the navigation sidebar.</summary>
public class NavFolderItem : ObservableObject
{
    private string _name = string.Empty;
    private int _count;

    public Guid Id { get; init; }

    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            _name = value;
            OnPropertyChanged(nameof(Name));
        }
    }

    /// <summary>How many visual novels are in the folder.</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            OnPropertyChanged(nameof(Count));
        }
    }

    /// <summary>Read Later (bookmark icon instead of a folder).</summary>
    public bool IsSystem { get; init; }

    public ICommand? NavigateCommand { get; set; }
}
