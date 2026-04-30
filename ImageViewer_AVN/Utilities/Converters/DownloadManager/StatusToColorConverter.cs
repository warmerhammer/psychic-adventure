using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.Utilities.Converters.DownloadManager;

public class StatusToColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is DownloadStatus status)
        {
            return status switch
            {
                DownloadStatus.Pending => Application.Current.TryFindResource("Gray400ColorBrush"),
                DownloadStatus.DownloadActive => Application.Current.TryFindResource("Blue500ColorBrush"),
                DownloadStatus.DownloadCompleted => Application.Current.TryFindResource("Green500ColorBrush"),
                DownloadStatus.Failed => Application.Current.TryFindResource("Red500ColorBrush"),
                _ => new SolidColorBrush(Colors.Transparent)
            };
        }

        return new SolidColorBrush(Colors.Transparent);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}