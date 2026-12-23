using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Replay;

namespace AnalyzerII.Core.Shell;

/// <summary>Client-relative chat and cast-bar rectangles for one client size and UI scale (docs/FISHING.md).</summary>
public sealed record FishingCalibration(PreviewRegion Chat, PreviewRegion CastBar, int MinLineHeight = 14)
{
    /// Measured 2026-12-23 at 3840 x 2036, 100% UI scale (one authorized recording, full-resolution
    /// pixels): chat lines, and the channel bar's green fill at x 1740-2100, y 1722-1738.
    public static FishingCalibration Measured4K { get; } = new(new(55, 1480, 755, 320), new(1738, 1720, 364, 20));

}

public enum FishingEventKind { Catch, Loot, SkillUp }

/// <summary>One new chat event. Item and Quantity for catches and loot; Level for skill-ups.</summary>
public sealed record FishingEvent(FishingEventKind Kind, ulong AtNs, string? Item, uint Quantity, uint? Level);

/// <summary>
/// P13.02/.03 catch tracking state over the pure Rust step (analyzer_fishing_step). Lines in,
/// new events out; the serialized tracker state lives here between frames. Not thread-safe.
/// </summary>
public sealed class FishingTracker
{
    private JsonNode? state;

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_fishing_step", ExactSpelling = true)]
    private static extern int Step(uint version, byte[] input, nuint length, byte[]? output, nuint capacity, out nuint needed);

    /// <summary>One frame's chat lines, top to bottom. The first call primes. Throws only on an ABI contract failure.</summary>
    public IReadOnlyList<FishingEvent> Observe(ulong atNs, IReadOnlyList<string> lines, bool castSeen)
    {
        var request = new JsonObject
        {
            ["version"] = 1, ["state"] = state?.DeepClone(), ["atNs"] = atNs, ["castSeen"] = castSeen,
            ["lines"] = new JsonArray([.. lines.Select(l => (JsonNode)JsonValue.Create(l)!)])
        };
        var input = Encoding.UTF8.GetBytes(request.ToJsonString());
        var status = Step(ProfileResolver.AbiVersion, input, (nuint)input.Length, null, 0, out var size);
        if (status != -6 || size > 1 << 20) throw new InvalidOperationException($"analyzer_fishing_step size query failed: {status}");
        var output = new byte[(int)size];
        if (Step(ProfileResolver.AbiVersion, input, (nuint)input.Length, output, size, out var written) != 0 || written != size)
            throw new InvalidOperationException("analyzer_fishing_step failed");
        var result = JsonNode.Parse(output)!;
        state = result["state"]!.DeepClone();
        return [.. result["events"]!.AsArray().Select(e => new FishingEvent(
            e!["kind"]!.GetValue<string>() switch { "catch" => FishingEventKind.Catch, "loot" => FishingEventKind.Loot, _ => FishingEventKind.SkillUp },
            e["atNs"]!.GetValue<ulong>(), e["item"]?.GetValue<string>(), e["quantity"]?.GetValue<uint>() ?? 0, e["level"]?.GetValue<uint>()))];
    }

    /// <summary>Reconnect or layout change: the next frame primes again.</summary>
    public void Reset() => state = null;
}

/// <summary>Chat-line geometry and cast-bar evidence from one crop (pure, no OCR).</summary>
public static class FishingPixels
{
    // Calibrated chat colours: loot/create green, item and chat white, skill-up blue, names cyan.
    private static bool Ink(byte b, byte g, byte r) =>
        (g > 150 && r < 90 && b < 90) || (r > 200 && g > 200 && b > 200) || (b > 200 && r < 130 && g < 130) || (b > 180 && g > 150 && r < 120);

    /// <summary>Text lines in the chat rectangle (crop-relative boxes), top to bottom.</summary>
    public static IReadOnlyList<PreviewRegion> Lines(byte[] bgra, int width, PreviewRegion chat, int minHeight = 14)
    {
        var rows = new List<int>();
        for (var y = chat.Y; y < chat.Y + chat.Height; y++)
        {
            var n = 0;
            for (var x = chat.X; x < chat.X + chat.Width; x += 2)
            {
                var o = (y * width + x) * 4;
                if (Ink(bgra[o], bgra[o + 1], bgra[o + 2])) n++;
            }
            if (n > 2) rows.Add(y);
        }
        var lines = new List<(int Top, int Bottom)>();
        foreach (var y in rows)
            if (lines.Count > 0 && y - lines[^1].Bottom <= 3) lines[^1] = (lines[^1].Top, y); else lines.Add((y, y));
        return [.. lines.Where(l => l.Bottom - l.Top >= minHeight).Select(l =>
        {
            var top = Math.Max(chat.Y, l.Top - 4);
            return new PreviewRegion(chat.X, top, chat.Width, Math.Min(chat.Y + chat.Height, l.Bottom + 5) - top);
        })];
    }

    /// <summary>A channel bar is drawn: its middle row is bar green in one unbroken run from the bar's
    /// left end (the fill grows from the left), at least a tenth of the bar long. Scattered green
    /// scenery (grass behind an empty bar area) does not start at the edge and is not a run.</summary>
    public static bool CastBar(byte[] bgra, int width, PreviewRegion bar)
    {
        var y = bar.Y + bar.Height / 2;
        int run = 0, misses = 0;
        for (var x = bar.X; x < bar.X + bar.Width && misses <= 2; x++)
        {
            var o = (y * width + x) * 4;
            byte b = bgra[o], g = bgra[o + 1], r = bgra[o + 2];
            if (g > 110 && b < 60 && g > r + 40) { run = x - bar.X + 1; misses = 0; } // yellow-green gradient, red up to ~155
            else misses++;
        }
        return run * 10 >= bar.Width;
    }
}

