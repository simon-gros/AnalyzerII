using AnalyzerII.Core.Ledger;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Shell;

/// <summary>
/// P32.01/.02 AwardWatch: native line finding and tracking, a fake OCR worker whose answer is the
/// digit box width (so one text reads the same every frame), and the session ledger.
/// </summary>
internal static class AwardTests
{
    private const int W = 600, H = 300;

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Award: " + description); }
        Run().GetAwaiter().GetResult();
        return count;

        async Task Run()
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe");
            var opened = 0;
            Task<OcrPreviewClient> Open(CancellationToken stop)
            {
                opened++;
                return OcrPreviewClient.StartAsync(exe, Path.GetTempPath(), stop, ["--fake-ocr", "award"]);
            }
            var crop = LiveCrop.Create("100", "100", $"{W}", $"{H}", 3840, 2036)!;
            var ledger = new ObservedLedger();
            var calibration = new AwardCalibration(0x800070, 24, 56);
            await using var watch = new AwardWatch(crop, calibration, ledger, Open);
            var generation = Guid.NewGuid();
            const ulong S = 1_000_000_000;
            WindowStatus Frame(ulong id, ulong ns, byte[] px, Guid? gen = null) => new(true, "test")
            {
                Width = 3840, Height = 2036, Crop = crop, Pixels = px,
                Identity = new(gen ?? generation, id), CaptureNs = ns,
            };

            var award = Canvas(digits: 2, at: (100, 80));
            Check((await watch.ObserveAsync(Frame(1, S, award))).Count == 0 && opened == 1, "one read is not an award; OCR starts on the first complete line");
            var first = await watch.ObserveAsync(Frame(2, S + S / 2, award));
            // Digit box: two 45 px glyphs 51 px apart, padded 9 px each side: 114 px.
            Check(first is [{ FirstFrame: 1, FirstNs: S, Value: 114 }] && watch.TotalXp == 114, "second matching read publishes the award once, identified by its first frame");
            Check(watch.LastSightings is [{ X: 100, Y: 80, Complete: true, Value: 114 }], "diagnostic sighting in crop pixels");
            Check((await watch.ObserveAsync(Frame(2, 2 * S, award))).Count == 0 && watch.Analyzed == 2, "a repeated frame id is ignored");
            Check((await watch.ObserveAsync(Frame(3, 2 * S, award))).Count == 0, "the same text never counts twice");
            Check(ledger.Summary(LedgerSignal.XpAwardPoints, watch.Source) is { Events: 1, Total: 114, Duplicates: 0 }
                && ledger.Summary(LedgerSignal.XpBarBasisPoints).Events == 0, "one exact-XP gain in its own signal");

            // An equal award after the first text's life is a second award.
            Check((await watch.ObserveAsync(Frame(4, 7 * S, Canvas(0, (0, 0))))).Count == 0, "an empty frame ages tracks");
            await watch.ObserveAsync(Frame(5, 8 * S, award));
            var second = await watch.ObserveAsync(Frame(6, 8 * S + S / 2, award));
            Check(second is [{ FirstFrame: 5, Value: 114 }] && watch.TotalXp == 228 && watch.Readable == 2, "equal awards at different times both count");

            // Only a partial line ("XP" with the digits covered): on screen, amount unknown.
            var partial = Canvas(digits: 0, at: (100, 80));
            await watch.ObserveAsync(Frame(7, 20 * S, partial));
            var ended = await watch.ObserveAsync(Frame(8, 26 * S, Canvas(0, (0, 0))));
            Check(ended is [{ FirstFrame: 7, Value: null }] && watch.Unreadable == 1 && watch.TotalXp == 228, "an unread award is unknown, not zero, and adds no XP");

            // A new helper generation ends every track first.
            await watch.ObserveAsync(Frame(9, 30 * S, award));
            var restarted = await watch.ObserveAsync(Frame(1, 30 * S + S / 2, award, Guid.NewGuid()));
            Check(restarted is [{ FirstFrame: 9, Value: null }], "a capture restart ends the pending award as unreadable");
            Check(watch.End() is [{ FirstFrame: 1, Value: null }] && watch.Unreadable == 3, "End finishes the new generation's single-read track as unreadable");

