using System.Xml.Linq;

internal static class DesignTests
{
    private static double Luminance(string color)
    {
        double Linear(int start)
        {
            var channel = Convert.ToByte(color.Substring(start, 2), 16) / 255.0;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        if (color.Length != 7 || color[0] != '#') throw new InvalidDataException("Expected opaque RGB palette.");
        return 0.2126 * Linear(1) + 0.7152 * Linear(3) + 0.0722 * Linear(5);
    }

    public static int Run(List<string> failures)
    {
        var count = 0;
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        HashSet<string>? previous = null;
        foreach (var name in new[] { "Dark", "Light" })
        {
            var doc = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Design", name + ".xaml"));
            var colors = doc.Root!.Elements().ToDictionary(e => e.Attribute(x + "Key")!.Value,
                e => Luminance(e.Attribute("Color")!.Value));
            if (previous != null && !previous.SetEquals(colors.Keys)) failures.Add("Palette keys differ");
            previous = colors.Keys.ToHashSet();
            void Contrast(string text, string background, double minimum = 4.5)
            {
                count++;
                var a = colors["Ui." + text];
                var b = colors["Ui." + background];
                var ratio = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
                if (ratio < minimum) failures.Add($"{name} {text}/{background} contrast {ratio:F2} below {minimum}");
            }
            foreach (var surface in new[] { "Canvas", "Surface", "Raised" })
            {
                foreach (var text in new[] { "Ink", "Muted", "Accent", "Warning" }) Contrast(text, surface);
                Contrast("Focus", surface, 3);
            }
            Contrast("OnAccent", "Accent");
            Contrast("Ink", "Highlight");
        }
        return count;
    }
}
