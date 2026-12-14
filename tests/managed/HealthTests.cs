using AnalyzerII.Core.Health;
using System.Text;

internal static class HealthTests
{
    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Health: " + description); }
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "health-demo.json"));
        var rule = new HealthRule(true, 3000, 500, 2, 1500);
        var ticks = HealthReplay.Load(bytes,rule);
        Check(ticks.Length == 17 && ticks[0].Length == 3, "fixture shape");
        Check(ticks[0][0] is { Current: 80, Maximum: 100, ConfidenceBp: 9700, AgeMs: 30 }, "score and age");
        Check(ticks[1][0].Trend == "Falling" && ticks[8][0].Trend == "Rising", "HP trend");
        Check(ticks[2][0].Status == "Confirming" && ticks[3][0].Status == "Clear", "transient dip");
        Check(ticks[5][0].Alert && ticks[7][0] is { Alert: false, Status: "Low" }, "hysteresis");
        Check(ticks[8][0].Status == "Clear" && ticks[10][0].Alert, "rearm");
        Check(ticks[3][2] is { Status: "Stale", Current: null, PercentBp: null, Alert: false }, "stale suppressed");
        Check(ticks[7].Length == 2 && ticks[8][2] is { Id: "unit.d", Trend: "Unknown" }, "identity swap");
        Check(ticks[16][1] is { Source: "Bar estimate", Current: null, PercentBp: 0 }, "bar not absolute");
        var absolute = HealthReplay.Load(bytes, new(false,60,10,1,1500));
        Check(absolute[1][0].Alert && absolute[16][1].Status == "No rule input", "absolute rule");
        const string prefix = "{\"version\":1,\"ticks\":[";
        static string Row(string fields) => "[{\"id\":\"a\",\"role\":\"Ally\"," + fields + "}]";
        HealthCard[][] Read(params string[] rows) => HealthReplay.Load(Encoding.UTF8.GetBytes(prefix + string.Join(',',rows.Select(Row)) + "]}"),rule);
        var low = "\"ageMs\":0,\"current\":3,\"maximum\":10";
        var repeated = Read(low,low.Replace(":0,",":500,"),low);
        Check(!repeated[1][0].Alert && repeated[2][0].Alert,"duplicate sample");
        var unknown = Read(low,low + ",\"percentBp\":9000",low);
        Check(unknown[1][0].Status == "Unknown" && !unknown[2][0].Alert,"disagreement resets persistence");
        Check(Read("\"ageMs\":0,\"current\":1,\"maximum\":100000")[0][0].BelowOneBp,"tiny positive");
        Check(Read(low,low.Replace(":10",":20"))[1][0].Trend == "Unknown", "maximum change");
        foreach (var bad in new[]{rule with { Gap=0 },rule with { Samples=0 },rule with { Low=10000 },rule with { StaleMs=0 }})
        {
            try { HealthReplay.Load(bytes,bad); Check(false,"accepted invalid rule"); }
            catch (InvalidDataException) { Check(true,"rejected"); }
        }
        Check(ticks.SelectMany(t => t).All(c => c.Recommendation == null && c.Simulation == null), "alerts only by default");
        var suggestions = HealthReplay.Load(bytes, rule with { HealAllies = true });
        Check(suggestions[5][0] is { Recommendation: "Heal", Simulation: null }, "recommendation only");
        Check(suggestions.SelectMany(t => t).Count(c => c.Recommendation != null) == 2, "one suggestion per crossing");
        var simulate = rule with { HealAllies = true, ControlEnemies = true, Simulate = true };
        HealthCard[][] Trial(params string[] ticksJson) => HealthReplay.Load(
            Encoding.UTF8.GetBytes(prefix + string.Join(',', ticksJson) + "]}"), simulate);
        var ally = Row(low);
        var enemy = ally.Replace("Ally", "Enemy");
        var run = Trial(ally, ally, ally, ally);
        Check(run[1][0] is { Recommendation: "Heal", Simulation: "Queued" } &&
            run[2][0] is { Recommendation: null, Simulation: "Simulated" } && run[3][0].Simulation == null, "single simulated heal");
        var control = Trial(enemy, enemy, enemy);
        Check(control[1][0].Recommendation == "Control" && control[2][0].Simulation == "Simulated", "simulated control");
        foreach (var invalid in new[] { Row("\"ageMs\":0"), Row(low + ",\"percentBp\":9000"),
            ally.Replace(":0,", ":1500,"), ally.Replace(":3,", ":0,"), Row("\"ageMs\":0,\"bar\":[1,10]"),
            ally.Replace("Ally", "Selected") })
        {
            Check(Trial(invalid,invalid).SelectMany(t => t).All(c => c.Recommendation == null && c.Simulation == null),
                "ineligible evidence: " + invalid);
        }
        foreach (var changed in new[] { ally.Replace(":0,", ":500,"), ally.Replace(":0,", ":1500,"),
            Row(low + ",\"percentBp\":9000"), Row("\"ageMs\":0,\"current\":31,\"maximum\":100"), Row("\"ageMs\":0") })
            Check(Trial(ally, ally, changed)[2][0].Simulation == "Cancelled", "recheck: " + changed);
        Check(Trial(ally, ally, "[]", ally)[3][0].Simulation == null, "disappearance drops request");
        Check(Trial(ally, ally, enemy)[2][0].Simulation == null, "role swap drops request");
        Check(Trial(ally, ally, ally.Replace("\"a\"", "\"b\""))[2][0].Simulation == null, "identity swap drops request");
        return count;
    }
}
