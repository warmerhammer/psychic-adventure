using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ImageViewer_AVN.Data.Enums;

namespace ImageViewer_AVN.Utilities.Converters.ImportManager;

/// <summary>
/// <see cref="ImportStatus"/> to a brush from the Inkwell (dark) palette in Colors.xaml, for the Import Manager.
/// <see cref="Part"/> picks which brush: the status badge's background or text, or the progress bar fill.
/// </summary>
public class InkStatusBrushConverter : IValueConverter
{
    public enum StatusBrushPart { BadgeBackground, BadgeForeground, Bar }

    public StatusBrushPart Part { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var tone = value switch
        {
            ImportStatus.Downloading or ImportStatus.Importing or ImportStatus.Extracting or ImportStatus.Syncing => "Active",
            ImportStatus.Imported => "Done",
            ImportStatus.Failed or ImportStatus.Rejected or ImportStatus.Cancelled => "Error",
            _ => "Waiting" // PendingImport, DownloadCompleted, IsTorrent
        };

        var key = (Part, tone) switch
        {
            (StatusBrushPart.BadgeBackground, "Active") => "Amber400Alpha15Brush",
            (StatusBrushPart.BadgeForeground, "Active") => "Amber400ColorBrush",
            (StatusBrushPart.Bar, "Active") => "Amber400ColorBrush",

            (StatusBrushPart.BadgeBackground, "Done") => "Green400Alpha15Brush",
            (StatusBrushPart.BadgeForeground, "Done") => "Green400ColorBrush",
            (StatusBrushPart.Bar, "Done") => "Green400ColorBrush",

            (StatusBrushPart.BadgeBackground, "Error") => "Red400Alpha15Brush",
            (StatusBrushPart.BadgeForeground, "Error") => "Red400ColorBrush",
            (StatusBrushPart.Bar, "Error") => "Red400ColorBrush",

            (StatusBrushPart.BadgeBackground, _) => "Ink800ColorBrush",
            (StatusBrushPart.BadgeForeground, _) => "Ink200ColorBrush",
            _ => "Ink500ColorBrush"
        };

        return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Transparent;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
