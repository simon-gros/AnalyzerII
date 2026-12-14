using System.Text;
using AnalyzerII.Core.Events;
using AnalyzerII.Core.Shell;

internal static class EventLogTests
{
    private static string Obs(ulong seq, ulong ms, string entity, string signal, string value, string quality, double confidence, string? correlation = null) =>
        $"{{\"schema_version\":1,\"type\":\"observation\",\"sequence\":{seq},\"session_id\":\"s-1\",\"monotonic_ms\":{ms},"
        + (correlation is null ? "" : $"\"correlation_id\":\"{correlation}\",")
        + $"\"frame_id\":{seq},\"source\":\"ocr\",\"entity_id\":\"{entity}\",\"signal_id\":\"{signal}\",\"value\":{value},\"unit\":null,"
        + $"\"confidence\":{confidence.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"quality\":\"{quality}\",\"observed_at_ms\":{ms},\"expires_at_ms\":null,"
        + "\"provenance\":{\"detector\":\"d\",\"detector_version\":1}}";

    private const string Start = "{\"schema_version\":1,\"type\":\"session.started\",\"sequence\":1,\"session_id\":\"s-1\",\"monotonic_ms\":0,\"profile_id\":\"demo\",\"mode\":\"synthetic\"}";
    private static string End(ulong seq, ulong ms, string reason = "end_of_stream") =>
        $"{{\"schema_version\":1,\"type\":\"session.ended\",\"sequence\":{seq},\"session_id\":\"s-1\",\"monotonic_ms\":{ms},\"reason\":\"{reason}\"}}";

    private static ReadOnlyMemory<byte> Lines(params string[] lines) => Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Event log: " + description); }

