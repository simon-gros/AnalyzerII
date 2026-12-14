using System.Globalization;
using System.Windows.Data;

namespace AnalyzerII.Desktop;

/// <summary>
/// Card columns from the available content width (not the monitor resolution). Without a
/// parameter: 1/2/3 columns for the large tool cards. With a parameter (minimum card width in
/// device-independent pixels): as many columns as fit, between 1 and 6.
/// </summary>
public sealed class CardColumns : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double width) return 1;
        if (parameter is string text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var min) && min > 0)
            return Math.Clamp((int)(width / min), 1, 6);
        return width switch { >= 780 => 3, >= 520 => 2, _ => 1 };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
