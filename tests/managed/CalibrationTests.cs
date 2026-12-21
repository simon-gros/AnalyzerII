using System.Globalization;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Replay;

// P04.03 slice 2: managed recording reader and the calibration draft model.
internal static class CalibrationTests
{
    public static int Run(List<string> failures)
    {
        var checks = 0;
        void Check(bool ok, string message)
        {
            checks++;
            if (!ok)
                failures.Add("calibration: " + message);
        }
        bool Throws<T>(Action a) where T : Exception
        {
            try { a(); return false; } catch (T) { return true; }
        }

        // Recording reader against the fixture generator's independent digests.
        var replayDir = Path.Combine(AppContext.BaseDirectory, "replay");
        var recording = Recording.Open(replayDir);
        var oracle = File.ReadAllLines(Path.Combine(replayDir, "expected.tsv"))
            .Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).ToList();
        Check(recording.Frames.Select(f => f.FrameId).SequenceEqual(oracle.Select(o => ulong.Parse(o[0], CultureInfo.InvariantCulture))), "frame ids");
        foreach (var (frame, o) in recording.Frames.Zip(oracle))
        {
            var px = recording.Load(frame);
            Check(px.Width == int.Parse(o[2], CultureInfo.InvariantCulture) && px.Height == int.Parse(o[3], CultureInfo.InvariantCulture)
                && Recording.Fnv1a64(px.Bgra).ToString("x16", CultureInfo.InvariantCulture) == o[4], $"frame {frame.FrameId} digest");
        }
        var first = File.ReadAllBytes(Path.Combine(replayDir, "f0001.bmp"));
        var truncatedOk = true;
        for (var n = 0; n < first.Length; n++)
            truncatedOk &= Recording.DecodeBmp(first.AsSpan(0, n)) is null;
        Check(truncatedOk, "every truncated prefix rejected");

        var temp = Path.Combine(Path.GetTempPath(), "analyzerii-calibration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            foreach (var (manifest, code) in new[]
            {
                ("# analyzer-replay v2\n1\t0\ta.bmp\n", "bad_header"),
                ("# analyzer-replay v1\n1\t0\t..\\a.bmp\n", "bad_file_name"),
                ("# analyzer-replay v1\n1\t+0\ta.bmp\n", "malformed_line"),
                ("# analyzer-replay v1\n2\t5\ta.bmp\n2\t6\tb.bmp\n", "frame_id_not_increasing"),
                ("# analyzer-replay v1\n1\t5\ta.bmp\n2\t4\tb.bmp\n", "timestamp_regressed"),
                ("# analyzer-replay v1\n# nothing\n", "empty"),
            })
            {
                File.WriteAllText(Path.Combine(temp, "replay.tsv"), manifest);
                string? got = null;
                try { Recording.Open(temp); } catch (RecordingException e) { got = e.Code; }
                Check(got == code, $"manifest error {code} (got {got ?? "none"})");
            }

            // Calibration draft over the tracked demo baseline.
            var profilesDir = Path.Combine(AppContext.BaseDirectory, "profiles");
            var catalog = ProfileCatalog.Load(profilesDir, null).Documents;
            var baselineBytes = catalog.Select(d => d.Text).ToArray();
            var draft = CalibrationDraft.Create(catalog, "demo", new LayoutTarget(1920, 1080, 100));
            Check(draft.Preview is { Ok: true, Layout.Exact: true } && !draft.IsDirty, "empty draft equals baseline");

            var frame = new FramePixels(1, 0, 1920, 1080, new byte[1920 * 1080 * 4]);
            var i = (70 * 1920 + 90) * 4;
            (frame.Bgra[i], frame.Bgra[i + 1], frame.Bgra[i + 2]) = (30, 20, 10);
            draft.SampleAnchor("panel.corner", frame, 90, 70);
            draft.SelectRegion("meter", frame, 100, 80, 200, 50);
            Check(draft.IsDirty && draft.Preview.Layout?.Anchors[0] is { X: 90, Y: 70, Rgb: [10, 20, 30], Tolerance: 4 }, "sampled anchor");
            Check(draft.Preview.Layout?.Regions[0] is { X: 100, Y: 80, Width: 200, Height: 50 }, "selected region");

