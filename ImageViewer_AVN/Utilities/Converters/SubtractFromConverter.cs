using System.Globalization;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

/// <summary>Returns <c>parameter - value</c> (both doubles), clamped at 0. E.g. the offset that leaves only
/// an element's top part showing: ConverterParameter = container height, value = header height.</summary>
public sealed class SubtractFromConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var amount = value is double d ? d : 0;
        var total = double.TryParse(parameter?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : 0;
        return Math.Max(0, total - amount);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
