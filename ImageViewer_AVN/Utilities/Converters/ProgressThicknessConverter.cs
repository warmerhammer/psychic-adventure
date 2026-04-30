using System.Globalization;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

internal class ProgressThicknessConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values[0] is double progress &&
            values[1] is double maximum &&
            values[2] is double totalWidth &&
            maximum > 0)
        {
            return (progress / maximum) * totalWidth;
        }

        return 0.0d;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}