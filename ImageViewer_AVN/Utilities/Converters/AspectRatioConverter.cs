using System.Globalization;
using System.Windows.Data;

namespace ImageViewer_AVN.Utilities.Converters;

public class AspectRatioConverter : IValueConverter
{
    // value = width (double); parameter = "W:H" or single double (height/width)
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is double w)
        {
            double ratio = ParseRatio(parameter);
            return Math.Max(0, w * ratio); // height
        }

        return 0d;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    private static double ParseRatio(object parameter)
    {
        if (parameter is string s)
        {
            if (s.Contains(":"))
            {
                var parts = s.Split(':');
                if (parts.Length == 2 &&
                    double.TryParse(parts[0], NumberStyles.Any, CultureInfo.InvariantCulture, out var aw) &&
                    double.TryParse(parts[1], NumberStyles.Any, CultureInfo.InvariantCulture, out var ah) &&
                    aw > 0)
                    return ah / aw; // height / width
            }
            else if (double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var hOverW))
            {
                return hOverW;
            }
        }

        return 1.0 / 2.0; // default 1:2
    }
}