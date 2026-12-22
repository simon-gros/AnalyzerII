using System.Runtime.InteropServices;
using AnalyzerII.Core.Ledger;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Replay;

namespace AnalyzerII.Core.Shell;

/// Calibrated floating award text: colour (0xRRGGBB), per-channel tolerance and digit glyph height
/// in client pixels. ConfidenceFloorBp gates each digit reading, as for numeric fields.
public sealed record AwardCalibration(int Rgb, int Tolerance, int GlyphHeight, int ConfidenceFloorBp = 9500);

/// One floating award, counted once. Value null: on screen but never read consistently (unknown, not zero).
/// Sequence: this watch's ledger identity for a readable award (0 when unread); first frame and time are evidence only.
public sealed record AwardSeen(ulong FirstFrame, ulong FirstNs, uint? Value)
{
    public ulong Sequence { get; init; }
}

/// Diagnostic: one line in the last analysed frame, crop pixels. Value null when unread or partial.
public sealed record AwardSighted(int X, int Y, bool Complete, uint? Value);

/// Layouts match analyzer_text_box, analyzer_award_line, analyzer_award_track, analyzer_award_sighting, analyzer_award_event.
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct TextBox(uint X, uint Y, uint Width, uint Height);
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct AwardLine(TextBox Line, TextBox Digits, uint DigitCount, uint Complete);
[StructLayout(LayoutKind.Sequential)]
internal struct AwardTrack
{
    public ulong FirstFrame, FirstNs, LastFrame, LastNs;
    public uint X, Y, Value, Agree, Conflicts, Emitted;
}
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct AwardSighting(TextBox Line, uint Value, uint HasValue);
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct AwardEvent(ulong FirstFrame, ulong FirstNs, uint Value, uint Readable);

