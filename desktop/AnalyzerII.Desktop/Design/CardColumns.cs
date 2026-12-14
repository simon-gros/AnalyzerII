using System.Globalization;
using System.Windows.Data;

namespace AnalyzerII.Desktop;

/// The width is the available content band, not the physical monitor resolution.
public sealed class CardColumns : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double width ? width switch { >= 780 => 3, >= 520 => 2, _ => 1 } : 1;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
