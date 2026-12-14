using System.Text;
using AnalyzerII.Core.Profiles;

// P04.03 bridge: C# -> analyzer_profile_resolve (C ABI) -> Rust profile resolution and layout.
internal static class ProfileTests
{
    public static int Run(List<string> failures)
    {
        var checks = 0;
        void Check(bool ok, string message)
        {
            checks++;
            if (!ok)
                failures.Add("profile: " + message);
        }

        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "analyzer_ffi.dll")))
        {
            failures.Add("profile: analyzer_ffi.dll missing next to the smoke test; run the native step first");
            return 0;
        }
        var dir = Path.Combine(AppContext.BaseDirectory, "profiles");
        var catalog = Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal)
            .Select(f => new ProfileDocument("demo/" + Path.GetFileName(f), File.ReadAllText(f)))
            .ToArray();

        // Same expectation as tests/fixtures/profile_layout.tsv case height-1440.
        var r = ProfileResolver.Resolve(catalog, "demo-scaled", target: new LayoutTarget(2560, 1440, 100));
        Check(r.Ok && r.Chain is ["demo/base.json", "demo/scaled.json"], "chain");
        Check(r.Layout is { Exact: false, ScaleNum: 4, ScaleDen: 3 }, "scale");
        Check(r.Layout?.Regions is [{ Id: "meter", X: 112, Y: 85, Width: 427, Height: 128, Anchors: ["panel.corner"] }], "scaled region");
        Check(r.Layout?.Anchors is [{ Id: "panel.corner", Rgb: [28, 28, 28], Tolerance: 4 }], "anchor");
        Check(r.Profile?.GetProperty("scaling").GetString() == "uiScaleHeight", "merged profile json");
        Check(r.BaseDigest?.StartsWith("fnv1a64:", StringComparison.Ordinal) == true, "digest");

        var exact = ProfileResolver.Resolve(catalog, "demo", target: new LayoutTarget(1920, 1080, 100));
        Check(exact.Layout is { Exact: true } && exact.Layout.Regions[0] is { X: 84, Y: 64, Width: 320, Height: 96 }, "reference identity");
        var fixedOther = ProfileResolver.Resolve(catalog, "demo", target: new LayoutTarget(2560, 1440, 100));
        Check(fixedOther is { Ok: true, Layout: null, LayoutError.Path: "scaling" }, "fixed profile refuses other target");

        // A user override pinned to the baseline digest applies; a stale one is rejected.
        var local = new ProfileDocument("local/demo.json",
            $$"""{"schemaVersion":2,"overrides":{"id":"demo","digest":"{{exact.BaseDigest}}"},"regions":[{"id":"meter","x":90}]}""");
        var applied = ProfileResolver.Resolve(catalog, "demo", local, new LayoutTarget(1920, 1080, 100));
        Check(applied.Ok && applied.Chain?[^1] == "local/demo.json" && applied.Layout?.Regions[0].X == 90, "local override");
        var stale = new ProfileDocument("local/demo.json", local.Text.Replace(exact.BaseDigest!, "fnv1a64:0000000000000000"));
        var rejected = ProfileResolver.Resolve(catalog, "demo", stale);
        Check(rejected is { Ok: false, Error: { Path: "overrides.digest", Source: "local/demo.json" } }, "stale override");
        Check(ProfileResolver.Resolve(catalog, "demo").Profile?.GetProperty("regions")[0].GetProperty("x").GetInt32() == 84,
            "baseline unchanged");

        // ABI contract: version, malformed request, size negotiation from an empty buffer.
        var request = Encoding.UTF8.GetBytes("""{"catalog":[],"id":"demo"}""");
        Check(ProfileResolver.Call(2, request, 0, out _) == ProfileResolver.StatusVersionMismatch, "version mismatch");
        Check(ProfileResolver.Call(1, Encoding.UTF8.GetBytes("{\"id\":1}"), 0, out _) == ProfileResolver.StatusInvalidArgument, "malformed request");
        Check(ProfileResolver.Call(1, request, 0, out var grown) == ProfileResolver.StatusOk
            && Encoding.UTF8.GetString(grown).Contains("\"ok\":false", StringComparison.Ordinal),
            "negotiated result");
        Check(ProfileResolver.Call(1, request, 1, out var small) == ProfileResolver.StatusOk && small.SequenceEqual(grown), "regrow from tiny buffer");
        return checks;
    }
}
