using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

public class ViewModeToVisibilityConverter : IValueConverter
{
    // ConverterParameter should be "Grid" or "List"
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}