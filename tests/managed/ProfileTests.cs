using System.Text;
using AnalyzerII.Core.Shell;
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
        var catalog = ProfileCatalog.Load(dir, null).Documents;

        // Same expectation as tests/fixtures/profile_layout.tsv case height-1440.
        var r = ProfileResolver.Resolve(catalog, "demo-scaled", target: new LayoutTarget(2560, 1440, 100));
        Check(r.Ok && r.Chain is ["profiles/demo/base.json", "profiles/demo/scaled.json"], "chain");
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

        // A1: calibration survives inheritance, JSON serialization and a digest-pinned local mask edit.
        var barDoc = new ProfileDocument("local/bar.json", """
            {"schemaVersion":2,"id":"bar","extends":"starter",
             "regions":[{"id":"value","height":1}],
             "detectors":[{"id":"value.number","kind":"colorCoverage","unit":"basisPoints","enabled":true,
              "fill":{"rgb":[40,80,120],"tolerance":5,"direction":"leftToRight","dividerColumns":[3,7]}}]}
            """);
        ProfileDocument[] bars = [.. catalog, barDoc];
        var bar = ProfileResolver.Resolve(bars, "bar", target: new LayoutTarget(1920, 1080, 100));
        Check(bar.Ok && bar.Layout?.Regions[0].Height == 1 && bar.Profile?.GetProperty("detectors")[0]
            .GetProperty("fill").GetProperty("dividerColumns")[1].GetInt32() == 7, "bar fill survives resolution");
        var mask = new ProfileDocument("local/mask.json", $$$"""
            {"schemaVersion":2,"overrides":{"id":"bar","digest":"{{{bar.BaseDigest}}}"},
             "detectors":[{"id":"value.number","fill":{"dividerColumns":[4]}}]}
            """);
        var edited = ProfileResolver.Resolve(bars, "bar", mask);
        var fill = edited.Profile?.GetProperty("detectors")[0].GetProperty("fill");
        Check(edited.Ok && fill?.GetProperty("dividerColumns").GetArrayLength() == 1
            && fill?.GetProperty("direction").GetString() == "leftToRight", "mask replaces array, keeps direction");
        var outside = ProfileResolver.Resolve(bars, "bar", mask with { Text = mask.Text.Replace("[4]", "[64]") });
        Check(outside.Error is { Path: "detectors[0].fill.dividerColumns[0]", Source: "local/mask.json" }, "invalid mask names its override");

        // Identified strip -> Rust fill endpoint. A divider inside the prefix counts toward distance.
        var generation = Guid.NewGuid();
        var pixels = new byte[72 * 9 * 4];
        for (int i = 0; i < 32; i++)
        {
            if (i is 3 or 7) continue;
            var offset = (8 * 72 + 8 + i) * 4;
            pixels[offset] = 120; pixels[offset + 1] = 80; pixels[offset + 2] = 40;
        }
        var strip = new WindowStatus(true, "fixture") { Width = 1920, Height = 1080,
            Crop = LiveCrop.CreateBarStrip("0", "0", "72", "9", 1920, 1080), Pixels = pixels,
            Identity = new(generation, 1), CaptureNs = 100 };
        using var reader = BarReader.Create(strip, bar, "value.number")!;
        Check(reader.TryRead(strip, 101, out var half) && half == 5000, "physical half through Rust ABI");
        Check(!reader.TryRead(strip, 102, out _), "duplicate cannot refresh");
        Check(reader.RemainingMs(100, 1500000099) == 1 && !reader.Fresh(100, 1500000100) && !reader.Fresh(100, 99), "capture age boundary");
        Check(!reader.TryRead(strip with { Identity = new(Guid.NewGuid(), 2) }, 103, out _), "foreign helper");
        Check(!reader.TryRead(strip with { Crop = LiveCrop.CreateBarStrip("0", "0", "72", "9", 1920, 1080) }, 103, out _), "foreign grant");
        pixels[0] = 255;
        Check(reader.TryRead(strip with { Identity = new(generation, 2) }, 104, out var missing) && missing == null, "anchor lost returns unknown");
        pixels[0] = 0;
        Check(reader.TryRead(strip with { Identity = new(generation, 3) }, 1500000100, out var expired) && expired == null, "stale is not zero");
        Check(reader.TryRead(strip with { Identity = new(generation, 4), CaptureNs = 1600000000 }, 1600000001, out var recovery)
            && recovery == 5000, "fresh recovery");
        Check(BarReader.Create(strip with { Crop = LiveCrop.Create("0", "0", "72", "9", 1920, 1080) }, bar, "value.number") == null,
            "ordinary preview cannot start bar tracking");

        var xpDoc = barDoc with { Text = barDoc.Text.Replace("\"direction\"", "\"normalXp\":{\"rgb\":[160,40,180],\"tolerance\":5,\"rowOffset\":-1},\"direction\"") };
        var xpPlan = ProfileResolver.Resolve([.. catalog, xpDoc], "bar", target: new LayoutTarget(1920, 1080, 100));
        using var xp = BarReader.Create(strip, xpPlan, "value.number")!;
        Check(xp.TryRead(strip, 101, out var blue, out var rested) && rested == true && blue == 5000,
            "configured primary XP fill is rested");
        var purple = new byte[pixels.Length];
        for (int i = 0; i < 32; i++)
        {
            if (i is 3 or 7) continue;
            var offset = (7 * 72 + 8 + i) * 4;
            purple[offset] = 180; purple[offset + 1] = 40; purple[offset + 2] = 160;
        }
        Check(xp.TryRead(strip with { Identity = new(generation, 2), Pixels = purple }, 102, out var normal, out rested)
            && rested == false && normal == blue, "normal XP on alternate row preserves fill");
        Array.Copy(pixels, 8 * 72 * 4, purple, 8 * 72 * 4, 72 * 4);
        Check(xp.TryRead(strip with { Identity = new(generation, 3), Pixels = purple }, 103, out var mixed, out rested)
            && mixed == null && rested == null, "mixed colors suppress both fields");

        xp.Dispose();
        Check(!xp.TryRead(strip with { Identity = new(generation, 4) }, 104, out _), "retired plan cannot read");
        var clipped = strip with { Crop = LiveCrop.CreateBarStrip("0", "8", "72", "1", 1920, 1080) };
        Check(BarReader.Create(clipped, xpPlan, "value.number") == null, "missing alternate row or anchor fails before watch starts");
        var narrow = strip with { Crop = LiveCrop.CreateBarStrip("0", "0", "71", "9", 1920, 1080) };
        Check(BarReader.Create(narrow, bar, "value.number") == null, "partial track rejected at preparation");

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
