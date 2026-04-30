using System.Globalization;
using System.Windows.Data;
using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.Utilities.Converters.DownloadManager;

public class StatusToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is DownloadStatus status)
        {
            return status switch
            {
                DownloadStatus.Pending => "Waiting...",
                DownloadStatus.DownloadActive => "Downloading...",
                DownloadStatus.DownloadCompleted => "Complete",
                DownloadStatus.Failed => "Failed",
                _ => string.Empty
            };
        }

        return string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}