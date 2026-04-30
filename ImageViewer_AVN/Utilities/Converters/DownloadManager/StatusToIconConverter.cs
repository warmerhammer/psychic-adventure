using System.Globalization;
using System.Windows.Data;
using FluentIcons.Common;
using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.Utilities.Converters.DownloadManager;

public class StatusToIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DownloadStatus status) return null;

        return status switch
        {
            DownloadStatus.Pending => Symbol.Clock,
            DownloadStatus.DownloadActive => Symbol.PlayCircle,
            DownloadStatus.DownloadCompleted => Symbol.CheckmarkCircle,
            DownloadStatus.Failed => Symbol.ErrorCircle,
            _ => throw new Exception("StatusToIconConverter > Convert() Error :: Unknown Status")
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}