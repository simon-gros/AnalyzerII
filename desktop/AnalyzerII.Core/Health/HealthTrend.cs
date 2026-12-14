using AnalyzerII.Core.Shell;

namespace AnalyzerII.Core.Health;

/// <summary>
/// HP-percent time series for the health replay (P08.05): a bounded rolling window ending at the
/// current frame, one series per entity in order of first appearance. A frame where the entity is
/// absent, stale or has no percentage is a gap, never 0%. All series share one 0-100% axis because
/// they share the unit.
/// </summary>
public static class HealthTrend
{
    public const double FrameSeconds = 0.5;
    public const int DefaultWindow = 60; // 30 s
    public const int MaxEntities = 6;

    public sealed record Result(RateChart? Chart, int OmittedEntities);

    public static Result Build(IReadOnlyList<HealthCard[]> frames, int index, int window = DefaultWindow)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(window, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(window, RateChart.MaxPoints);
        if (frames.Count == 0) return new(null, 0);
        index = Math.Clamp(index, 0, frames.Count - 1);
        var start = Math.Max(0, index - window + 1);
        var count = index - start + 1;

        var order = new List<(string Id, string Role)>();
        var seen = new HashSet<(string Id, string Role)>();
        for (var f = start; f <= index; f++)
            foreach (var card in frames[f])
                if (seen.Add((card.Id, card.Role))) order.Add((card.Id, card.Role));
        var shown = order.Take(MaxEntities).ToArray();

        var series = shown.Select(entity =>
        {
            var points = new double?[count];
            for (var i = 0; i < count; i++)
            {
                var card = frames[start + i].FirstOrDefault(c => c.Id == entity.Id && c.Role == entity.Role);
                points[i] = card is null || card.Status is "Stale" or "Unknown" ? null
                    : card.BelowOneBp ? 0.005 // positive but below 0.01%: never drawn as zero
                    : card.PercentBp is int bp ? bp / 100.0 : null;
            }
            return new RateSeries($"{entity.Role}/{entity.Id}", $"{entity.Role} {entity.Id}", "HP %", points);
        }).ToArray();

        if (series.Length == 0) return new(null, 0);
        var chart = new RateChart(count, series, FrameSeconds, start * FrameSeconds, SharedMax: 100, Name: "HP trend");
        return new(chart, order.Count - shown.Length);
    }
}
