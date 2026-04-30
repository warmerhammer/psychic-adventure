namespace ImageViewer_AVN.Utilities.Converters;

public sealed class RectFromSizeConverter : System.Windows.Data.IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (values.Length >= 2 &&
            values[0] is double w &&
            values[1] is double h &&
            w > 0 && h > 0)
        {
            return new System.Windows.Rect(0, 0, w, h);
        }

        return System.Windows.Rect.Empty;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter,
        System.Globalization.CultureInfo culture)
        => throw new NotImplementedException();
}