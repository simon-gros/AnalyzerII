using System.Security.Cryptography;
using AnalyzerII.Core.Profiles;

// P04.04: tracked baselines plus user-local profiles; local changes never replace tracked ones.
internal static class ProfileCatalogTests
{
    public static int Run(List<string> failures)
    {
        var checks = 0;
        void Check(bool ok, string message)
        {
            checks++;
            if (!ok)
                failures.Add("catalog: " + message);
        }
        bool Throws<T>(Action a) where T : Exception
        {
            try { a(); return false; } catch (T) { return true; }
        }
        static string Hash(string dir) => Convert.ToHexString(SHA256.HashData(
            Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .SelectMany(f => File.ReadAllBytes(f)).ToArray()));

        var tracked = Path.Combine(AppContext.BaseDirectory, "profiles");
        var trackedHash = Hash(tracked);
        var temp = Path.Combine(Path.GetTempPath(), "analyzerii-catalog-" + Guid.NewGuid().ToString("N"));
        var local = Path.Combine(temp, "local");
        try
        {
            var catalog = ProfileCatalog.Load(tracked, local);
            Check(catalog.ProfileIds.Order(StringComparer.Ordinal).SequenceEqual(["demo", "demo-scaled", "starter"]), "tracked ids");
            Check(!catalog.IsLocal("starter") && catalog.Documents.All(d => d.Name.StartsWith("profiles/", StringComparison.Ordinal)), "tracked names");
            Check(Throws<InvalidOperationException>(() => ProfileCatalog.Load(tracked, Path.Combine(tracked, "local"))), "local inside tracked refused");

            var starter = ProfileResolver.Resolve(catalog.Documents, "starter");
            Check(starter is { Ok: true } && starter.Profile?.GetProperty("source").GetString() == "live"
                && starter.Profile.Value.GetProperty("detectors").EnumerateArray().All(d => !d.GetProperty("enabled").GetBoolean()),
                "starter is a disabled live template");

            Check(Throws<ArgumentException>(() => catalog.CreateLocalProfile("My HUD", "starter")), "bad id");
            Check(Throws<InvalidOperationException>(() => catalog.CreateLocalProfile("demo", "starter")), "tracked id reused");
            Check(Throws<InvalidOperationException>(() => catalog.CreateLocalProfile("mine", "missing")), "unknown base");
            var path = catalog.CreateLocalProfile("my-hud", "starter");
            Check(File.Exists(path) && ProfileCatalog.IsInside(path, local), "local profile written to local folder");

            var reloaded = ProfileCatalog.Load(tracked, local);
            Check(reloaded.IsLocal("my-hud") && !reloaded.IsLocal("starter"), "local flag");
            Check(Throws<InvalidOperationException>(() => reloaded.CreateLocalProfile("my-hud", "starter")), "existing local id refused");
            var mine = ProfileResolver.Resolve(reloaded.Documents, "my-hud");
            Check(mine is { Ok: true, Chain: ["profiles/defaults/starter.json", "local/my-hud.json"] }
                && mine.Profile?.GetProperty("detectors")[0].GetProperty("enabled").GetBoolean() == false, "local profile inherits disabled detectors");

            // A local copy claiming a tracked id is an error, not a silent replacement.
            File.WriteAllText(Path.Combine(local, "shadow.json"), File.ReadAllText(Path.Combine(tracked, "demo", "base.json")));
            var shadowed = ProfileResolver.Resolve(ProfileCatalog.Load(tracked, local).Documents, "demo");
            Check(shadowed is { Ok: false, Error: { Path: "id", Source: "local/shadow.json" } }, "duplicate id across tracked/local reported");

            // An override of the local profile saves under overrides and leaves both folders' baselines alone.
            var draft = CalibrationDraft.Create(reloaded.Documents, "my-hud", new LayoutTarget(1920, 1080, 100));
            draft.SetRegion("value", 10, 10, 50, 20);
            var overridePath = Path.Combine(temp, "overrides", "my-hud.json");
            Check(Throws<InvalidOperationException>(() => draft.Save(Path.Combine(tracked, "x.json"), reloaded.ProtectedDirectories)), "override into tracked refused");
            draft.Save(overridePath, reloaded.ProtectedDirectories);
            Check(File.Exists(overridePath) && File.ReadAllText(path).Contains("\"extends\": \"starter\"", StringComparison.Ordinal), "override separate from local profile");
        }
        finally
        {
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
        }
        Check(Hash(tracked) == trackedHash, "tracked profiles byte-identical after all operations");
        return checks;
    }
}
