using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.Utilities.Converters.DownloadManager
{
    // ── Grayscale converters ───────────────────────────────────────────────────

    public class GsStatusToBarBrushConverter : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c)
        {
            return value switch
            {
                ImportStatus.DownloadCompleted => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray700ColorBrush"),
                ImportStatus.Imported => (SolidColorBrush)Application.Current.TryFindResource(
                    "Green700ColorBrush"),
                ImportStatus.Importing => (SolidColorBrush)Application.Current.TryFindResource(
                    "Blue700ColorBrush"),
                ImportStatus.Extracting => (SolidColorBrush)Application.Current.TryFindResource(
                    "Blue700ColorBrush"),
                ImportStatus.Syncing => (SolidColorBrush)Application.Current.TryFindResource(
                    "Blue700ColorBrush"),
                ImportStatus.PendingImport => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray500ColorBrush"),
                ImportStatus.Failed => (SolidColorBrush)Application.Current.TryFindResource("Gray100ColorBrush"),
                ImportStatus.Rejected => (SolidColorBrush)Application.Current.TryFindResource("Gray100ColorBrush"),
                _ => (SolidColorBrush)Application.Current.TryFindResource("TransparentColorBrush")
            };
        }

        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    public class GsStatusToBadgeBgConverter : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c)
        {
            return value switch
            {
                ImportStatus.DownloadCompleted => (SolidColorBrush)Application.Current.TryFindResource(
                    "TransparentColorBrush"),
                ImportStatus.Imported => (SolidColorBrush)Application.Current.TryFindResource(
                    "TransparentColorBrush"),
                ImportStatus.Importing => (SolidColorBrush)Application.Current.TryFindResource(
                    "TransparentColorBrush"),
                ImportStatus.Extracting => (SolidColorBrush)Application.Current.TryFindResource(
                    "TransparentColorBrush"),
                ImportStatus.Syncing => (SolidColorBrush)Application.Current.TryFindResource(
                    "TransparentColorBrush"),
                ImportStatus.Failed => (SolidColorBrush)Application.Current.TryFindResource("Red50ColorBrush"),
                ImportStatus.PendingImport => (SolidColorBrush)Application.Current.TryFindResource(
                    "TransparentColorBrush"),
                ImportStatus.Rejected => (SolidColorBrush)Application.Current.TryFindResource("Red50ColorBrush"),
                _ => (SolidColorBrush)Application.Current.TryFindResource("TransparentColorBrush")
            };
        }

        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    public class GsStatusToBadgeFgConverter : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c)
        {
            return value switch
            {
                ImportStatus.DownloadCompleted => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray900ColorBrush"),
                ImportStatus.Imported => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray900ColorBrush"),
                ImportStatus.Importing => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray600ColorBrush"),
                ImportStatus.Extracting => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray600ColorBrush"),
                ImportStatus.Syncing => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray600ColorBrush"),
                ImportStatus.Failed => (SolidColorBrush)Application.Current.TryFindResource("Red800ColorBrush"),
                ImportStatus.PendingImport => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray500ColorBrush"),
                ImportStatus.Rejected => (SolidColorBrush)Application.Current.TryFindResource("Red800ColorBrush"),
                _ => (SolidColorBrush)Application.Current.TryFindResource("Gray500ColorBrush")
            };
        }

        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    // ── Shared ────────────────────────────────────────────────────────────────

    public class StatusToVisibilityConverter : IValueConverter
    {
        public ImportStatus TargetStatus { get; set; }

        public object Convert(object? value, Type t, object? p, CultureInfo c)
        {
            if (value is not ImportStatus status) return Visibility.Collapsed;
            return status == TargetStatus ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }

    public class ProgressToWidthConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type t, object p, CultureInfo c)
        {
            if (values[0] is double progress && values[1] is double totalWidth)
                return Math.Max(0, totalWidth * progress / 100.0);
            return 0.0;
        }

        public object[] ConvertBack(object v, Type[] t, object p, CultureInfo c) => Array.Empty<object>();
    }
}