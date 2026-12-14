using System.Globalization;

namespace AnalyzerII.Core;

public static class Measurement
{
    public static double? Parse(string text)
    {
        if (text.Length == 0 || text.Any(char.IsWhiteSpace))
            return null;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && double.IsFinite(value) ? value : null;
    }
}
