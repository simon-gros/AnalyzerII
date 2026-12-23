using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Replay;
using AnalyzerII.Core.Shell;

/// <summary>
/// P13 fishing: the Rust tracker through the managed ABI wrapper against the recorded session
/// (tests/fixtures/fishing/chat_rows.tsv), chat-line geometry and cast-bar evidence on synthetic
/// crops, and FishingWatch end to end with a colour-keyed fake OCR worker.
/// </summary>
internal static class FishingTests
{
    private const ulong S = 1_000_000_000;

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Fishing: " + description); }
        Recorded(Check);
        Pixels(Check);
        Watch(Check).GetAwaiter().GetResult();
        return count;
    }

    private static void Recorded(Action<bool, string> check)
    {
        var tracker = new FishingTracker();
        var events = new List<FishingEvent>();
        foreach (var row in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fishing", "chat_rows.tsv"))
                     .Where(l => !l.StartsWith('#') && !l.StartsWith("frame", StringComparison.Ordinal)))
        {
            var c = row.Split('\t', 3);
            var lines = c.Length < 3 || c[2].Length == 0 ? [] : c[2].Split(" | ");
            events.AddRange(tracker.Observe(ulong.Parse(c[1]), lines, castSeen: false));
        }
        const string snapper = "Raw Longjaw Mud Snapper", smallfish = "Raw Brilliant Smallfish";
        check(events.Where(e => e.Kind == FishingEventKind.Catch).Select(e => e.Item).SequenceEqual([snapper, smallfish, snapper, snapper, snapper, smallfish])
            && events.Where(e => e.Kind == FishingEventKind.SkillUp).Select(e => e.Level).SequenceEqual(new uint?[] { 2, 3, 4, 5, 6, 7 })
            && events.All(e => e.Kind != FishingEventKind.Loot),
            $"recorded session through the ABI: 6 catches in order, skill-ups 2-7 ({string.Join(", ", events.Select(e => e.Item ?? e.Level?.ToString()))})");
        tracker.Reset();
        check(tracker.Observe(1, ["You receive loot: [Raw Sagefish]"], true).Count == 0, "reset primes again");
        check(tracker.Observe(2, ["You receive loot: [Raw Sagefish]", "You receive loot: [Raw Sagefish]x2"], false) is
            [{ Kind: FishingEventKind.Catch, Item: "Raw Sagefish", Quantity: 2, AtNs: 2 }], "cast evidence carried in the state; quantity parsed");
    }

    // Crop of 400 x 200: chat at (10, 10, 300, 180), cast bar at (320, 90, 60, 20).
    private const int W = 400, H = 200;
    private static readonly FishingCalibration Cal = new(new(10, 10, 300, 180), new(320, 90, 60, 20));

    private static byte[] Canvas() { var px = new byte[W * H * 4]; for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (60, 70, 40, 255); return px; }
    private static void Rect(byte[] px, int x, int y, int w, int h, (byte R, byte G, byte B) c)
    {
        for (var yy = y; yy < y + h; yy++)
            for (var xx = x; xx < x + w; xx++) { var o = (yy * W + xx) * 4; (px[o], px[o + 1], px[o + 2]) = (c.B, c.G, c.R); }
    }
    private static readonly (byte, byte, byte) Green = (0, 176, 0), White = (255, 255, 255), Blue = (80, 80, 255);
    /// A chat line drawn as text-coloured strokes, 20 px tall, starting at row y.
    private static void Line(byte[] px, int y, (byte, byte, byte) colour) { for (var x = 20; x < 200; x += 6) Rect(px, x, y, 3, 20, colour); }

    private static void Pixels(Action<bool, string> check)
    {
        var px = Canvas();
        Line(px, 40, Blue); Line(px, 72, Green); Rect(px, 20, 120, 40, 2, White); // a 2 px stroke is noise, not a line
        Line(px, 150, White);
        var lines = FishingPixels.Lines(px, W, Cal.Chat);
        check(lines.Count == 3 && lines[0] == new PreviewRegion(10, 36, 300, 28) && lines[1].Y == 68 && lines[2].Y == 146,
            $"three lines top to bottom, thin noise ignored ({string.Join("; ", lines)})");
        check(!FishingPixels.CastBar(px, W, Cal.CastBar), "no cast bar on an empty bar area");
        for (var x = 322; x < 380; x += 4) Rect(px, x, 90, 1, 20, Green); // scattered green, not from the edge
        check(!FishingPixels.CastBar(px, W, Cal.CastBar), "scattered green scenery is not a cast bar");
        px = Canvas();
        Rect(px, 320, 90, 30, 20, Green);
        check(FishingPixels.CastBar(px, W, Cal.CastBar), "a half-filled green channel bar is fishing evidence");
        px = Canvas();
        Rect(px, 330, 90, 30, 20, Green);
        check(!FishingPixels.CastBar(px, W, Cal.CastBar), "green that does not start at the bar's left end is not a fill");
    }

    private static WindowStatus Frame(LiveCrop crop, byte[] px, Guid gen, ulong id) =>
        new(true, "fish") { Width = 3840, Height = 2036, Crop = crop, Pixels = px, Identity = new(gen, id), CaptureNs = id * S };

    // Chat crop 300 x 180, cast-bar crop 60 x 20, as separate analysis fields.
    private const int CW = 300, CH = 180, BW = 60, BH = 20;
    private static byte[] Chat(params (int Y, (byte, byte, byte) Colour)[] lines) => ChatPixels(CW, CH, lines);
    internal static readonly (byte, byte, byte) LineBlue = (80, 80, 255), LineGreen = (0, 176, 0);

    /// A chat crop of any size with text-coloured strokes 20 px tall at the given rows.
    internal static byte[] ChatPixels(int CW, int CH, params (int Y, (byte, byte, byte) Colour)[] lines)
    {
        var px = new byte[CW * CH * 4];
        for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (60, 70, 40, 255);
        foreach (var (y, (r, g, b)) in lines)
            for (var x = 10; x < 190; x += 6)
                for (var yy = y; yy < y + 20; yy++)
                    for (var xx = x; xx < x + 3; xx++) { var o = (yy * CW + xx) * 4; (px[o], px[o + 1], px[o + 2]) = (b, g, r); }
        return px;
    }
    private static byte[] Bar(int filled) => BarPixels(BW, BH, filled);

    internal static byte[] BarPixels(int BW, int BH, int filled)
    {
        var px = new byte[BW * BH * 4];
        for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (30, 30, 30, 255);
        for (var y = 0; y < BH; y++) for (var x = 0; x < filled; x++) { var o = (y * BW + x) * 4; (px[o], px[o + 1], px[o + 2]) = (0, 176, 0); }
        return px;
    }

    private static async Task Watch(Action<bool, string> check)
    {
        var cal = new FishingCalibration(new(1010, 1010, CW, CH), new(1320, 1090, BW, BH));
        var exe = Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe");
        var starts = 0;
        Task<OcrPreviewClient> Open(CancellationToken stop) { starts++; return OcrPreviewClient.StartAsync(exe, Path.GetTempPath(), stop, ["--fake-ocr", "fishing"]); }
        check(FishingWatch.Create(cal with { Chat = new(0, 0, 1921, 10) }, 3840, 2036, Open) == null
            && FishingWatch.Create(FishingCalibration.Measured4K, 3840, 2036, Open) is { ChatCrop.Region.Width: 755, CastCrop.Region.Width: 364 },
            "each rectangle must be a valid analysis field; the 4K calibration fits");
        await using var watch = FishingWatch.Create(cal, 3840, 2036, Open)!;
        check(Enumerable.Range(0, 6).Select(_ => watch.NextCrop()).Count(c => c == watch.CastCrop) == 2, "chat two polls of three, cast bar one");
        var (chat, cast) = (watch.ChatCrop, watch.CastCrop);
        var gen = Guid.NewGuid();
        // Frame 1 primes: one old skill-up and one old catch are history.
        check((await watch.ObserveAsync(Frame(chat, Chat((100, Blue), (132, Green)), gen, 1))).Count == 0 && watch.Catches == 0 && starts == 1,
            "visible history is not a catch");
        // A cast bar, then chat scrolled up one line with a new identical catch below.
        await watch.ObserveAsync(Frame(cast, Bar(30), gen, 2));
        var ev = await watch.ObserveAsync(Frame(chat, Chat((68, Blue), (100, Green), (132, Green)), gen, 3));
        check(ev is [{ Kind: FishingEventKind.Catch, Item: "Raw Sagefish", Quantity: 1 }] && watch.Catches == 1 && watch.LastCatchNs == 3 * S && watch.CastFrames == 1,
            $"an identical catch below the old one is new, with cast-bar evidence ({string.Join(", ", ev)})");
        check((await watch.ObserveAsync(Frame(chat, Chat((68, Blue), (100, Green), (132, Green)), gen, 3))).Count == 0 && watch.Frames == 3,
            "a repeated frame is ignored");
        // No cast bar since: a skill-up then a catch next to it is still a catch.
        await watch.ObserveAsync(Frame(cast, Bar(0), gen, 4));
        ev = await watch.ObserveAsync(Frame(chat, Chat((4, Blue), (36, Green), (68, Green), (100, Blue), (132, Green)), gen, 5));
        check(ev.Select(e => e.Kind).SequenceEqual([FishingEventKind.SkillUp, FishingEventKind.Catch]) && watch.SkillLevel == 2
            && watch.Catches == 2 && watch.ByItem is [("Raw Sagefish", 2)] && starts == 1,
            $"skill-up then a catch from the skill-up evidence; one OCR worker ({string.Join(", ", ev)})");
        // A new capture generation re-primes: nothing visible is new.
        check((await watch.ObserveAsync(Frame(chat, Chat((132, Green)), Guid.NewGuid(), 1))).Count == 0 && watch.Catches == 2, "a new capture generation primes again");
    }
}
