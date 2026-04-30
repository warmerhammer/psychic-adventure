using System.DirectoryServices.ActiveDirectory;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FluentIcons.Common;
using ImageViewer_AVN.Commands;

namespace ImageViewer_AVN.DataModels;

public class NavMenuItem : ObservableObject
{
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

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            switch (_isSelected)
            {
                case true:
                    var bgColor = (Color)Application.Current.TryFindResource("Blue200");
                    var fgColorBrush = (SolidColorBrush)Application.Current.TryFindResource("Gray900ColorBrush");

                    BorderColor = (SolidColorBrush)Application.Current.TryFindResource("Gray700ColorBrush");
                    BackgroundColor = bgColor;
                    ForegroundColor = fgColorBrush;

                    break;
                case false:
                    fgColorBrush = (SolidColorBrush)Application.Current.TryFindResource("Gray900ColorBrush");

                    BorderColor = (SolidColorBrush)Application.Current.TryFindResource("TransparentColorBrush");
                    BackgroundColor = Colors.Transparent;
                    ForegroundColor = fgColorBrush;
                    break;
            }

            OnPropertyChanged(nameof(IsSelected));
            OnPropertyChanged(nameof(BackgroundColor));
            OnPropertyChanged(nameof(ForegroundColor));
            OnPropertyChanged(nameof(BorderColor));
        }
    }

    public bool IsExpanded { get; set; }

    public SolidColorBrush BorderColor { get; set; } =
        (SolidColorBrush)Application.Current.TryFindResource("TransparentColorBrush");

    public Color BackgroundColor { get; set; } = Colors.Transparent;

    public SolidColorBrush ForegroundColor { get; set; } =
        (SolidColorBrush)Application.Current.TryFindResource("Gray700ColorBrush");
}