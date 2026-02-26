using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FluentIcons.Common;
using FluentIcons.Wpf;
using ImageViewer.Data;

namespace ImageViewer.DataModels;

public class NavMenuItem : ObservableObject
{
    public string Title { get; init; } = string.Empty;
    public ICommand? NavigateCommand { get; set; }
    public Symbol Icon { get; set; }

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
                    var bgColor = (Color)Application.Current.TryFindResource("Blue100");
                    var fgColorBrush = (SolidColorBrush)Application.Current.TryFindResource("Blue700ColorBrush");

                    BackgroundColor = bgColor;
                    ForegroundColor = fgColorBrush;

                    break;
                case false:
                    fgColorBrush = (SolidColorBrush)Application.Current.TryFindResource("Gray700ColorBrush");

                    BackgroundColor = Colors.Transparent;
                    ForegroundColor = fgColorBrush;
                    break;
            }

            OnPropertyChanged(nameof(IsSelected));
            OnPropertyChanged(nameof(BackgroundColor));
            OnPropertyChanged(nameof(ForegroundColor));
        }
    }

    public Color BackgroundColor { get; set; } = Colors.Transparent;

    public SolidColorBrush ForegroundColor { get; set; } =
        (SolidColorBrush)Application.Current.TryFindResource("Gray700ColorBrush");
}