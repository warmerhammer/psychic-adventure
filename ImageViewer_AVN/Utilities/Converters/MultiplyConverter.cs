using System.Globalization;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

/// <summary>Returns <c>value * parameter</c> (both doubles). E.g. a 16:9 height from a width:
/// ConverterParameter = 0.5625, value = ActualWidth.</summary>
public sealed class MultiplyConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var amount = value is double d && !double.IsNaN(d) ? d : 0;
        var factor = double.TryParse(parameter?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 1;
        return amount * factor;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
