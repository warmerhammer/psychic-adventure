using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.DownloadManager;

namespace ImageViewer.Utilities.Converters.DownloadManager
{
    // ── Grayscale converters ───────────────────────────────────────────────────

    public class GsStatusToBarBrushConverter : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            return (ImportStatus)value switch
            {
                ImportStatus.Imported => (SolidColorBrush)Application.Current.TryFindResource(
                    "Green800ColorBrush"),
                ImportStatus.Importing => (SolidColorBrush)Application.Current.TryFindResource(
                    "Blue800ColorBrush"),
                ImportStatus.Failed => (SolidColorBrush)Application.Current.TryFindResource("Gray300ColorBrush"),
                ImportStatus.PendingImport => (SolidColorBrush)Application.Current.TryFindResource(
                    "Gray100ColorBrush"),
                _ => (SolidColorBrush)Application.Current.TryFindResource("TransparentColorBrush")
            };
        }

        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    public class GsStatusToBadgeBgConverter : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            return (ImportStatus)value switch
            {
                ImportStatus.Imported => (SolidColorBrush)Application.Current.TryFindResource(
                    "Green50ColorBrush"),
                ImportStatus.Importing => (SolidColorBrush)Application.Current.TryFindResource(
                    "Blue50ColorBrush"),
                ImportStatus.Failed => (SolidColorBrush)Application.Current.TryFindResource("Gray300ColorBrush"),
                ImportStatus.PendingImport => (SolidColorBrush)Application.Current.TryFindResource(
                    "Red50ColorBrush"),
                _ => (SolidColorBrush)Application.Current.TryFindResource("TransparentColorBrush")
            };
        }

        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    public class GsStatusToBadgeFgConverter : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            return (ImportStatus)value switch
            {
                ImportStatus.Imported => (SolidColorBrush)Application.Current.TryFindResource(
                    "Green800ColorBrush"),
                ImportStatus.Importing => (SolidColorBrush)Application.Current.TryFindResource(
                    "Blue800ColorBrush"),
                ImportStatus.Failed => (SolidColorBrush)Application.Current.TryFindResource("Gray800ColorBrush"),
                ImportStatus.PendingImport => (SolidColorBrush)Application.Current.TryFindResource(
                    "Red800ColorBrush"),
                _ => (SolidColorBrush)Application.Current.TryFindResource("Gray900ColorBrush")
            };
        }

        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    // ── Shared ────────────────────────────────────────────────────────────────

    public class StatusToVisibilityConverter : IValueConverter
    {
        public ImportStatus TargetStatus { get; set; }

        public object Convert(object value, Type t, object p, CultureInfo c)
            => (ImportStatus)value == TargetStatus ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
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