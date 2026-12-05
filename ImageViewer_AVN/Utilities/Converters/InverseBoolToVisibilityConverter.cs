using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

/// <summary>True → Collapsed, false → Visible (the opposite of BooleanToVisibilityConverter).</summary>
public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not Visibility.Visible;
}
