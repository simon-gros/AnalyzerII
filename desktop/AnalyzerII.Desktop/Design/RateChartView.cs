using AnalyzerII.Core.Shell;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AnalyzerII.Desktop;

/// <summary>
/// P32 layered rate chart: one common minute axis, one labelled unit axis per series (first on
/// the left, the rest on the right), distinct colour and dash per series, legend toggles, and a
/// readout with exact values for the minute under the mouse or keyboard cursor. Gaps break the
/// line and are shaded; they are never drawn as zero. Unlike units are never stacked.
/// </summary>
public sealed class RateChartView : DockPanel
{
    public static readonly DependencyProperty ChartProperty = DependencyProperty.Register(
        nameof(Chart), typeof(RateChart), typeof(RateChartView), new PropertyMetadata(null, (d, _) => ((RateChartView)d).Rebuild()));

    public RateChart? Chart { get => (RateChart?)GetValue(ChartProperty); set => SetValue(ChartProperty, value); }

    private readonly WrapPanel legend = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock readout = new() { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly Plot plot;

    public RateChartView()
    {
        plot = new Plot(this);
        readout.SetResourceReference(TextBlock.ForegroundProperty, "Ui.Muted");
        AutomationProperties.SetLiveSetting(readout, AutomationLiveSetting.Polite);
        SetDock(legend, Dock.Top);
        SetDock(readout, Dock.Bottom);
        Children.Add(legend);
        Children.Add(readout);
        Children.Add(plot);
        Rebuild();
    }

    internal HashSet<string> Hidden { get; } = [];

    private void Rebuild()
    {
        legend.Children.Clear();
        Hidden.Clear();
        plot.Selected = null;
        var chart = Chart;
        if (chart is null)
        {
            readout.Text = "";
            AutomationProperties.SetName(plot, "Rate chart, no data");
            plot.InvalidateVisual();
            return;
        }
        for (var i = 0; i < chart.Series.Length; i++)
        {
            var series = chart.Series[i];
            var swatch = new System.Windows.Shapes.Line { X1 = 0, X2 = 22, Y1 = 6, Y2 = 6, StrokeThickness = 3, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, StrokeDashArray = Dash(i) };
            swatch.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, SeriesKey(i));
            var box = new CheckBox
            {
                IsChecked = true,
                Margin = new Thickness(0, 0, 18, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { swatch, new TextBlock { Text = $"{series.Label} ({series.Unit})" } } },
            };
            AutomationProperties.SetName(box, $"Show {series.Label} ({series.Unit})");
            var id = series.Id;
            box.Checked += (_, _) => { Hidden.Remove(id); ShowMinute(plot.Selected); plot.InvalidateVisual(); };
            box.Unchecked += (_, _) => { Hidden.Add(id); ShowMinute(plot.Selected); plot.InvalidateVisual(); };
            legend.Children.Add(box);
        }
        AutomationProperties.SetName(plot, Summary(chart));
        readout.Text = "Point at the chart or focus it and use Left/Right for exact values.";
        plot.InvalidateVisual();
    }

    internal static string SeriesKey(int index) => index switch { 0 => "Ui.SeriesExp", 1 => "Ui.SeriesGold", _ => "Ui.SeriesDrops" };
    internal static DoubleCollection? Dash(int index) => index switch { 0 => null, 1 => [4, 2], _ => [1, 1.6] };

    private static string Summary(RateChart chart)
    {
        var parts = chart.Series.Select(s =>
        {
            var latest = s.Points.LastOrDefault(p => p is not null);
            return latest is double v ? $"{s.Label} latest {ChartScale.Label(v)} {s.Unit}" : $"{s.Label} no data";
        });
        return $"Rate chart over {chart.SpanMinutes} minutes: {string.Join(", ", parts)}";
    }

    internal void ShowMinute(int? minute)
    {
        var chart = Chart;
        if (chart is null || minute is not int m) return;
        var values = chart.Series.Where(s => !Hidden.Contains(s.Id)).Select(s =>
            s.Points[m] is double v ? $"{s.Label} {v.ToString("N1", CultureInfo.CurrentCulture)} {s.Unit}" : $"{s.Label} no data (gap)");
        readout.Text = $"Minute {m}: {string.Join("  ·  ", values)}";
    }

    private sealed class Plot : FrameworkElement
    {
        private const double AxisWidth = 58, Top = 18, Bottom = 24;
        private readonly RateChartView owner;
        public int? Selected;

        private static readonly DependencyProperty[] BrushProps = Enumerable.Range(0, 7)
            .Select(i => DependencyProperty.Register("Brush" + i, typeof(Brush), typeof(Plot),
                new FrameworkPropertyMetadata(System.Windows.Media.Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender)))
            .ToArray();
        private static readonly string[] Keys = ["Ui.Ink", "Ui.Muted", "Ui.Line", "Ui.Raised", "Ui.SeriesExp", "Ui.SeriesGold", "Ui.SeriesDrops"];

        public Plot(RateChartView owner)
        {
            this.owner = owner;
            MinHeight = 200;
            Focusable = true;
            ClipToBounds = true;
            // Resource references keep the chart in step with theme switches.
            for (var i = 0; i < Keys.Length; i++) SetResourceReference(BrushProps[i], Keys[i]);
            FocusVisualStyle = null;
        }

        private Brush B(int i) => (Brush)GetValue(BrushProps[i]);

        private Rect Area(RateChart chart)
        {
            var right = Math.Max(0, chart.Series.Length - 1) * AxisWidth;
            return new Rect(AxisWidth, Top, Math.Max(1, ActualWidth - AxisWidth - right - 8), Math.Max(1, ActualHeight - Top - Bottom));
        }

