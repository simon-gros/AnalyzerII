using System.Text.Json.Nodes;
using AnalyzerII.Core.Threat;

internal static class ThreatTests
{
    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Threat: " + description); }
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "threat-demo.json"));
        var replay = ThreatReplay.Load(bytes);
        var frames = replay.Frames;
        Check(replay.Metric == "Raw" && replay.Watch == "TankMargin" && frames.Length == 13, "rule and frame count");
        Check(frames[0].Rows[0] is { Id: "unit.a", Role: "Tank", Relationship: "SelfUnit", ScoreBp: 9600, MetricBp: 9800, Trend: null }, "association");
        Check(frames[1].Rows[0].Trend == "Falling" && frames[1].Rows[1].Trend == "Steady", "trends");
        Check(frames[3] is { Status: "Entered", Tank: "unit.a", Advice: not null }, "low margin");
        Check(frames[4].Rows[1] is { Id: "unit.a", Position: 2, Rank: 2, Role: "Tank", Raw: "990" }, "reordered tank");
        Check(frames[5] is { Status: "Active", Advice: null } && frames[7].Status == "Clear", "latched then recovered");
        Check(frames[8] is { Status: "Unavailable: Meter", Rows.Length: 0, Advice: null }, "meter lost");
        Check(frames[9] is { Status: "Unknown", Tank: null, Advice: null }, "weak association");
        Check(frames[10] is { Status: "Unavailable: Stale", Rows.Length: 0, Advice: null }, "stale");
        Check(frames[11].Rows[0].Trend == null && frames[11].Advice != null, "reprime after loss");
        Check(frames.Count(f => f.Advice != null) == 2, "crossings only");
        ThreatFrame[] Change(Action<JsonNode> edit)
        {
            var doc = JsonNode.Parse(bytes)!;
            edit(doc);
            return ThreatReplay.Load(System.Text.Encoding.UTF8.GetBytes(doc.ToJsonString())).Frames;
        }
        Check(Change(d => d["roster"]![1]!["role"] = "Tank").All(f => f.Advice == null), "ambiguous tank");
        Check(Change(d => d["metric"] = "ThresholdPercent").All(f => f.Advice == null), "missing metric");
        Check(Change(d => d["ticks"]![3]!["rows"]![0]!["metricBp"] = 100)[3].Advice == null, "weak metric");
        var pct = Change(d => {
            d["metric"] = "LeaderPercent"; d["watch"] = "TankValue"; d["reset"] = "90";
            var first = d["ticks"]![0]!; first["basis"] = "Leader"; first["rows"]![0]!["percent"] = "49.75";
        });
        Check(pct[0].Advice != null && pct[0].Rows[0].PercentText == "49.75%" && pct[1].Advice == null, "explicit percentage");
        var chart = ThreatHistory.Build(replay, 7).Chart!;
        Check(chart.Span == 8 && chart.Series.Length == 3 && chart.SharedMax >= 1200, "history uses shared scale and no future samples");
        Check(chart.Series[0].Label == "Tank unit.a" && chart.Series[0].Points[4] == 990 && chart.Series[1].Points[4] == 1000, "role traces follow reordered IDs");
        Check(ThreatHistory.Build(replay, 8).Chart == null, "new target never inherits old target history");
        var after = ThreatHistory.Build(replay, 12).Chart!;
        Check(after.Span == 5 && after.StartSeconds == 4 && after.Series[0].Points.SequenceEqual<double?>([null, null, null, 1010, 1170]), "missing, weak and stale points leave gaps");
        var weak = Change(d => d["ticks"]![1]!["rows"]![0]!["metricBp"] = 8999);
        Check(weak[1].Rows[0] is { Raw: "1140", ChartValue: null }, "weak raw observation remains diagnostic only");
        Check(ThreatHistory.Build(replay with { Frames = weak }, 2).Chart!.Series[0].Points[1] == null, "weak observation is a chart gap");
        var leader = ThreatHistory.Build(replay with { Metric = "LeaderPercent", Frames = pct }, 1).Chart!;
        Check(leader.SharedMax == 100 && leader.Series[0].Points.SequenceEqual<double?>([49.75, null]), "percentage basis mismatch never falls back to raw");
        var threshold = Change(d => {
            d["metric"] = "ThresholdPercent";
            var first = d["ticks"]![0]!; first["basis"] = "Threshold";
            first["rows"]![0]!["percent"] = "111.234567890123456";
            first["rows"]![1]!["percent"] = "0";
            first["rows"]![2]!["percent"] = "0.00001";
        });
        var limit = ThreatHistory.Build(replay with { Metric = "ThresholdPercent", Frames = threshold }, 0).Chart!;
        Check(limit.SharedMax > 111 && limit.Series[0].PointLabel(0, System.Globalization.CultureInfo.InvariantCulture).StartsWith("111.234567890123456"), "threshold percent not clipped or rounded in readout");
        Check(limit.Series[1].Points[0] == 0 && limit.Series[2].PointLabel(0, System.Globalization.CultureInfo.InvariantCulture).StartsWith("0.00001"), "tiny positive differs from zero");
        var longReplay = replay with { Frames = Enumerable.Repeat(frames[0], 200).ToArray() };
        var rolling = ThreatHistory.Build(longReplay, 160).Chart!;
        Check(rolling.Span == 60 && rolling.StartSeconds == 50.5 && rolling.StepSeconds == 0.5, "rolling 30 seconds");
        var party = Enumerable.Range(1, 8).Select(i => frames[0].Rows[1] with { Id = $"peer{i}" }).Append(frames[0].Rows[0]).ToArray();
        var crowded = ThreatHistory.Build(replay with { Frames = [frames[0] with { Rows = party }] }, 0);
        Check(crowded.Omitted == 3 && crowded.Chart!.Series.Length == 6 && crowded.Chart.Series[0].Label == "Tank unit.a", "tank included even when listed last");
        var outsider = frames[0].Rows[0] with { Relationship = "Other" };
        Check(ThreatHistory.Build(replay with { Frames = [frames[0] with { Rows = [outsider] }] }, 0).Chart == null, "non-party excluded");
        Check(ThreatHistory.Build(replay with { Frames = [frames[0] with { Target = null }] }, 0).Chart == null, "unknown target breaks history");
        foreach (Action<JsonNode> bad in new Action<JsonNode>[] {
            d => d["version"] = 2, d => d["low"] = "-1", d => d["ticks"]![0]!["rows"]![1]!["position"] = 1,
            d => d["ticks"]![0]!["rows"]![0]!["raw"] = "10%", d => d["ticks"]![0]!["advice"] = "untrusted" })
        {
            try { Change(bad); Check(false,"accepted invalid replay"); }
            catch (InvalidDataException) { Check(true,"rejected"); }
        }
        return count;
    }
}
