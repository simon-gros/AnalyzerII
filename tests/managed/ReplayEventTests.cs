using System.Globalization;
using AnalyzerII.Core.Events;

// Cross-language check (P01.04): events produced by C++ replay -> C ABI -> Rust analysis
// (tests/fixtures/replay/basic/expected_events.ndjson) must be a valid stream for the C#
// consumer, with values matching the fixture generator's independent oracle.
internal static class ReplayEventTests
{
    public static int Run(List<string> failures)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "replay");
        var data = File.ReadAllBytes(Path.Combine(dir, "expected_events.ndjson"));
        if (!EventStreamValidator.TryValidate(data, out var status, out var error) || status != StreamStatus.Ended)
        {
            failures.Add($"replay events: not a complete valid stream ({error?.ToString() ?? status.ToString()})");
            return 0;
        }

        var events = EventStreamValidator.SplitLines(data)
            .Select(l => EventParser.TryParse(l, out var e, out _) ? e : null)
            .ToList();
        if (events is not [{ Body: SessionStarted { Mode: SessionMode.Replay } }, .., { Body: SessionEnded { Reason: EndReason.EndOfStream } }])
            failures.Add("replay events: expected session.started(replay) ... session.ended(end_of_stream)");

        var observations = events.Select(e => e!.Body).OfType<Observation>().ToList();
        var oracle = File.ReadAllLines(Path.Combine(dir, "expected.tsv"))
            .Where(l => l.Length > 0 && l[0] != '#')
            .Select(l => l.Split('\t'))
            .ToList();
        if (observations.Count != oracle.Count)
        {
            failures.Add($"replay events: {observations.Count} observations for {oracle.Count} frames");
            return observations.Count;
        }
        for (var i = 0; i < oracle.Count; i++)
        {
            var row = oracle[i];
            var frameId = ulong.Parse(row[0], CultureInfo.InvariantCulture);
            var pixels = double.Parse(row[2], CultureInfo.InvariantCulture) * double.Parse(row[3], CultureInfo.InvariantCulture);
            var expected = ulong.Parse(row[5], CultureInfo.InvariantCulture) / pixels;
            var o = observations[i];
            var ok = o is { SignalId: "frame.mean_luma", Quality: Quality.Valid, Value: NumberValue(var value) }
                && o.FrameId == frameId
                && BitConverter.DoubleToInt64Bits(value) == BitConverter.DoubleToInt64Bits(expected);
            if (!ok)
                failures.Add($"replay events: frame {frameId} observation {o} does not match mean luma {expected.ToString("R", CultureInfo.InvariantCulture)}");
        }
        return observations.Count;
    }
}