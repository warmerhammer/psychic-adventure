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
}
