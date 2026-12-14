using AnalyzerII.Core.Shell;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AnalyzerII.Desktop;

/// <summary>
/// Layered time-series chart (P32 rates, P08.05 health trend): one common time axis, one labelled
/// unit axis per series (first left, rest right) or one shared axis when the chart declares
/// SharedMax, distinct colour and dash per series, legend toggles, and a readout with exact values
/// for the point under the mouse or keyboard cursor. Gaps break the line and are shaded; they are
/// never drawn as zero. Unlike units are never stacked. Updating the chart with the same series
/// keeps legend choices and the cursor, so live or playing data does not reset the view.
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
    private string? signature;

    private void Rebuild()
    {
        var chart = Chart;
        var next = chart is null ? null : string.Join("\n", chart.Series.Select(s => $"{s.Id}\t{s.Label}\t{s.Unit}"));
        if (chart is not null && next == signature)
        {
            // Same series: refresh data only.
            if (plot.Selected is int sel) plot.Selected = Math.Min(sel, chart.Span - 1);
            AutomationProperties.SetName(plot, Summary(chart));
            if (plot.Selected is not null) ShowPoint(plot.Selected);
            plot.InvalidateVisual();
            return;
        }
        signature = next;
        legend.Children.Clear();
        if (chart is null) Hidden.Clear();
        else Hidden.IntersectWith(chart.Series.Select(s => s.Id));
        plot.Selected = null;
        if (chart is null)
        {
            readout.Text = "";
            AutomationProperties.SetName(plot, (EmptyName ?? "Rate chart") + ", no data");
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
                IsChecked = !Hidden.Contains(series.Id),
                Margin = new Thickness(0, 0, 18, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { swatch, new TextBlock { Text = $"{series.Label} ({series.Unit})" } } },
            };
            AutomationProperties.SetName(box, $"Show {series.Label} ({series.Unit})");
            var id = series.Id;
            box.Checked += (_, _) => { Hidden.Remove(id); ShowPoint(plot.Selected); plot.InvalidateVisual(); };
            box.Unchecked += (_, _) => { Hidden.Add(id); ShowPoint(plot.Selected); plot.InvalidateVisual(); };
            legend.Children.Add(box);
        }
        AutomationProperties.SetName(plot, Summary(chart));
        readout.Text = "Point at the chart or focus it and use Left/Right for exact values.";
        plot.InvalidateVisual();
    }

    /// <summary>Accessible name prefix while no chart is set.</summary>
    private string? emptyName;
    public string? EmptyName
    {
        get => emptyName;
        set { emptyName = value; if (Chart == null) Rebuild(); }
    }

    /// <summary>Text drawn in the empty plot.</summary>
    public string EmptyText { get; set; } = "No rate data. EXP, gold and drop rates need recognised chat and loot (P32).";

    // Colour cycles through the three series colours; the dash pattern is chosen so that the first
    // nine series all differ in (colour, dash) and never rely on colour alone. Series 0-2 keep
    // solid / dashed / dotted.
    internal static string SeriesKey(int index) => (index % 3) switch { 0 => "Ui.SeriesExp", 1 => "Ui.SeriesGold", _ => "Ui.SeriesDrops" };
    internal static DoubleCollection? Dash(int index) => ((index % 3 + index / 3) % 3) switch { 0 => null, 1 => [4, 2], _ => [1, 1.6] };

    private static string Summary(RateChart chart)
    {
        var parts = chart.Series.Select(s =>
        {
            return $"{s.Label} latest {s.PointLabel(chart.Span - 1, CultureInfo.CurrentCulture)}";
        });
        return $"{chart.Name} from {chart.TimeLabel(0, CultureInfo.CurrentCulture)} to {chart.TimeLabel(chart.Span - 1, CultureInfo.CurrentCulture)}: {string.Join(", ", parts)}";
    }

    internal void ShowPoint(int? minute)
    {
        var chart = Chart;
        if (chart is null || minute is not int m) return;
        var values = chart.Series.Where(s => !Hidden.Contains(s.Id)).Select(s =>
            $"{s.Label} {s.PointLabel(m, CultureInfo.CurrentCulture)}");
        readout.Text = $"{chart.TimeLabel(m, CultureInfo.CurrentCulture)}: {string.Join("  \u00b7  ", values)}";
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
            var right = chart.SharedMax is null ? Math.Max(0, chart.Series.Length - 1) * AxisWidth : 0;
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
            if (chart is null || chart.Series.Length == 0 || chart.Span < 1)
            {
                var message = Text(owner.EmptyText, B(1), 13);
                message.MaxTextWidth = Math.Max(40, ActualWidth - 40);
                message.TextAlignment = TextAlignment.Center;
                dc.DrawText(message, new Point((ActualWidth - message.MaxTextWidth) / 2, (ActualHeight - message.Height) / 2));
                return;
            }
            var area = Area(chart);

            // Gap bands: minutes where no visible series has a value.
            var visible = chart.Series.Select((s, i) => (s, i)).Where(p => !owner.Hidden.Contains(p.s.Id)).ToList();
            var step = chart.Span <= 1 ? area.Width : area.Width / (chart.Span - 1);
            for (var m = 0; m < chart.Span; m++)
            {
                if (visible.Count == 0 || visible.Any(p => p.s.Points[m] is not null)) continue;
                var x = X(area, m, chart.Span);
                dc.DrawRectangle(B(3), null, new Rect(Math.Max(area.Left, x - step / 2), area.Top, Math.Min(step, area.Right - Math.Max(area.Left, x - step / 2)), area.Height));
            }

            // Grid: shared fractions; every axis labels the same five lines in its own unit.
            var grid = new Pen(B(2), 1);
            for (var k = 0; k <= 4; k++)
            {
                var y = area.Bottom - area.Height * k / 4;
                dc.DrawLine(grid, new Point(area.Left, y), new Point(area.Right, y));
            }
            // About five time labels, on round steps of the point index.
            var every = chart.Span <= 16 ? 5 : new[] { 10, 20, 30, 60, 120 }.FirstOrDefault(n => chart.Span / n <= 6, 240);
            for (var m = 0; m < chart.Span; m += every)
            {
                var label = Text(chart.TimeLabel(m, culture), B(1));
                dc.DrawText(label, new Point(X(area, m, chart.Span) - label.Width / 2, area.Bottom + 5));
            }

            for (var i = 0; i < chart.Series.Length; i++)
            {
                var series = chart.Series[i];
                var brush = B(4 + i % 3);
                var shared = chart.SharedMax.HasValue;
                var max = chart.SharedMax ?? ChartScale.NiceMax(series.Points);
                var axisX = i == 0 ? area.Left - 6 : area.Right + 6 + (i - 1) * AxisWidth;
                var hidden = owner.Hidden.Contains(series.Id);
                // A shared scale gets one neutral axis; separate scales get one axis per series in its colour.
                if (!shared || i == 0)
                {
                    var axisBrush = shared ? B(1) : hidden ? B(1) : brush;
                    var unit = Text(series.Unit, axisBrush, 11);
                    dc.DrawText(unit, new Point(i == 0 ? axisX - unit.Width : axisX, 0));
                    for (var k = 0; k <= 4; k++)
                    {
                        var t = Text(ChartScale.Label(max * k / 4), axisBrush);
                        var y = area.Bottom - area.Height * k / 4 - t.Height / 2;
                        dc.DrawText(t, new Point(i == 0 ? axisX - t.Width : axisX, y));
                    }
                }
                if (hidden) continue;
                var pen = new Pen(brush, 2.4) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                if (Dash(i) is DoubleCollection dash) pen.DashStyle = new DashStyle(dash, 0);
                foreach (var (start, values) in ChartScale.Runs(series.Points))
                {
                    Point P(int j) => new(X(area, start + j, chart.Span), area.Bottom - area.Height * Math.Clamp(values[j] / max, 0, 1));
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

            if (Selected is int c && c < chart.Span)
            {
                var x = X(area, c, chart.Span);
                dc.DrawLine(new Pen(B(0), 1) { DashStyle = DashStyles.Dot }, new Point(x, area.Top), new Point(x, area.Bottom));
            }
            if (IsKeyboardFocused)
                dc.DrawRectangle(null, new Pen((Brush)FindResource("Ui.Focus"), 2), new Rect(1, 1, Math.Max(0, ActualWidth - 2), Math.Max(0, ActualHeight - 2)));
        }

        private void Move(int? minute)
        {
            Selected = minute;
            owner.ShowPoint(minute);
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var chart = owner.Chart;
            if (chart is null || chart.Span < 1) return;
            var area = Area(chart);
            var x = e.GetPosition(this).X;
            var m = chart.Span <= 1 ? 0 : (int)Math.Round((x - area.Left) / area.Width * (chart.Span - 1));
            Move(Math.Clamp(m, 0, chart.Span - 1));
        }

        protected override void OnMouseDown(MouseButtonEventArgs e) => Focus();

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var chart = owner.Chart;
            if (chart is null || chart.Span < 1) return;
            var delta = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Home => int.MinValue, Key.End => int.MaxValue, _ => 0 };
            if (delta == 0) return;
            e.Handled = true;
            var next = delta switch
            {
                int.MinValue => 0,
                int.MaxValue => chart.Span - 1,
                _ => Math.Clamp((Selected ?? (delta > 0 ? -1 : chart.Span)) + delta, 0, chart.Span - 1),
            };
            Move(next);
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); base.OnGotKeyboardFocus(e); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); base.OnLostKeyboardFocus(e); }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
            new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);
    }
}
