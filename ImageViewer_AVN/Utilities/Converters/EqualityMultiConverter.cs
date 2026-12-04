using System.Globalization;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

/// <summary>True when every bound value equals the first one, e.g. "is this sort option the selected one".</summary>
public sealed class EqualityMultiConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        => values.Length > 1 && values.Skip(1).All(v => Equals(values[0], v));

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