            draft.SetRegion("meter", 100, 80, 0, 50);
            Check(draft.Preview is { Ok: false, Error: { Path: "regions[0].width", Source: CalibrationDraft.DraftName } }, "invalid edit reported with field and source");
            Check(Throws<InvalidOperationException>(() => draft.Save(Path.Combine(temp, "bad.json"), [])), "invalid draft not saved");
            draft.SetRegion("meter", 100, 80, 200, 50);

            Check(Throws<InvalidOperationException>(() => draft.SampleAnchor("panel.corner", new FramePixels(2, 0, 2560, 1440, new byte[2560 * 1440 * 4]), 1, 1)),
                "client editing refused when frame differs from reference");

            // Export / import round trip, stale import, protected save, reset.
            var exported = draft.ToOverrideJson();
            var imported = CalibrationDraft.Import(catalog, "demo", exported, new LayoutTarget(1920, 1080, 100), out var importError);
            Check(importError is null && imported?.Preview.Layout?.Regions[0] is { X: 100, Width: 200 }, "import round trip");
            var stale = CalibrationDraft.Import(catalog, "demo", exported.Replace(draft.BaseDigest, "fnv1a64:0000000000000000"), null, out var staleError);
            Check(stale is null && staleError?.Path == "overrides.digest", "stale override refused on import");

            Check(Throws<InvalidOperationException>(() => draft.Save(Path.Combine(profilesDir, "demo.local.json"), [profilesDir])),
                "save into tracked profiles refused");

            // Review finding 3 (P04.03): replacing a dirty draft needs Save, Discard or Cancel.
            var asked = 0;
            bool FailingSave()
            {
                try { draft.Save(Path.Combine(profilesDir, "demo.local.json"), [profilesDir]); }
                catch (InvalidOperationException) { }
                return !draft.IsDirty;
            }
            Check(!DraftGuard.MayReplace(draft.IsDirty, () => { asked++; return DraftChoice.Cancel; }, () => throw new InvalidOperationException())
                && asked == 1 && draft.IsDirty, "cancel keeps the dirty draft without saving");
            Check(!DraftGuard.MayReplace(draft.IsDirty, () => DraftChoice.Save, FailingSave)
                && draft.IsDirty && draft.Preview.Layout?.Regions[0] is { X: 100, Width: 200 }, "failed save blocks replacement and keeps edits");
            Check(DraftGuard.MayReplace(draft.IsDirty, () => DraftChoice.Discard, () => throw new InvalidOperationException()),
                "discard allows replacement without saving");
            Check(DraftGuard.MayReplace(false, () => throw new InvalidOperationException(), () => throw new InvalidOperationException()),
                "clean draft is replaced without a prompt");
            var savePath = Path.Combine(temp, "overrides", "demo.json");
            draft.Save(savePath, [profilesDir]);
            Check(File.ReadAllText(savePath) == exported && !draft.IsDirty, "saved override");
            Check(catalog.Select(d => d.Text).SequenceEqual(baselineBytes)
                && ProfileCatalog.Load(profilesDir, null).Documents.Count == catalog.Count, "baseline untouched");

            var adopt = CalibrationDraft.Create(catalog, "demo");
            adopt.AdoptReference(new FramePixels(3, 0, 3840, 2036, new byte[16]), 100);
            Check(adopt.Preview is { Ok: true, Layout: { Exact: true, Target.Width: 3840, Target.Height: 2036 } }, "adopted reference");

            draft.Reset();
            Check(draft.Preview.Layout?.Regions[0] is { X: 84, Width: 320 } && !draft.IsDirty, "reset to baseline");
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
        return checks;
    }
}
