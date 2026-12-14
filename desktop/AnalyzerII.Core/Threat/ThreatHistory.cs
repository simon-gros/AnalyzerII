using System.Globalization;
using AnalyzerII.Core.Shell;

namespace AnalyzerII.Core.Threat;

/// One target, one Rust-qualified metric and one shared axis per replay window.
public static class ThreatHistory
{
    public const int Window = 60;
    public const int MaxSeries = 6;
    public sealed record Result(RateChart? Chart, int Omitted);
    private readonly record struct Trace(string Id, string Role, string Relationship);

    public static Result Build(ThreatReplay replay, int index)
    {
        var frames = replay.Frames;
        if (frames.Length == 0) return new(null, 0);
        index = Math.Clamp(index, 0, frames.Length - 1);
        if (frames[index].Target is not string target) return new(null, 0);
        var start = index;
        while (start > 0 && index - start + 1 < Window && frames[start - 1].Target == target) start--;
        var count = index - start + 1;
        var unit = replay.Metric switch
        {
            "Raw" => "Threat",
            "LeaderPercent" => "Leader %",
            "ThresholdPercent" => "Limit %",
            _ => null
        };
        if (unit == null) return new(null, 0);

        // Bound memory even if a different roster appears in each frame. Prefer the tank,
        // then keep first-appearance order regardless of meter reordering.
        var keys = new List<Trace>();
        var seen = new HashSet<Trace>();
        for (var i = start; i <= index; i++)
            foreach (var row in frames[i].Rows)
                if (Key(row) is Trace key && seen.Add(key)) keys.Add(key);

        var series = new List<RateSeries>();
        foreach (var key in keys.OrderByDescending(k => k.Role == "Tank").Take(MaxSeries))
        {
            var points = new double?[count];
            var labels = new string?[count];
            for (var i = start; i <= index; i++)
            {
                var text = frames[i].Rows.FirstOrDefault(r => Key(r) == key)?.ChartValue;
                if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
                    || !double.IsFinite(value) || value < 0) continue;
                points[i - start] = value;
                labels[i - start] = text;
            }
            series.Add(new($"{target}/{key.Relationship}/{key.Role}/{key.Id}", $"{key.Role} {key.Id}", unit, points, labels));
        }
        if (series.Count == 0) return new(null, 0);
        var max = replay.Metric == "LeaderPercent" ? 100 : ChartScale.NiceMax(series.SelectMany(s => s.Points));
        return new(new RateChart(count, series.ToArray(), 0.5, start * 0.5, max, "Party threat"), keys.Count - series.Count);
    }

    private static Trace? Key(ThreatRow row) => row is { Id: not null, Role: not null, Relationship: "SelfUnit" or "Party" }
        ? new Trace(row.Id, row.Role, row.Relationship) : null;
}
