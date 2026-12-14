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
            var doc = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "xaml", "Design", name + ".xaml"));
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
                foreach (var series in new[] { "SeriesExp", "SeriesGold", "SeriesDrops" }) Contrast(series, surface); // chart lines and their axis labels (text)
            }
            Contrast("OnAccent", "Accent");
            Contrast("Ink", "Highlight");
            Contrast("Warning", "Highlight"); // event log "check" marker on a selected row
        }
        // The dashboard starts maximized, but retains ordinary Windows resize/restore behavior.
        var main = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "xaml", "MainWindow.xaml")).Root!;
        count++;
        if (main.Attribute("WindowState")?.Value != "Maximized")
            failures.Add("Design: main dashboard must start maximized");
        count++;
        if (main.Attribute("WindowStyle")?.Value == "None" || main.Attribute("ResizeMode")?.Value is "NoResize" or "CanMinimize"
            || main.Attribute("Topmost")?.Value == "True")
            failures.Add("Design: dashboard must keep normal window controls and avoid always-on-top");
        count += References(failures, previous!);
        return count;
    }

    // Implicit control templates live in Controls.xaml; a window-level implicit style without
    // BasedOn would silently drop them. Every Ui.* key used anywhere must exist.
    private static readonly string[] Templated = ["Button", "CheckBox", "ComboBox", "ComboBoxItem", "ListBox", "ListBoxItem", "Slider", "ScrollBar", "TextBox"];

    private static int References(List<string> failures, HashSet<string> palette)
    {
        var count = 0;
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var root = Path.Combine(AppContext.BaseDirectory, "xaml");
        var controls = XDocument.Load(Path.Combine(root, "Design", "Controls.xaml"));
        var defined = new HashSet<string>(palette);
        defined.UnionWith(controls.Root!.Elements().Select(e => e.Attribute(x + "Key")?.Value).OfType<string>());
        defined.Add("Ui.MotionAllowed"); // App.xaml
        var files = Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).Equals("Dark.xaml") && !Path.GetFileName(f).Equals("Light.xaml")).ToList();
        if (files.Count < 6) failures.Add($"Design: expected the desktop XAML files, found {files.Count}");
        var reference = new System.Text.RegularExpressions.Regex(@"(?:Dynamic|Static)Resource (Ui\.[A-Za-z]+)");
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var name = Path.GetRelativePath(root, file);
            foreach (System.Text.RegularExpressions.Match m in reference.Matches(text))
            {
                count++;
                if (!defined.Contains(m.Groups[1].Value)) failures.Add($"Design: {name} references undefined {m.Groups[1].Value}");
            }
            if (name.StartsWith("Design")) continue;
            foreach (var style in XDocument.Parse(text).Descendants().Where(e => e.Name.LocalName == "Style"))
            {
                var target = style.Attribute("TargetType")?.Value;
                if (target is null || style.Attribute(x + "Key") != null || !Templated.Contains(target)) continue;
                // Styles inside a control's own ItemContainerStyle/Style property are local by design.
                if (style.Parent?.Name.LocalName.EndsWith(".Resources") != true) continue;
                count++;
                if (style.Attribute("BasedOn") is null)
                    failures.Add($"Design: {name} implicit {target} style must use BasedOn to keep the shared template");
            }
        }
        return count;
    }
}
