using System.Text;
using AnalyzerII.Core.Shell;

internal static class PreferencesTests
{
    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Preferences: " + description); }

        var dir = Path.Combine(Path.GetTempPath(), "analyzerii-prefs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings", "ui.json");

            var (missing, missingDiag) = UiPreferences.Load(path);
            Check(missing == UiPreferences.Default && missingDiag is null, "missing file gives defaults silently");
            Check(UiPreferences.Default is { Theme: UiTheme.Dark, ReduceMotion: true }, "defaults are dark with reduced motion");

            foreach (var prefs in new[] { new UiPreferences(UiTheme.Light, false), new UiPreferences(UiTheme.Dark, true),
                         new UiPreferences(UiTheme.Dark, true, "threat", "local.v2_x-1") })
            {
                Check(prefs.Save(path) is null, $"save {prefs}");
                var (loaded, diag) = UiPreferences.Load(path);
                Check(loaded == prefs && diag is null, $"round trip {prefs}");
                Check(!File.Exists(path + ".tmp"), "no temporary file left after save");
            }

            var drafts = AlertDraft.From(UiPreferences.Default);
            Check(drafts.Length == 14 && drafts.All(d => d.Seconds == "15"), "routine cooldown defaults");
            Check(drafts.Single(d => d.Id == "levelUp") is { Enabled: true, Sound: false, HasThreshold: false },
                "level reached is on and silent, without a threshold");
            var lowHealth = drafts.Single(d => d.Id == "health");
            var lowMana = drafts.Single(d => d.Id == "mana");
            Check(lowHealth is { HasThreshold: true, Threshold: "30", Enabled: true } && lowMana is { HasThreshold: true, Threshold: "20", Enabled: false }
                && drafts.Count(d => d.HasThreshold) == 2 && lowHealth.Read() == new AlertPolicy(true, false, false, 15, 30),
                "low health on at 30%, low mana opt in at 20%; no other category has a threshold");
            foreach (var invalidValue in new[] { "0", "96", "", " 30", "2.5", "-5" })
            {
                lowHealth.Threshold = invalidValue;
                Check(lowHealth.Read() == null && lowHealth.Preview().Contains("threshold"), "invalid threshold " + invalidValue);
            }
            lowHealth.Threshold = "95";
            Check(lowHealth.Read()?.LowPercent == 95 && lowHealth.Preview().Contains("clears at 100%"), "upper threshold boundary");
            lowHealth.Threshold = "45";
            Check(drafts.Single(d => d.Id == "xpRise").Read() == new AlertPolicy(false, false, false, 15), "XP alerts opt in and silent");
            var lost = drafts.Single(d => d.Id == "connectionLost");
            var restored = drafts.Single(d => d.Id == "connectionRestored");
            Check(lost.Enabled && lost.Sound && !restored.Sound && restored.Enabled, "distinct lifecycle sound defaults");
            Check(!drafts.Single(d => d.Id == "milestone").Enabled, "milestones opt in");
            lost.ShowPreview();
            Check(lost.PreviewText.Contains("suppressed"), "repeat within cooldown");
            lost.Seconds = "5";
            Check(lost.PreviewText == "" && lost.Preview().Contains("allowed"), "clear stale preview and accept exact boundary");
            lost.Enabled = false;
            Check(lost.Preview().Contains("off") && restored.Enabled, "muting does not mute recovery");
            foreach (var invalidValue in new[] { "-1", "", " 5", "1.5", "3601", "999999999999" })
            {
                lost.Seconds = invalidValue;
                Check(lost.Read() == null, "invalid cooldown " + invalidValue);
            }
            lost.Seconds = "3600";
            restored.Seconds = "0";
            var edited = new UiPreferences(UiTheme.Light) { Alerts = System.Collections.Immutable.ImmutableDictionary.CreateRange(
                drafts.ToDictionary(d => d.Id, d => d.Read()!)) };
            Check(edited.Save(path) == null, "persist full policy set");
            var (reload, issue) = UiPreferences.Load(path);
            Check(issue == null && reload.ToJson() == edited.ToJson() && reload.Alerts["connectionLost"].CooldownSeconds == 3600
                && reload.Alerts["connectionRestored"].CooldownSeconds == 0, "round trip independent policies");
            Check((reload with { Section = "overview" }).Alerts.Count == 14, "navigation preserves policies");
            Check(reload.Alerts["health"].LowPercent == 45 && reload.Alerts["mana"].LowPercent == 20 && reload.Alerts["xpRise"].LowPercent == null
                && !edited.ToJson().Contains("null"), "thresholds round trip; other categories omit them");
            foreach (var invalidValue in new[] { "{\"xpRise\":{\"enabled\":true,\"sound\":false,\"highPriority\":false,\"cooldownSeconds\":1,\"lowPercent\":30}}",
                         "{\"health\":{\"enabled\":true,\"sound\":false,\"highPriority\":false,\"cooldownSeconds\":1,\"lowPercent\":0}}",
                         "{\"mana\":{\"enabled\":true,\"sound\":false,\"highPriority\":false,\"cooldownSeconds\":1,\"lowPercent\":96}}" })
                Check(UiPreferences.Parse(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"alerts\":" + invalidValue + "}")).Problem != null, "reject threshold " + invalidValue);
            Check(UiPreferences.Parse(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"alerts\":{\"health\":{\"enabled\":false,\"sound\":false,\"highPriority\":false,\"cooldownSeconds\":1}}}"))
                .Preferences.Alerts["health"] is { LowPercent: null, Enabled: false }, "older saved health policy loads; default threshold applies at runtime");
            foreach (var invalidValue in new[] { "null", "[]", "{\"unknown\":{}}", "{\"health\":null}", "{\"health\":{}}" })
                Check(UiPreferences.Parse(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"alerts\":" + invalidValue + "}")).Problem != null, "reject invalid alert document");
            foreach (var invalidValue in new[] { "-1", "3601", "1.5", "0,\"cooldownSeconds\":1", "\"15\"" })
                Check(UiPreferences.Parse(Encoding.UTF8.GetBytes(edited.ToJson().Replace("\"cooldownSeconds\":3600", "\"cooldownSeconds\":" + invalidValue))).Problem != null, "reject invalid saved cooldown " + invalidValue);

            (string Json, UiPreferences? Expected)[] cases =
            [
                ("{\"schemaVersion\":1}", UiPreferences.Default),
                ("{\"schemaVersion\":1,\"theme\":\"light\"}", new UiPreferences(UiTheme.Light, true)),
                ("{\"schemaVersion\":1,\"reduceMotion\":false,\"future\":{\"x\":1}}", new UiPreferences(UiTheme.Dark, false)),
                ("", null),
                ("[]", null),
                ("{\"theme\":\"light\"}", null),
                ("{\"schemaVersion\":2,\"theme\":\"light\"}", null),
                ("{\"schemaVersion\":1.5}", null),
                ("{\"schemaVersion\":1,\"theme\":\"Light\"}", null),
                ("{\"schemaVersion\":1,\"theme\":1}", null),
                ("{\"schemaVersion\":1,\"reduceMotion\":\"false\"}", null),
                ("{\"schemaVersion\":1,\"theme\":\"dark\",\"theme\":\"light\"}", null),
                ("{\"schemaVersion\":1,", null),
                ("{\"schemaVersion\":1,\"section\":\"fishing\",\"profile\":\"starter\"}", new UiPreferences(Section: "fishing", Profile: "starter")),
                ("{\"schemaVersion\":1,\"section\":\"Fishing\"}", null),
                ("{\"schemaVersion\":1,\"section\":\"\"}", null),
                ("{\"schemaVersion\":1,\"section\":null}", null),
                ("{\"schemaVersion\":1,\"profile\":\"a\\\"b\"}", null),
                ("{\"schemaVersion\":1,\"profile\":\"..\\\\x\"}", null),
                ("{\"schemaVersion\":1,\"profile\":\"" + new string('p', 65) + "\"}", null),
            ];
            foreach (var (json, expected) in cases)
            {
                var (parsed, problem) = UiPreferences.Parse(Encoding.UTF8.GetBytes(json));
                if (expected is null)
                    Check(problem is not null && parsed == UiPreferences.Default, $"rejects {json}");
                else
                    Check(problem is null && parsed == expected, $"accepts {json}");
            }

            // A bad file is reported, falls back to defaults and is not rewritten by loading.
            File.WriteAllText(path, "{\"schemaVersion\":1,\"theme\":\"purple\"}");
            var (bad, badDiag) = UiPreferences.Load(path);
            Check(bad == UiPreferences.Default && badDiag?.Contains("theme") == true && badDiag.Contains(path), "bad file diagnostic names the file and field");
            Check(File.ReadAllText(path) == "{\"schemaVersion\":1,\"theme\":\"purple\"}", "loading leaves a bad file untouched");

            File.WriteAllText(path, "{\"schemaVersion\":1,\"pad\":\"" + new string('x', 20000) + "\"}");
            Check(UiPreferences.Load(path).Diagnostic?.Contains("larger") == true, "oversized file rejected");

            // Saving onto a directory fails cleanly and keeps the directory.
            var blocked = Path.Combine(dir, "blocked");
            Directory.CreateDirectory(blocked);
            Check(new UiPreferences(UiTheme.Light).Save(blocked) is string, "failed save returns a reason");
            Check(Directory.Exists(blocked) && !File.Exists(blocked + ".tmp"), "failed save leaves no temporary file");

            Check(new UiPreferences(UiTheme.Light, false).ToJson() == "{\"schemaVersion\":1,\"theme\":\"light\",\"reduceMotion\":false}\n", "stable serialized form");
            Check(new UiPreferences(Section: "threat", Profile: "starter").ToJson() == "{\"schemaVersion\":1,\"theme\":\"dark\",\"reduceMotion\":true,\"section\":\"threat\",\"profile\":\"starter\"}\n", "identifiers serialized");
            var refused = false;
            try { _ = new UiPreferences(Profile: "a\"b").ToJson(); } catch (InvalidOperationException) { refused = true; }
            Check(refused, "writer refuses an unsafe identifier");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
        return count;
    }
}
