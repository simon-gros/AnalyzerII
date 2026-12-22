using System.Text.Json.Nodes;
using AnalyzerII.Core.Reference;
using AnalyzerII.Core.Shell;

/// <summary>P33.09: shipped level-experience pack read without network; same validation as the offline builder.</summary>
internal static class ReferenceTests
{
    public const string PackFile = "forever-progression-2026-12-21-v1.json";
    public static string PackPath => Path.Combine(AppContext.BaseDirectory, "reference", PackFile);

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Reference: " + description); }

        var table = LevelExperienceTable.LoadFile(PackPath, out var error);
        Check(error == null && table is { Count: 59, PackId: "forever-progression-2026-12-21-v1", VerifiedForBuild: false,
            Compatibility: "reference_only_until_build_review" }, $"shipped pack loads as reference-only ({error})");
        Check(table?.XpToNext(3) is { XpToNext: 1400, Confidence: "corroborated_reference", Corroborations: 2 } r3
            && r3.SourceUrl.StartsWith("https://"), "level 3 requirement with provenance");
        Check(table?.XpToNext(59)?.XpToNext == 209800 && table.XpToNext(60) == null && table.XpToNext(0) == null, "cap and out of range have no row");
        long total = 0;
        for (var level = 1; level < LevelExperienceTable.CapLevel; level++) total += table?.XpToNext(level)?.XpToNext ?? 0;
        Check(total == 4_084_700, "levels 1-59 sum to the published total");

        // Same probes as game-data/test_database.py: each changes only the level 3 row.
        var shipped = File.ReadAllText(PackPath);
        string Mutate(Action<JsonObject, JsonObject> change)
        {
            var pack = JsonNode.Parse(shipped)!.AsObject();
            var row = pack["level_experience"]!.AsArray().Select(n => n!.AsObject()).First(n => (int)n["level"]! == 3);
            change(pack, row);
            return pack.ToJsonString();
        }
        var probes = new (string Name, Action<JsonObject, JsonObject> Change)[]
        {
            ("text amount", (_, r) => r["xp_to_next"] = "unknown"),
            ("fractional amount", (_, r) => r["xp_to_next"] = 9.5),
            ("exponent amount", (_, r) => r["xp_to_next"] = JsonNode.Parse("1.4e3")),
            ("integral float amount", (_, r) => r["xp_to_next"] = JsonNode.Parse("1400.0")),
            ("boolean amount", (_, r) => r["xp_to_next"] = true),
            ("zero amount", (_, r) => r["xp_to_next"] = 0),
            ("fractional level", (_, r) => r["level"] = 3.5),
            ("level 60", (_, r) => r["level"] = 60),
            ("unsupported confidence", (_, r) => r["confidence"] = "observed"),
            ("corroborated without support", (_, r) => r["corroboration"] = new JsonArray()),
            ("self corroboration", (_, r) => r["corroboration"] = new JsonArray("wfl-xp-table")),
            ("repeated corroboration", (_, r) => r["corroboration"] = new JsonArray("gfl-experience", "gfl-experience")),
            ("unknown source", (_, r) => r["source"] = "nowhere"),
            ("duplicate level", (_, r) => r["level"] = 4),
            ("wrong edition", (p, _) => p["edition"] = "retail"),
        };
        foreach (var (name, change) in probes)
            Check(LevelExperienceTable.Load(Mutate(change), out var probeError) == null && probeError != null, "rejects " + name);
        Check(LevelExperienceTable.Load(Mutate((_, r) => { r["confidence"] = "candidate_reference"; r["corroboration"] = new JsonArray(); }), out _)
            ?.XpToNext(3)?.Corroborations == 0, "candidate rows need no corroboration");
        Check(LevelExperienceTable.Load("{", out var bad) == null && bad != null
            && LevelExperienceTable.LoadFile(Path.Combine(AppContext.BaseDirectory, "reference", "missing.json"), out var missing) == null && missing != null,
            "malformed or missing pack is reported, never partial");

        // Conversion stays an estimate in reference units.
        if (table != null)
        {
            Check(XpEstimate.From(table, 3, 5000, 1000) is { XpToNext: 1400, CurrentXp: 700, RemainingXp: 700, XpPerHour: 140, VerifiedForBuild: false },
                "half of level 3 is 700 XP; 10% per hour is 140 XP / h");
            Check(XpEstimate.From(table, 3, 10000, null) is { RemainingXp: 0, XpPerHour: null } && XpEstimate.From(table, 3, null, 1000) == null
                && XpEstimate.From(table, 60, 5000, 1000) == null && XpEstimate.From(table, 3, 10001, 1000) == null
                && XpEstimate.From(table, 3, 5000, double.NaN)?.XpPerHour == null, "unknown position, cap and invalid inputs give no estimate");
            var tile = Overview.XpTile(XpEstimate.From(table, 12, 2500, 400), "");
            Check(tile is { Id: "xp-reference", Value: "about 7,575 XP", Source: Provenance.Reference, SourceLabel: "REFERENCE ESTIMATE" }
                && tile.Detail == "Level 12 entered by you | 2,525 / 10,100 | about 404 XP / h | reference table, not verified for this build",
                "estimate card names the entered level, the table and its build status");
            var empty = Overview.XpTile(null, "Enter your level to convert the bar to XP");
            Check(empty is { Value: null, Source: Provenance.Reference } && empty.AutomationName.Contains("no data"), "missing estimate renders as unknown");
            var snapshot = Overview.LiveBar("xp.fill", 2500, 3, 3, 10, rested: false, rises: 0, xp: tile);
            Check(snapshot.Tiles.Length == 7 && snapshot.Tiles[5] == tile && snapshot.Tiles[3].Id == "level-pace" && snapshot.Tiles[6].Id == "recent-pace"
                && Overview.LiveBar("hp.fill", 2500, 3, 3, 10, xp: tile).Tiles.Length == 3, "card appended after pace, only for XP watches");
        }
        return count;
    }
}
