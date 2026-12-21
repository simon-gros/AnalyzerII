using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Replay;
using AnalyzerII.Core.Shell;
using AnalyzerII.Core.Profiles;

// OCR preview protocol v1, client side (the service side is tested in analyzer-core ocr::service).
internal static class OcrPreviewTests
{
    public static int Run(List<string> failures)
    {
        var checks = 0;
        void Check(bool ok, string message)
        {
            checks++;
            if (!ok)
                failures.Add("ocr preview: " + message);
        }
        bool Throws<T>(Action a) where T : Exception
        {
            try { a(); return false; } catch (T) { return true; }
        }

        // 3x2 frame, pixel (x, y) = bytes [x, y, 10x+y, 255]; crop (1,0) 2x2 must pick rows in order.
        var bgra = new byte[3 * 2 * 4];
        for (var y = 0; y < 2; y++)
            for (var x = 0; x < 3; x++)
                bgra.AsSpan((y * 3 + x) * 4, 4).SetBytes((byte)x, (byte)y, (byte)(10 * x + y), 255);
        var frame = new FramePixels(1, 0, 3, 2, bgra);
        Check(OcrPreviewClient.BuildRequest(7, frame, 1, 0, 2, 2, 3)
              == """{"id":7,"width":2,"height":2,"hex":"01000AFF020014FF01010BFF020115FF","scale":3}""", "crop request bytes");
        Check(Throws<ArgumentOutOfRangeException>(() => OcrPreviewClient.BuildRequest(1, frame, 2, 0, 2, 1, 1)), "crop outside frame refused");
        Check(Throws<ArgumentOutOfRangeException>(() => OcrPreviewClient.BuildRequest(1, frame, 0, 0, 0, 1, 1)), "empty crop refused");

        var ok = OcrPreviewClient.ParseResponse(
            """{"id":4,"ok":true,"provider":"pp-ocrv6-medium","language":"mul","text":"17.83","rows":1,"number":{"coefficient":1783,"scale":2},"minConfidence":0.98,"fragments":[],"micros":4200}""", 4);
        Check(ok is { Ok: true, Text: "17.83", Number: 17.83m, MinConfidence: 0.98, Micros: 4200, Provider: "pp-ocrv6-medium" }, "parse reading");
        var blank = OcrPreviewClient.ParseResponse(
            """{"id":5,"ok":true,"provider":"p","language":"mul","text":"","rows":0,"number":null,"minConfidence":null,"fragments":[],"micros":10}""", 5);
        Check(blank is { Ok: true, Text: "", Number: null, MinConfidence: null }, "blank is not zero");
        var error = OcrPreviewClient.ParseResponse("""{"id":6,"ok":false,"error":"crop size out of range"}""", 6);
        Check(error is { Ok: false, Error: "crop size out of range" }, "service error");
        Check(Throws<OcrPreviewException>(() => OcrPreviewClient.ParseResponse("""{"id":9,"ok":false,"error":"x"}""", 8)), "mismatched id");
        Check(Throws<OcrPreviewException>(() => OcrPreviewClient.ParseResponse("""{"id":null,"ok":false,"error":"bad request"}""", 8)), "unpaired error");
        var catalog = ProfileCatalog.Load(Path.Combine(AppContext.BaseDirectory, "profiles"), null).Documents;
        var target = new LayoutTarget(1920, 1080, 100);
        var draft = CalibrationDraft.Create(catalog, "starter", target);
        var image = new WindowStatus(true, "synthetic") { Width = 1920, Height = 1080, CaptureNs = 100, Identity = new(Guid.NewGuid(), 42),
            Crop = LiveCrop.Create("0", "0", "72", "32", 1920, 1080), Pixels = new byte[72 * 32 * 4] };
        NumericPreview? Plan(WindowStatus shot) => NumericPreview.Prepare(shot, draft.Preview, "value.number");
        Check(Plan(image) == null, "disabled baseline");
        draft.SetDetectorEnabled("value.number", true);
        Check(Plan(image) is { X: 8, Y: 8, Width: 64, Height: 24, FloorBp: 9500 }, "resolved crop and detector");
        Check(Plan(image with { Width = 1919 }) == null, "client mismatch");
        Check(Plan(image with { Crop = LiveCrop.Create("1", "0", "72", "32", 1920, 1080) }) == null, "anchor outside authorization");
        Check(Plan(image with { Pixels = [0] }) == null, "truncated pixels");
        Check(Plan(image with { Crop = LiveCrop.Create("0", "0", "71", "32", 1920, 1080), Pixels = new byte[71 * 32 * 4] }) == null, "partial field");
        image.Pixels![2] = 9;
        Check(Plan(image) == null, "anchor mismatch");
        image.Pixels[2] = 8;
        var plan = Plan(image)!;
        Check(plan != null, "inclusive anchor tolerance");
        Check(plan?.Identity == image.Identity && plan?.Frame is { FrameId: 42, MonotonicNs: 100 }, "source identity preserved");
        Check(plan!.Qualify(ok, 101) == 17.83m, "verified number");
        Check(plan.Qualify(ok with { Number = 0, MinConfidence = 0.95 }, 101) == 0, "genuine zero on score boundary");
        foreach (var score in new double?[] { null, 0.9499, double.NaN, 1.01 })
            Check(plan.Qualify(ok with { MinConfidence = score }, 101) == null, "score rejected");
        Check(plan.Qualify(ok with { Provider = "unknown" }, 101) == null, "no provider fallback");
        Check(plan.Qualify(ok with { Number = null }, 101) == null, "ambiguous or blank");
        Check(!plan.Fresh(99) && plan.Fresh(1500000099) && !plan.Fresh(1500000100), "monotonic age cutoff");
        Check(plan.Qualify(ok, 1500000100) == null, "late response unknown");
        var demo = CalibrationDraft.Create(catalog, "demo", target);
        demo.SetDetectorEnabled("meter.value", true);
        var synthetic = image with { Crop = LiveCrop.Create("0", "0", "500", "200", 1920, 1080), Pixels = new byte[500 * 200 * 4] };
        demo.SetAnchor("panel.corner", 80, 60, 0, 0, 0);
        Check(NumericPreview.Prepare(synthetic, demo.Preview, "meter.value") == null, "replay profiles never run live");
        return checks;
    }

    private static void SetBytes(this Span<byte> s, byte b, byte g, byte r, byte a) => (s[0], s[1], s[2], s[3]) = (b, g, r, a);
}
