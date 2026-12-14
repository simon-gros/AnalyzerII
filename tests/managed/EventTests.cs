using System.Text;
using AnalyzerII.Core.Events;

internal static class EventTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "events", name);

    private static string Outcome(ReadOnlyMemory<byte> line) =>
        EventParser.TryParse(line, out var evt, out var error)
            ? evt.Body is UnsupportedEvent ? "unsupported_type" : "ok"
            : error.ToString();

    private static string StreamOutcome(byte[] data) =>
        EventStreamValidator.TryValidate(data, out var status, out var error)
            ? status switch
            {
                StreamStatus.Empty => "empty",
                StreamStatus.Unterminated => "unterminated",
                _ => "ok",
            }
            : error!.ToString();

    public static int Run(List<string> failures)
    {
        var count = LineCases(failures) + StreamCases(failures);
        Examples(failures);
        LineLengthLimit(failures);
        InvalidUtf8(failures);
        Splitting(failures);
        return count;
    }

    private static int LineCases(List<string> failures)
    {
        var cases = 0;
        foreach (var line in EventStreamValidator.SplitLines(File.ReadAllBytes(Fixture("event_lines.tsv"))))
        {
            if (line.IsEmpty || line.Span[0] == (byte)'#')
                continue;
            var tab = line.Span.IndexOf((byte)'\t');
            var expected = Encoding.ASCII.GetString(line.Span[..tab]);
            var actual = Outcome(line[(tab + 1)..]);
            cases++;
            if (actual != expected)
                failures.Add($"line: expected {expected}, got {actual}: {Encoding.UTF8.GetString(line.Span[(tab + 1)..])}");
        }
        if (cases < 100)
            failures.Add($"only {cases} line cases read");
        return cases;
    }

    private static int StreamCases(List<string> failures)
    {
        var cases = new List<(string Name, string Expected, List<string> Lines)>();
        var text = File.ReadAllText(Fixture("event_streams.txt"), new UTF8Encoding(false, true));
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("## stream: ", StringComparison.Ordinal))
                cases.Add((line["## stream: ".Length..], "", []));
            else if (line.StartsWith("## expect: ", StringComparison.Ordinal))
                cases[^1] = cases[^1] with { Expected = line["## expect: ".Length..] };
            else if (cases.Count > 0)
                cases[^1].Lines.Add(line);
        }
        // The file ends with a newline, which adds one empty trailing element.
        if (cases.Count > 0 && cases[^1].Lines is [.., ""] last)
            last.RemoveAt(last.Count - 1);
        if (cases.Count < 20)
            failures.Add($"only {cases.Count} stream cases read");
        foreach (var (name, expected, lines) in cases)
        {
            var data = Encoding.UTF8.GetBytes(string.Concat(lines.Select(l => l + "\n")));
            var actual = StreamOutcome(data);
            if (actual != expected)
                failures.Add($"stream {name}: expected {expected}, got {actual}");
        }
        return cases.Count;
    }

    private static void Examples(List<string> failures)
    {
        var data = File.ReadAllBytes(Fixture("examples.ndjson"));
        if (StreamOutcome(data) != "ok")
            failures.Add("examples.ndjson: " + StreamOutcome(data));
        var events = EventStreamValidator.SplitLines(data)
            .Select(l => EventParser.TryParse(l, out var e, out _) ? e : null).ToList();
        if (events is not [{ Body: SessionStarted { Mode: SessionMode.Replay } }, { Body: Observation { Value: NumberValue(1234) } },
            { Body: Observation { Value: null, Quality: Quality.Occluded } }, { Body: Observation { Value: TextValue("casting") } },
            { Body: Observation { Value: BoolValue(false), Provenance.Region: null } }, { Body: SessionEnded { Reason: EndReason.EndOfStream } }])
            failures.Add("examples.ndjson did not parse to the expected events");
    }

    private static void LineLengthLimit(List<string> failures)
    {
        const string Base = "{\"schema_version\":1,\"type\":\"x\",\"sequence\":1,\"session_id\":\"s\",\"monotonic_ms\":0,\"pad\":\"\"}";
        var atLimit = Base.Replace("\"pad\":\"\"", "\"pad\":\"" + new string('x', EventParser.MaxLineBytes - Base.Length) + "\"");
        var over = atLimit.Replace("\"pad\":\"", "\"pad\":\"x");
        if (Outcome(Encoding.UTF8.GetBytes(atLimit)) != "unsupported_type" || atLimit.Length != EventParser.MaxLineBytes)
            failures.Add("line at the byte limit was not accepted");
        if (Outcome(Encoding.UTF8.GetBytes(over)) != "line_too_long")
            failures.Add("line over the byte limit was not rejected");
    }

    private static void InvalidUtf8(List<string> failures)
    {
        byte[] bad = [.. "{\"schema_version\":1,\"x\":\""u8, 0xFF, .. "\"}"u8];
        if (Outcome(bad) != "invalid_json")
            failures.Add("invalid UTF-8 was not rejected");
        byte[] bom = [0xEF, 0xBB, 0xBF, .. "{}"u8];
        if (Outcome(bom) != "invalid_json")
            failures.Add("byte order mark was not rejected: " + Outcome(bom));
    }

    private static void Splitting(List<string> failures)
    {
        var lines = EventStreamValidator.SplitLines("a\r\nb\n\nc\r\n"u8.ToArray()).Select(l => Encoding.ASCII.GetString(l.Span)).ToArray();
        if (!lines.SequenceEqual(["a", "b", "", "c"]))
            failures.Add("SplitLines: " + string.Join("|", lines));
        if (EventStreamValidator.SplitLines(Array.Empty<byte>()).Any())
            failures.Add("SplitLines produced a line for empty input");
        if (EventStreamValidator.SplitLines("\n"u8.ToArray()).Count() != 1)
            failures.Add("SplitLines did not produce one blank line for a lone newline");
        var crlf = File.ReadAllText(Fixture("examples.ndjson")).Replace("\n", "\r\n");
        if (StreamOutcome(Encoding.UTF8.GetBytes(crlf)) != "ok")
            failures.Add("CRLF stream was not accepted");
    }
}