/// <summary>
/// P32.01/.02 floating XP awards from one or more identified analysis crops of one client. Tracks
/// use client coordinates, so a text that drifts from one crop into another stays one award. Lines and identity across frames
/// are pure Rust (analyzer_award_*); digits are read by the persistent local OCR worker; each
/// readable award is one ledger gain in exact XP under this watch's source, identified by a sequence
/// assigned once at confirmation (several awards can share a first frame, and an earlier sighting can
/// confirm later). Not thread-safe: call ObserveAsync sequentially.
/// </summary>
public sealed class AwardWatch(IReadOnlyList<LiveCrop> crops, AwardCalibration calibration, ObservedLedger ledger,
    Func<CancellationToken, Task<OcrPreviewClient>> openOcr, ulong maxLifeNs = AwardWatch.DefaultMaxLifeNs,
    uint confirmReads = 2) : IAsyncDisposable
{
    public AwardWatch(LiveCrop crop, AwardCalibration calibration, ObservedLedger ledger,
        Func<CancellationToken, Task<OcrPreviewClient>> openOcr, ulong maxLifeNs = DefaultMaxLifeNs, uint confirmReads = 2)
        : this([crop], calibration, ledger, openOcr, maxLifeNs, confirmReads) { }

    /// Measured life of `XP: n` is about 4 s at 2 Hz; 5 s keeps an occluded text one award.
    public const ulong DefaultMaxLifeNs = 5_000_000_000UL;
    private const int MaxTracks = 8, MaxLines = 16;
    private readonly AwardTrack[] tracks = new AwardTrack[MaxTracks];
    private readonly ulong source = ledger.NewSource();
    private Guid? generation;
    private ulong lastFrame, sequence;
    private OcrPreviewClient? ocr;
    public LiveCrop Crop => Crops[0];
    public IReadOnlyList<LiveCrop> Crops { get; } = Snapshot(crops);

    private static IReadOnlyList<LiveCrop> Snapshot(IReadOnlyList<LiveCrop> crops)
    {
        if (crops.Count is < 1 or > 2) throw new ArgumentException("Expected one or two award regions.", nameof(crops));
        var copy = crops.ToArray();
        if (copy.Length == 2 && (copy[0].Region == copy[1].Region || copy.Any(c => !c.AnalysisOnly || c.IsBarStrip
            || c.ClientWidth != copy[0].ClientWidth || c.ClientHeight != copy[0].ClientHeight)))
            throw new ArgumentException("Use distinct analysis fields from one client.", nameof(crops));
        return Array.AsReadOnly(copy);
    }
    // A combined HUD watch borrows this single serialized service; only the award watch owns it.
    internal async Task<OcrPreviewClient> ServiceAsync(CancellationToken cancel) => ocr ??= await openOcr(cancel);
    public ulong Source => source;
    public long Readable { get; private set; }
    public long Unreadable { get; private set; }
    public long Analyzed { get; private set; }
    public long DigitReads { get; private set; }
    public long Rejected { get; private set; }
    /// Lines in the last analysed frame (diagnostics; no pixels).
    public IReadOnlyList<AwardSighted> LastSightings { get; private set; } = [];
    public long TotalXp => ledger.Summary(LedgerSignal.XpAwardPoints, source).Total;

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_award_lines", ExactSpelling = true)]
    private static extern int Lines(uint version, byte[] pixels, nuint len, uint width, uint height, uint stride,
        uint rgb, uint tolerance, uint glyph, [Out] AwardLine[] lines, nuint capacity, out nuint count);

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_award_advance", ExactSpelling = true)]
    private static extern int Advance(uint version, [In, Out] AwardTrack[] tracks, ulong frame, ulong now,
        [In] AwardSighting[] sightings, nuint count, uint glyph, ulong maxLife, uint confirm,
        [Out] AwardEvent[] events, nuint capacity, out nuint written);

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_award_finish", ExactSpelling = true)]
    private static extern int Finish(uint version, [In, Out] AwardTrack[] tracks, [Out] AwardEvent[] events, nuint capacity, out nuint written);

    /// <summary>
    /// Analyse one identified frame of this crop. Frames from another helper generation end all
    /// tracks first; repeated or older frames are ignored. Returns awards completed by this frame.
    /// </summary>
    public async Task<IReadOnlyList<AwardSeen>> ObserveAsync(WindowStatus image, CancellationToken cancel = default)
    {
        if (image is not { Receiving: true, Identity: { } id, Pixels: { } pixels, Crop: { } crop } || !Crops.Contains(crop)
            || image.Width != crop.ClientWidth || image.Height != crop.ClientHeight || id.FrameId == 0
            || id.Generation == Guid.Empty || image.CaptureNs == 0
            || pixels.Length != crop.Region.Width * crop.Region.Height * 4) return [];
        var done = new List<AwardSeen>();
        if (generation != id.Generation)
        {
            done.AddRange(End());
            generation = id.Generation;
            lastFrame = 0;
        }
        if (id.FrameId <= lastFrame) return done;
        lastFrame = id.FrameId;
        Analyzed++;
        var (w, h) = (crop.Region.Width, crop.Region.Height);
        var lines = new AwardLine[MaxLines];
        var status = Lines(ProfileResolver.AbiVersion, pixels, (nuint)pixels.Length, (uint)w, (uint)h, (uint)w * 4,
            (uint)calibration.Rgb, (uint)calibration.Tolerance, (uint)calibration.GlyphHeight, lines, MaxLines, out var found);
        if (status != 0)
        {
            // Too many matching blobs: this frame proves nothing; keep tracks ageing.
            Rejected++;
            found = 0;
        }
        var sightings = new AwardSighting[(int)found];
        for (var i = 0; i < (int)found; i++)
        {
            var line = lines[i];
            uint? value = null;
            if (line.Complete == 1)
            {
                var service = await ServiceAsync(cancel);
                var frame = new FramePixels(id.FrameId, image.CaptureNs, w, h, pixels);
                var d = line.Digits;
                var read = await service.ReadAsync(frame, (int)d.X, (int)d.Y, (int)d.Width, (int)d.Height, cancel: cancel);
                DigitReads++;
                if (read is { Ok: true, Number: decimal n, MinConfidence: double c } && c * 10000 >= calibration.ConfidenceFloorBp
                    && n == decimal.Truncate(n) && n is >= 1 and <= 9_999_999) value = (uint)n;
            }
            sightings[i] = new(line.Line, value ?? 0, value == null ? 0u : 1u);
        }
        LastSightings = [.. sightings.Select((s, i) => new AwardSighted((int)s.Line.X, (int)s.Line.Y, lines[i].Complete == 1, s.HasValue == 1 ? s.Value : null))];
        // Track in client coordinates: one text seen through several crops is one award.
        for (var i = 0; i < sightings.Length; i++)
            sightings[i] = sightings[i] with { Line = sightings[i].Line with { X = sightings[i].Line.X + (uint)crop.Region.X, Y = sightings[i].Line.Y + (uint)crop.Region.Y } };
        var events = new AwardEvent[MaxTracks + sightings.Length];
        status = Advance(ProfileResolver.AbiVersion, tracks, id.FrameId, image.CaptureNs, sightings, (nuint)sightings.Length,
            (uint)calibration.GlyphHeight, maxLifeNs, confirmReads, events, (nuint)events.Length, out var written);
        if (status != 0)
        {
            Rejected++;
            return done;
        }
        done.AddRange(Record(events.AsSpan(0, (int)written)));
        return done;
    }

    /// <summary>End every track (watch stopped, paused or continuity lost).</summary>
    public IReadOnlyList<AwardSeen> End()
    {
        var events = new AwardEvent[MaxTracks];
        var status = Finish(ProfileResolver.AbiVersion, tracks, events, MaxTracks, out var written);
        return status == 0 ? Record(events.AsSpan(0, (int)written)) : [];
    }

    internal List<AwardSeen> Record(ReadOnlySpan<AwardEvent> events)
    {
        var seen = new List<AwardSeen>(events.Length);
        foreach (var e in events)
        {
            if (e.Readable == 1)
            {
                // A full ledger refuses the gain; the award still shows but totals say incomplete.
                var id = ++sequence;
                ledger.Append(new(source, id, e.FirstNs, e.Value, LedgerSignal.XpAwardPoints, LedgerKind.Gain));
                Readable++;
                seen.Add(new(e.FirstFrame, e.FirstNs, e.Value) { Sequence = id });
            }
            else
            {
                Unreadable++;
                seen.Add(new(e.FirstFrame, e.FirstNs, null));
            }
        }
        return seen;
    }

    public async ValueTask DisposeAsync()
    {
        if (ocr is { } client) await client.DisposeAsync();
        ocr = null;
    }
}