            // Audit 2026-12-22 #1: identity is assigned at confirmation, not taken from the first frame.
            var audit = new ObservedLedger();
            await using var simultaneous = new AwardWatch(crop, calibration, audit, Open);
            var same = simultaneous.Record([new(100, 10 * S, 60, 1), new(100, 10 * S, 54, 1)]);
            Check(same is [{ Value: 60, Sequence: 1 }, { Value: 54, Sequence: 2 }]
                && audit.Summary(LedgerSignal.XpAwardPoints, simultaneous.Source) is { Events: 2, Total: 114, Duplicates: 0 },
                "two awards first seen on one frame are two gains totalling 114");
            var reversed = simultaneous.Record([new(130, 13 * S, 60, 1)]).Concat(simultaneous.Record([new(120, 12 * S, 60, 1)])).ToArray();
            Check(reversed is [{ FirstFrame: 130, Sequence: 3 }, { FirstFrame: 120, FirstNs: 12 * S, Sequence: 4 }]
                && audit.Summary(LedgerSignal.XpAwardPoints, simultaneous.Source) is { Events: 4, Total: 234, Rejected: 0 },
                "an earlier sighting confirmed later is accepted and keeps its first-sighting time");
            Check(simultaneous.Record([new(140, 14 * S, 0, 0)]) is [{ Value: null, Sequence: 0 }]
                && audit.Summary(LedgerSignal.XpAwardPoints, simultaneous.Source).Events == 4, "an unread award adds no gain and no identity");

            var before = watch.Analyzed;
            await watch.ObserveAsync(Frame(50, 40 * S, new byte[16]));
            await watch.ObserveAsync(Frame(51, 41 * S, award) with { Crop = LiveCrop.Create("0", "0", $"{W}", $"{H}", 3840, 2036) });
            Check(watch.Analyzed == before, "wrong pixel size or another crop is never analysed");

            // The same text at client x=410, beyond the camera hand-off interval.
            var left = LiveCrop.AnalysisField(new(100, 100, W, H), 3840, 2036)!;
            var right = LiveCrop.AnalysisField(new(400, 100, W, H), 3840, 2036)!;
            LiveCrop[] grants = [left, right];
            await using var pair = new AwardWatch(grants, calibration, new(), Open);
            grants[1] = LiveCrop.AnalysisField(right.Region, 3840, 2036)!;
            await pair.ObserveAsync(Frame(1, S, Canvas(2, (310, 80))) with { Crop = left });
            var moved = Frame(2, 3 * S, Canvas(2, (10, 70))) with { Crop = right };
            await pair.ObserveAsync(moved with { Crop = grants[1], Identity = new(Guid.NewGuid(), 2) });
            await pair.ObserveAsync(moved with { Width = 3800 });
            Check(pair.Analyzed == 1, "replacement grants and resized clients cannot reset a pending award");
            var confirmed = await pair.ObserveAsync(moved);
            Check(confirmed is [{ FirstFrame: 1, Value: 114 }] && pair.TotalXp == 114 && pair.End().Count == 0,
                "one drifting award confirmed across two fields in client coordinates");

            // More glyph-sized blobs than the work limit: the frame is rejected, not read.
            await using var greedy = new AwardWatch(crop, new(0x800070, 24, 8), new ObservedLedger(), Open);
            var many = Canvas(0, (0, 0));
            for (var i = 0; i < 600; i++)
                Rect(many, 4 + i % 40 * 14, 4 + i / 40 * 14, 6, 6);
            await greedy.ObserveAsync(Frame(1, S, many));
            Check(greedy.Rejected == 1 && greedy.LastSightings.Count == 0, "too many blobs is a rejected frame");
        }
    }

    // Solid stand-ins with the measured 4K glyph boxes, in rgb(128, 0, 112): X, P, colon, digits.
    internal static byte[] Canvas(int digits, (int X, int Y) at)
    {
        var px = new byte[W * H * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 30; px[i + 1] = 90; px[i + 2] = 40; px[i + 3] = 255; }
        if (at == (0, 0)) return px;
        var (x, y) = at;
        Rect(px, x, y, 56, 57);
        Rect(px, x + 62, y, 40, 56);
        if (digits == 0) return px;
        Rect(px, x + 109, y + 18, 11, 11);
        Rect(px, x + 109, y + 46, 11, 11);
        for (var d = 0; d < digits; d++) Rect(px, x + 150 + d * 51, y, 45, 59);
        return px;
    }

    private static void Rect(byte[] px, int x, int y, int w, int h)
    {
        for (var yy = y; yy < y + h; yy++)
            for (var xx = x; xx < x + w; xx++)
            {
                var i = (yy * W + xx) * 4;
                (px[i], px[i + 1], px[i + 2], px[i + 3]) = ((byte)112, (byte)0, (byte)128, (byte)255);
            }
    }
}
