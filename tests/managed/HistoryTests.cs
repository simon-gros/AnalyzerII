using System.Text;
using AnalyzerII.Core.History;
using AnalyzerII.Core.Shell;

/// <summary>P19.04 opt-in local combat history: labels, atomic versioned file, retention,
/// damaged-file refusal, deletion and what is (not) stored.</summary>
internal static class HistoryTests
{
    private const ulong S = 1_000_000_000;

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("History: " + description); }

        foreach (var (text, expected) in new (string?, string?)[] { (null, null), ("", null), ("   ", null), (" Hunter main ", "Hunter main"),
                     ("Ælfrīð", "Ælfrīð"), ("O'Neil-2.alt_b", "O'Neil-2.alt_b"), (new string('a', 32), new string('a', 32)) })
            Check(CombatHistoryStore.TryLabel(text, out var label) && label == expected, $"label accepted: '{text}'");
        foreach (var bad in new[] { new string('a', 33), "a<b", "a/b", "a\tb", "a\nb", "two  spaces", "emoji 🎮", "a;b" })
            Check(!CombatHistoryStore.TryLabel(bad, out var none) && none == null, $"label refused: '{bad}'");

        var dir = Path.Combine(Path.GetTempPath(), "analyzerii-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new CombatHistoryStore(dir);
            Check(store.Load() is { Entries.Count: 0, LastCharacter: null, Problem: null } && !File.Exists(store.Path), "missing file is empty history");

            var fight = new FightSummary(10, 5 * S, 9 * S, FightEnd.LeftCombat, false, new("Prideclaw", 6, TargetReaction.Hostile), 1,
                93, 6, 1, 9, 1, 2, 9000, 7000, 8000, 6000, 60);
            var stopped = fight with { StartNs = 20 * S, EndNs = 23 * S, End = FightEnd.Stopped, Kills = 0, Xp = 0, DamageDealt = 0, HitsDealt = 0 };
            var watch = new CombatWatchResult(new CombatTotals().Add(fight).Add(stopped), [fight, stopped], 114, 2, 1, true, 30 * S);
            var entry = CombatHistoryEntry.From(watch, "Hunter main", "hud-v1", 2 * S, new DateTimeOffset(2026, 12, 22, 18, 0, 0, TimeSpan.Zero));
            Check(entry is { Identity: "unverified", Character: "Hunter main", Profile: "hud-v1", DurationMs: 28_000, Fights: 2, PartialFights: 1,
                    Kills: 1, Dealt: 93, XpAttributed: 60, XpRead: 114, Awards: 2, UnreadAwards: 1, AwardsComplete: true }
                && entry.FightList is [{ StartMs: 3000, DurationMs: 4000, End: "LeftCombat", Target: "Prideclaw", Reaction: "Hostile", Crits: 1, HealthEndBp: 7000 },
                    { StartMs: 18_000, End: "Stopped", Dealt: 0 }],
                "an entry keeps watch-relative times, totals, partial fights and XP read beside XP attributed");
            Check(store.Append(entry) == null && store.Load() is { Entries: [{ Character: "Hunter main" } loaded], LastCharacter: "Hunter main", Problem: null }
                && loaded.FightList.Count == 2 && loaded.EndedUtc == entry.EndedUtc && !File.Exists(store.Path + ".tmp"),
                "append round trips atomically and remembers the label");
            var json = File.ReadAllText(store.Path);
            Check(json.Contains("\"schemaVersion\":1") && json.Contains("\"identity\":\"unverified\"")
                && !json.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && !json.Contains("frame", StringComparison.OrdinalIgnoreCase),
                "versioned, labelled unverified, no user name or frame data");
            Check(store.Append(entry with { Character = null }) == null && store.Load() is { Entries.Count: 2, LastCharacter: "Hunter main" },
                "an unlabelled watch keeps the last label for the next one");
            Check(store.Append(entry with { Identity = "verified" }) != null && store.Append(entry with { Character = "a<b" }) != null
                && store.Load().Entries.Count == 2, "verified identity and invalid labels are refused before P34");

            for (var i = 0; i < CombatHistoryStore.Retention + 5; i++) store.Append(entry with { Id = i.ToString() });
            Check(store.Load().Entries is { Count: CombatHistoryStore.Retention } kept && kept[0].Id == "5" && kept[^1].Id == (CombatHistoryStore.Retention + 4).ToString(),
                "retention keeps the newest watches");

            var before = File.ReadAllBytes(store.Path);
            foreach (var damaged in new[] { "{", "[]", "{\"schemaVersion\":2,\"lastCharacter\":null,\"entries\":[]}",
                         Encoding.UTF8.GetString(before).Replace("\"identity\":\"unverified\"", "\"identity\":\"verified\""),
                         Encoding.UTF8.GetString(before).Replace("\"character\":\"Hunter main\"", "\"character\":\"a<b\"") })
            {
                File.WriteAllText(store.Path, damaged);
                Check(store.Load() is { Entries.Count: 0, Problem: not null } && store.Append(entry) != null && File.ReadAllText(store.Path) == damaged,
                    "a damaged or newer file is reported and never overwritten: " + damaged[..Math.Min(40, damaged.Length)]);
            }
            Check(store.Delete() == null && !File.Exists(store.Path) && store.Delete() == null && store.Append(entry) == null
                && store.Load().Entries.Count == 1, "delete removes all history and a new history can start");
            Check(CombatHistoryStore.Summary(0, null) == "No combat watches saved." && CombatHistoryStore.Summary(3, null).Contains("unverified")
                && CombatHistoryStore.Summary(3, "damaged") == "damaged", "settings summary");

            var prefs = UiPreferences.Parse(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"combatHistory\":true}"));
            Check(prefs is { Problem: null, Preferences.CombatHistory: true } && !UiPreferences.Default.CombatHistory
                && UiPreferences.Parse(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"combatHistory\":\"yes\"}")).Problem != null
                && prefs.Preferences.ToJson().Contains("\"combatHistory\":true") && !UiPreferences.Default.ToJson().Contains("combatHistory"),
                "history opt-in is off by default, a strict boolean, and the label never enters ui.json");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        return count;
    }
}
