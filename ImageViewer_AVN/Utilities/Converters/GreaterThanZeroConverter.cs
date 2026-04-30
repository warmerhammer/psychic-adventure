using System;
using System.Globalization;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

public sealed class GreaterThanZeroConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            // Handles int Count, long, etc.
            int i => i > 0,
            long l => l > 0,
            // Fallback: try parse
            _ => int.TryParse(value.ToString(), out var n) && n > 0
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}