        // Shared fixtures from the event contract.
        var examples = EventLogData.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "events", "examples.ndjson")), "examples.ndjson");
        Check(examples.Error is null && examples.Status == StreamStatus.Ended && examples.Rows.Count == 6 && examples.Dropped == 0, "examples load completely");
        var target = examples.Rows.Single(r => r.Sequence == 3);
        Check(target.Value is null && target.ValueText == "—" && target.Problem && target.QualityText == "occluded", "missing value is a dash and a problem, not zero");
        Check(target.AutomationText.StartsWith("Check: #3") && target.AutomationText.Contains("value missing") && !target.AutomationText.Contains("—"), "screen-reader text says missing, not dash");
        var player = examples.Rows.Single(r => r.Sequence == 2);
        Check(player.Value is not null && !player.Problem && player.Unit == "hp" && player.ValueText.EndsWith(" hp"), "valid reading is not a problem");
        Check(examples.Rows[0].Type == "session.started" && examples.Rows[0].Value == "replay" && examples.Rows[^1].Entity == "end_of_stream" && !examples.Rows[^1].Problem, "session rows");
        var replay = EventLogData.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "replay", "expected_events.ndjson")), "replay");
        Check(replay.Error is null && replay.Rows.Count > 0 && replay.Rows.Select(r => r.Sequence).SequenceEqual(replay.Rows.Select(r => r.Sequence).Order()), "replay golden events load in order");

        // Stream errors keep the valid prefix and name the rule and line.
        var broken = EventLogData.Parse(Lines(Start, Obs(2, 10, "p", "hp", "5", "valid", 1), Obs(4, 20, "p", "hp", "6", "valid", 1), Obs(5, 30, "p", "hp", "7", "valid", 1)), "broken");
        Check(broken.Rows.Count == 2 && broken.Error is string e1 && e1.Contains("@3") && e1.Contains("not loaded"), $"sequence gap stops at line 3 ({broken.Error})");
        var garbage = EventLogData.Parse(Lines(Start, "{not json"), "garbage");
        Check(garbage.Rows.Count == 1 && garbage.Error?.Contains("invalid_json@2") == true, "invalid JSON reported with line");
        var noStart = EventLogData.Parse(Lines(Obs(1, 0, "p", "hp", "1", "valid", 1)), "nostart");
        Check(noStart.Rows.Count == 0 && noStart.Error is not null, "stream must start with session.started");
        var unterminated = EventLogData.Parse(Lines(Start, Obs(2, 5, "p", "hp", "1", "valid", 1)), "open");
        Check(unterminated.Error is null && unterminated.Status == StreamStatus.Unterminated, "unterminated stream is not an error");
        Check(EventLogData.Parse(ReadOnlyMemory<byte>.Empty, "empty") is { Rows.Count: 0, Error: null, Status: StreamStatus.Empty }, "empty input");

        // Bounded buffer keeps the newest events and counts the rest.
        var many = new List<string> { Start };
        for (ulong i = 2; i <= 101; i++) many.Add(Obs(i, i * 10, "p", "hp", i.ToString(), "valid", 1));
        var bounded = EventLogData.Parse(Lines([.. many]), "many", capacity: 25);
        Check(bounded.Rows.Count == 25 && bounded.Dropped == 76 && bounded.Rows[0].Sequence == 77 && bounded.Rows[^1].Sequence == 101, "ring keeps newest 25");
        var threw = false;
        try { EventLogData.Parse(Lines(Start), "x", capacity: 0); } catch (ArgumentOutOfRangeException) { threw = true; }
        Check(threw, "capacity must be positive");

        // Filtering and sorting.
        var data = EventLogData.Parse(Lines(Start,
            Obs(2, 100, "player", "health.current", "900", "valid", 0.97),
            Obs(3, 100, "target", "health.current", "null", "occluded", 0, "c-7"),
            Obs(4, 200, "player", "health.current", "80", "estimated", 0.6),
            Obs(5, 300, "party1", "threat.percent", "100", "valid", 0.9),
            Obs(6, 300, "player", "chat.text", "\"Hello Player\"", "valid", 0.8),
            End(7, 400, "source_lost")), "filters");
        var vm = new EventLogViewModel();
        Check(vm.Summary == "No events loaded." && vm.Rows.Count == 0, "initially empty");
        vm.Show(data);
        Check(vm.Rows.Count == 7 && vm.Summary.StartsWith("filters: 7 of 7"), "all rows shown");
        Check(vm.Types.SequenceEqual([EventLogViewModel.AllTypes, "observation", "session.ended", "session.started"]), "type choices from data");
        vm.ProblemsOnly = true;
        Check(vm.Rows.Select(r => r.Sequence).SequenceEqual<ulong>([3UL, 4, 7]), "problems: missing, estimated, source lost");
        vm.ProblemsOnly = false;
        vm.Text = "PLAYER";
        Check(vm.Rows.Select(r => r.Sequence).SequenceEqual<ulong>([2UL, 4, 6]), "text search is case-insensitive over entity and value");
        vm.Text = "c-7";
        Check(vm.Rows.Select(r => r.Sequence).SequenceEqual<ulong>([3UL]), "search by correlation id");
        vm.Text = "";
        vm.Quality = "valid";
        vm.Type = "observation";
        Check(vm.Rows.Select(r => r.Sequence).SequenceEqual<ulong>([2UL, 5, 6]) && vm.Summary.Contains("3 of 7"), "type and quality filters combine");
        vm.Quality = EventLogViewModel.AllQualities;

        vm.SortBy(EventSort.Value);
        var numeric = vm.Rows.Where(r => r.Sequence is 2 or 4 or 5).Select(r => r.Sequence).ToList();
        Check(numeric.SequenceEqual<ulong>([4UL, 5, 2]), "numbers sort numerically (80 < 100 < 900)");
        Check(vm.Rows[^1].Sequence == 3, "missing value sorts last ascending");
        vm.SortBy(EventSort.Value);
        Check(vm.Descending && vm.Rows[0].Sequence == 3, "second click reverses");
        vm.SortBy(EventSort.Time);
        Check(!vm.Descending && vm.Rows.Select(r => r.Sequence).SequenceEqual<ulong>([2UL, 3, 4, 5, 6]), "time sort keeps stream order for ties");
        vm.SortBy(EventSort.Time);
        Check(vm.Rows.Select(r => r.Sequence).SequenceEqual<ulong>([6UL, 5, 4, 3, 2]), "descending ties reverse by sequence");
        vm.SortBy(EventSort.Confidence);
        Check(vm.Rows[0].Sequence == 3 && vm.Rows[^1].Sequence == 2, "confidence ascending");

        // New data resets a type filter that no longer exists and keeps working.
        vm.Type = "session.ended";
        vm.Show(EventLogData.Parse(Lines(Start, Obs(2, 1, "p", "hp", "1", "valid", 1)), "second"));
        Check(vm.Type == EventLogViewModel.AllTypes && vm.Rows.Count == 2, "stale type filter reset");
        vm.Show(broken);
        Check(vm.Error is not null && vm.Rows.Count == 2, "error surfaced with partial rows");
        vm.Show(bounded);
        Check(vm.Summary.Contains("76 oldest dropped"), "summary reports dropped events");
        vm.Show(unterminated);
        Check(vm.Summary.Contains("no session end") && vm.Error is null, "summary reports open stream");
        return count;
    }
}
