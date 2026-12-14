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
