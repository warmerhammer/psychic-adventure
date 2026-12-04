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

    private bool _isExpanded;
    private object? _expandedContent;

    /// <summary>Library only: its collections list is shown under it (it slides down and back up).</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged(nameof(IsExpanded));
        }
    }

    /// <summary>
    /// Library only: what is shown under the item while it's expanded, the window's LibraryShellViewModel (shown by
    /// LibraryNav). Null for the other items.
    /// </summary>
    public object? ExpandedContent
    {
        get => _expandedContent;
        set
        {
            if (ReferenceEquals(_expandedContent, value)) return;
            _expandedContent = value;
            OnPropertyChanged(nameof(ExpandedContent));
        }
    }
}
