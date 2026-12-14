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