        private double X(Rect area, int minute, int span) => area.Left + (span <= 1 ? 0 : area.Width * minute / (span - 1));

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(RenderSize));
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var culture = CultureInfo.CurrentCulture;
            FormattedText Text(string s, Brush brush, double size = 11) =>
                new(s, culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, dpi);
            var chart = owner.Chart;
            if (chart is null || chart.Series.Length == 0 || chart.SpanMinutes < 1)
            {
                var message = Text("No rate data. EXP, gold and drop rates need recognised chat and loot (P32).", B(1), 13);
                message.MaxTextWidth = Math.Max(40, ActualWidth - 40);
                message.TextAlignment = TextAlignment.Center;
                dc.DrawText(message, new Point((ActualWidth - message.MaxTextWidth) / 2, (ActualHeight - message.Height) / 2));
                return;
            }
            var area = Area(chart);

            // Gap bands: minutes where no visible series has a value.
            var visible = chart.Series.Select((s, i) => (s, i)).Where(p => !owner.Hidden.Contains(p.s.Id)).ToList();
            var step = chart.SpanMinutes <= 1 ? area.Width : area.Width / (chart.SpanMinutes - 1);
            for (var m = 0; m < chart.SpanMinutes; m++)
            {
                if (visible.Count == 0 || visible.Any(p => p.s.Points[m] is not null)) continue;
                var x = X(area, m, chart.SpanMinutes);
                dc.DrawRectangle(B(3), null, new Rect(Math.Max(area.Left, x - step / 2), area.Top, Math.Min(step, area.Right - Math.Max(area.Left, x - step / 2)), area.Height));
            }

            // Grid: shared fractions; every axis labels the same five lines in its own unit.
            var grid = new Pen(B(2), 1);
            for (var k = 0; k <= 4; k++)
            {
                var y = area.Bottom - area.Height * k / 4;
                dc.DrawLine(grid, new Point(area.Left, y), new Point(area.Right, y));
            }
            for (var m = 0; m < chart.SpanMinutes; m += 5)
            {
                var label = Text(m == 0 ? "0 min" : $"{m}", B(1));
                dc.DrawText(label, new Point(X(area, m, chart.SpanMinutes) - label.Width / 2, area.Bottom + 5));
            }

            for (var i = 0; i < chart.Series.Length; i++)
            {
                var series = chart.Series[i];
                var brush = B(4 + Math.Min(i, 2));
                var max = ChartScale.NiceMax(series.Points);
                var axisX = i == 0 ? area.Left - 6 : area.Right + 6 + (i - 1) * AxisWidth;
                var hidden = owner.Hidden.Contains(series.Id);
                var axisBrush = hidden ? B(1) : brush;
                var unit = Text(series.Unit, axisBrush, 11);
                dc.DrawText(unit, new Point(i == 0 ? axisX - unit.Width : axisX, 0));
                for (var k = 0; k <= 4; k++)
                {
                    var t = Text(ChartScale.Label(max * k / 4), axisBrush);
                    var y = area.Bottom - area.Height * k / 4 - t.Height / 2;
                    dc.DrawText(t, new Point(i == 0 ? axisX - t.Width : axisX, y));
                }
                if (hidden) continue;
                var pen = new Pen(brush, 2.4) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                if (Dash(i) is DoubleCollection dash) pen.DashStyle = new DashStyle(dash, 0);
                foreach (var (start, values) in ChartScale.Runs(series.Points))
                {
                    Point P(int j) => new(X(area, start + j, chart.SpanMinutes), area.Bottom - area.Height * Math.Clamp(values[j] / max, 0, 1));
                    if (values.Length == 1) { dc.DrawEllipse(brush, null, P(0), 3, 3); continue; }
                    var geometry = new StreamGeometry();
                    using (var g = geometry.Open())
                    {
                        g.BeginFigure(P(0), false, false);
                        for (var j = 1; j < values.Length; j++) g.LineTo(P(j), true, true);
                    }
                    geometry.Freeze();
                    dc.DrawGeometry(null, pen, geometry);
                }
            }

            if (Selected is int c && c < chart.SpanMinutes)
            {
                var x = X(area, c, chart.SpanMinutes);
                dc.DrawLine(new Pen(B(0), 1) { DashStyle = DashStyles.Dot }, new Point(x, area.Top), new Point(x, area.Bottom));
            }
            if (IsKeyboardFocused)
                dc.DrawRectangle(null, new Pen((Brush)FindResource("Ui.Focus"), 2), new Rect(1, 1, ActualWidth - 2, ActualHeight - 2));
        }

        private void Move(int? minute)
        {
            Selected = minute;
            owner.ShowMinute(minute);
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var chart = owner.Chart;
            if (chart is null || chart.SpanMinutes < 1) return;
            var area = Area(chart);
            var x = e.GetPosition(this).X;
            var m = chart.SpanMinutes <= 1 ? 0 : (int)Math.Round((x - area.Left) / area.Width * (chart.SpanMinutes - 1));
            Move(Math.Clamp(m, 0, chart.SpanMinutes - 1));
        }

        protected override void OnMouseDown(MouseButtonEventArgs e) => Focus();

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var chart = owner.Chart;
            if (chart is null || chart.SpanMinutes < 1) return;
            var delta = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Home => int.MinValue, Key.End => int.MaxValue, _ => 0 };
            if (delta == 0) return;
            e.Handled = true;
            var next = delta switch
            {
                int.MinValue => 0,
                int.MaxValue => chart.SpanMinutes - 1,
                _ => Math.Clamp((Selected ?? (delta > 0 ? -1 : chart.SpanMinutes)) + delta, 0, chart.SpanMinutes - 1),
            };
            Move(next);
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); base.OnGotKeyboardFocus(e); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); base.OnLostKeyboardFocus(e); }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
            new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);
    }
}
