using System.Globalization;
using AnalyzerII.Core.Health;
using AnalyzerII.Core.Shell;

internal static class HealthTrendTests
{
    private static HealthCard Card(string id, int? bp, string status = "Normal", bool belowOne = false, string role = "Ally") =>
        new(id, role, 10, 9000, null, null, bp, belowOne, "text", "Steady", status, false, null, null);

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Health trend: " + description); }
        var inv = CultureInfo.InvariantCulture;

        Check(HealthTrend.Build([], 0) is { Chart: null, OmittedEntities: 0 }, "no frames, no chart");

        HealthCard[][] frames =
        [
            [Card("a", 8000), Card("b", 5000, role: "Enemy")],
            [Card("a", 6000), Card("b", null, role: "Enemy")],                     // unreadable percentage
            [Card("a", 4000, "Stale"), Card("b", 4000, role: "Enemy")],             // stale even with a value
            [Card("b", 3000, role: "Enemy")],                                       // a absent
            [Card("a", 0), Card("b", 1, belowOne: true, role: "Enemy"), Card("c", 9000, role: "Selected")],
        ];
        var result = HealthTrend.Build(frames, 4);
        var chart = result.Chart!;
        Check(chart.Span == 5 && chart.SharedMax == 100 && chart.StepSeconds == 0.5 && chart.StartSeconds == 0 && chart.Name == "HP trend", "shape and shared scale");
        Check(chart.Series.Select(s => s.Id).SequenceEqual(["Ally/a", "Enemy/b", "Selected/c"]) && chart.Series.All(s => s.Unit == "HP %"), "entities in first-appearance order, one unit");
        Check(chart.Series[0].Label == "Ally a" && chart.Series[1].Label == "Enemy b", "labels carry role");
        Check(chart.Series[0].Points.SequenceEqual<double?>([80, 60, null, null, 0]), "stale and absent are gaps; a real 0% stays 0");
        Check(chart.Series[1].Points.SequenceEqual<double?>([50, null, 40, 30, 0.005]), "unknown percentage is a gap; below 0.01% is positive, not zero");
        Check(chart.Series[2].Points.SequenceEqual<double?>([null, null, null, null, 90]), "late entity has leading gaps");

        // Rolling window: bounded, ends at the current frame, start time advances.
        var many = Enumerable.Range(0, 200).Select(i => new[] { Card("a", i * 10) }).ToArray();
        var window = HealthTrend.Build(many, 150).Chart!;
        Check(window.Span == HealthTrend.DefaultWindow && Math.Abs(window.Series[0].Points[^1]!.Value - 15) < 1e-9 && Math.Abs(window.Series[0].Points[0]!.Value - 9.1) < 1e-9, "window holds the last 60 frames up to the cursor");
        Check(Math.Abs(window.StartSeconds - 45.5) < 1e-9 && window.TimeLabel(0, inv) == "45.5 s" && window.TimeLabel(59, inv) == "75 s", "time labels follow replay time");
        Check(HealthTrend.Build(many, 10).Chart!.Span == 11, "short history is not padded");
        Check(Math.Abs(HealthTrend.Build(many, 999).Chart!.Series[0].Points[^1]!.Value - 19.9) < 1e-9, "cursor past end clamps to last frame");
        var threw = false;
        try { HealthTrend.Build(many, 5, window: 1); } catch (ArgumentOutOfRangeException) { threw = true; }
        Check(threw, "window must hold at least two points");

        Check(chart.Series[1].PointLabel(4, inv) == "<0.01 HP %" && chart.Series[0].PointLabel(4, inv) == "0 HP %", "tiny positive is distinct from zero in the readout");
        Check(chart.Series[0].PointLabel(3, inv).Contains("gap"), "current gap never reports an older value");
        var swap = HealthTrend.Build([[Card("a", 5000)], [Card("a", 4000, role: "Enemy")]], 1).Chart!;
        Check(swap.Series.Length == 2 && swap.Series[0].Points[1] == null && swap.Series[1].Points[0] == null, "role changes do not join unrelated traces");
        Check(HealthTrend.Build([[]], 0).Chart == null, "no visible entities");
        threw = false;
        try { HealthTrend.Build(many, 5, RateChart.MaxPoints + 1); } catch (ArgumentOutOfRangeException) { threw = true; }
        Check(threw, "reject unbounded windows");

        // Entity cap.
        var crowd = new[] { Enumerable.Range(0, 9).Select(i => Card($"e{i}", 5000)).ToArray() };
        var capped = HealthTrend.Build(crowd, 0);
        Check(capped.Chart!.Series.Length == HealthTrend.MaxEntities && capped.OmittedEntities == 3 && capped.Chart.Series.Length <= RateChart.MaxSeries, "at most six entities, rest counted");

        // Overview minute labels still read as minutes.
        var overview = Overview.Sample().Chart!;
        Check(overview.TimeLabel(0, inv) == "0 min" && overview.TimeLabel(10, inv) == "10 min" && overview.SharedMax is null && overview.Name == "Rate chart", "overview chart unchanged");

        // Real health demo through the native evaluator: every point is a gap or 0-100%.
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "health-demo.json"));
        var demo = HealthReplay.Load(bytes, new(true, 3000, 500, 2, 1500));
        var demoChart = HealthTrend.Build(demo, demo.Length - 1).Chart!;
        Check(demoChart.Series.Length is > 0 and <= HealthTrend.MaxEntities
              && demoChart.Series.All(s => s.Points.All(p => p is null || p is >= 0 and <= 100)), "demo values within 0-100% or gaps");
        Check(demoChart.Series.Any(s => s.Points.Any(p => p is null)), "demo contains at least one gap (stale reading)");
        return count;
    }
}