/// <summary>
/// Live fishing watch over two analysis crops (each field is at most 1920 px wide): the chat
/// rectangle and the cast bar. Chat gets two polls of three. Each chat line is read by the shared
/// local OCR worker, then the Rust tracker; a cast bar seen since the previous chat frame is
/// fishing evidence for it. Totals are for this watch only. Not thread-safe.
/// </summary>
public sealed class FishingWatch : IAsyncDisposable
{
    public const double MinLineConfidence = 0.9;
    private readonly FishingTracker tracker = new();
    private readonly FishingCalibration calibration;
    private readonly Func<CancellationToken, Task<OcrPreviewClient>> openOcr;
    private OcrPreviewClient? ocr;
    private Guid? generation;
    private ulong lastFrame, polls;
    private bool castSinceChat;
    public LiveCrop ChatCrop { get; }
    public LiveCrop CastCrop { get; }
    public long Frames { get; private set; }
    public long CastFrames { get; private set; }
    public long UnreadLines { get; private set; }
    public ulong? FirstNs { get; private set; }
    public ulong? LastCatchNs { get; private set; }
    public uint? SkillLevel { get; private set; }
    public long Catches { get; private set; }
    public long Units { get; private set; }
    public long OtherLoot { get; private set; }
    /// Units by fish, in order of first catch.
    public IReadOnlyList<(string Item, long Units)> ByItem => [.. byItem.Select(p => (p.Key, p.Value))];
    private readonly Dictionary<string, long> byItem = [];

    /// <summary>Null when either rectangle is not a valid analysis field of this client.</summary>
    public static FishingWatch? Create(FishingCalibration calibration, int clientWidth, int clientHeight,
        Func<CancellationToken, Task<OcrPreviewClient>> openOcr) =>
        LiveCrop.AnalysisField(calibration.Chat, clientWidth, clientHeight) is { } chat
        && LiveCrop.AnalysisField(calibration.CastBar, clientWidth, clientHeight) is { } cast
            ? new(chat, cast, calibration, openOcr) : null;

    private FishingWatch(LiveCrop chat, LiveCrop cast, FishingCalibration calibration, Func<CancellationToken, Task<OcrPreviewClient>> openOcr)
        => (ChatCrop, CastCrop, this.calibration, this.openOcr) = (chat, cast, calibration, openOcr);

    /// <summary>The crop to request next: cast bar, chat, chat. The cast bar comes first so a catch
    /// in the first seconds of a watch already has fishing evidence (live shell test, 2026-12-23).</summary>
    public LiveCrop NextCrop() => polls++ % 3 == 0 ? CastCrop : ChatCrop;

    public async Task<IReadOnlyList<FishingEvent>> ObserveAsync(WindowStatus image, CancellationToken cancel = default)
    {
        if (image is not { Receiving: true, Identity: { } id, Pixels: { } px, Crop: { } c } || (c != ChatCrop && c != CastCrop)
            || id.FrameId == 0 || image.CaptureNs == 0 || px.Length != c.Region.Width * c.Region.Height * 4) return [];
        if (generation != id.Generation) { tracker.Reset(); generation = id.Generation; lastFrame = 0; castSinceChat = false; }
        if (id.FrameId <= lastFrame) return [];
        lastFrame = id.FrameId;
        Frames++;
        FirstNs ??= image.CaptureNs;
        if (c == CastCrop)
        {
            if (FishingPixels.CastBar(px, c.Region.Width, new(0, 0, c.Region.Width, c.Region.Height))) { CastFrames++; castSinceChat = true; }
            return [];
        }
        var width = c.Region.Width;
        var frame = new FramePixels(id.FrameId, image.CaptureNs, width, c.Region.Height, px);
        var texts = new List<string>();
        foreach (var line in FishingPixels.Lines(px, width, new(0, 0, width, c.Region.Height), calibration.MinLineHeight))
        {
            ocr ??= await openOcr(cancel);
            var read = await ocr.ReadAsync(frame, line.X, line.Y, line.Width, line.Height, 1, cancel);
            if (read is { Ok: true, Text: { } t, MinConfidence: >= MinLineConfidence }) texts.Add(t.Trim());
            else { UnreadLines++; texts.Add("<unread>"); }
        }
        var events = tracker.Observe(image.CaptureNs, texts, castSinceChat);
        castSinceChat = false;
        foreach (var e in events)
            switch (e.Kind)
            {
                case FishingEventKind.Catch:
                    Catches++; Units += e.Quantity; LastCatchNs = e.AtNs;
                    byItem[e.Item!] = byItem.GetValueOrDefault(e.Item!) + e.Quantity;
                    break;
                case FishingEventKind.Loot: OtherLoot++; break;
                case FishingEventKind.SkillUp: SkillLevel = e.Level; break;
            }
        return events;
    }

    public async ValueTask DisposeAsync()
    {
        if (ocr is { } client) await client.DisposeAsync();
        ocr = null;
    }
}
