using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Replay;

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
        return checks;
    }

    private static void SetBytes(this Span<byte> s, byte b, byte g, byte r, byte a) => (s[0], s[1], s[2], s[3]) = (b, g, r, a);
}
