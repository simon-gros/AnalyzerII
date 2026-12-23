using System.Runtime.InteropServices;
using System.Text.Json;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Replay;

namespace AnalyzerII.Core.Shell;

/// Layouts match analyzer_hud_reading and analyzer_number_line.
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct HudCell(uint Kind, uint Value, uint CoverageBp);
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct NumberLine(TextBox Line, TextBox Digits, uint DigitCount, uint GlyphHeight);

/// <summary>
/// Unit frames (player and target) from one identified analysis crop, read by one native HUD plan
/// (analyzer_hud_*). Detector ids and state ids are a profile convention: player.health,
/// player.mana (bars), player.combat and target.combat (states combat/idle), target.present
/// (state shown), target.health (bar), target.reaction (hostile/neutral/friendly) and
/// target.dead (state dead). State ids may carry a variant after a dot (hostile.combat). Missing
/// detectors read null. The crop is the bounding box of the
/// detectors, their anchors and the OCR regions player.level, target.level, target.name and
/// player.feedback. Not thread-safe.
/// </summary>
public sealed class HudReader : IDisposable
{
    public static readonly string[] Known =
        ["player.health", "player.mana", "player.combat", "target.present", "target.health", "target.reaction", "target.combat", "target.dead"];
    public static readonly string[] TextRegions = ["player.level", "target.level", "target.name", "player.feedback"];

    private sealed class PlanHandle : SafeHandle
    {
        public PlanHandle() : base(IntPtr.Zero, true) { }
        public override bool IsInvalid => handle == IntPtr.Zero;
        protected override bool ReleaseHandle() => Release(handle) == 0;
    }

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_hud_prepare", ExactSpelling = true)]
    private static extern int Compile(uint version, byte[] request, nuint length, out PlanHandle plan);
    [DllImport("analyzer_ffi", EntryPoint = "analyzer_hud_release", ExactSpelling = true)]
    private static extern int Release(IntPtr plan);
    [DllImport("analyzer_ffi", EntryPoint = "analyzer_hud_read", ExactSpelling = true)]
    private static extern int Read(PlanHandle plan, ulong frame, ulong stamp, byte[] pixels, nuint size,
        [Out] HudCell[] cells, nuint capacity, out nuint count);

    private readonly PlanHandle plan;
    private readonly string[] ids;
    private readonly string[][] states;
    private readonly Dictionary<string, PlacedRegion> regions;
    private Guid? generation;
    private ulong lastFrame;
    public LiveCrop Crop { get; }

    private HudReader(PlanHandle plan, string[] ids, string[][] states, LiveCrop crop, Dictionary<string, PlacedRegion> regions) =>
        (this.plan, this.ids, this.states, Crop, this.regions) = (plan, ids, states, crop, regions);

    public void Dispose() => plan.Dispose();

    /// <summary>A text region (player.level, target.level, target.name, player.feedback) in crop pixels.</summary>
    public PreviewRegion? TextRegion(string id) =>
        regions.TryGetValue(id, out var r) ? new(r.X - Crop.Region.X, r.Y - Crop.Region.Y, r.Width, r.Height) : null;

    /// <summary>Null unless the resolved profile is live, laid out exactly, and has at least one known detector.</summary>
    public static HudReader? Prepare(ProfileResolution resolved)
    {
        if (resolved is not { Ok: true, Layout: { Exact: true } layout, Profile: { } profile }
            || profile.GetProperty("source").GetString() != "live") return null;
        var ids = new List<string>();
        var states = new List<string[]>();
        var used = new List<PlacedRegion>();
        foreach (var d in profile.GetProperty("detectors").EnumerateArray())
        {
            var id = d.GetProperty("id").GetString()!;
            if (!Known.Contains(id) || !d.GetProperty("enabled").GetBoolean()) continue;
            var kind = d.GetProperty("kind").GetString();
            if (kind is not ("colorCoverage" or "colorState")) continue;
            var region = layout.Regions.SingleOrDefault(r => r.Id == d.GetProperty("region").GetString());
            if (region == null) return null;
            ids.Add(id);
            states.Add(kind == "colorState"
                ? [.. d.GetProperty("states").EnumerateArray().Select(s => s.GetProperty("id").GetString()!)]
                : []);
            used.Add(region);
        }
        if (ids.Count == 0) return null;
        var text = layout.Regions.Where(r => TextRegions.Contains(r.Id)).ToDictionary(r => r.Id);
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        void Cover(int x, int y, int w, int h)
        {
            left = Math.Min(left, x); top = Math.Min(top, y);
            right = Math.Max(right, x + w); bottom = Math.Max(bottom, y + h);
        }
        foreach (var r in used.Concat(text.Values))
        {
            Cover(r.X, r.Y, r.Width, r.Height);
            foreach (var a in r.Anchors)
            {
                var anchor = layout.Anchors.SingleOrDefault(p => p.Id == a);
                if (anchor == null) return null;
                Cover(anchor.X, anchor.Y, 1, 1);
            }
        }
        var crop = LiveCrop.AnalysisField(new(left, top, right - left, bottom - top), (int)layout.Target.Width, (int)layout.Target.Height);
        if (crop == null) return null;
        var c = crop.Region;
        var request = JsonSerializer.SerializeToUtf8Bytes(new
        {
            profile = profile.GetRawText(), detectors = ids, target = layout.Target, c.X, c.Y, c.Width, c.Height
        }, JsonSerializerOptions.Web);
        if (Compile(ProfileResolver.AbiVersion, request, (nuint)request.Length, out var plan) != 0)
        {
            plan.Dispose();
            return null;
        }
        return new(plan, [.. ids], [.. states], crop, text);
    }

    /// <summary>One snapshot per new identified frame of this crop; null for repeated, older or foreign frames.</summary>
    public HudSnapshot? Read(WindowStatus image)
    {
        if (plan.IsClosed || image is not { Receiving: true, Identity: { } id, Pixels: { } pixels } || image.Crop != Crop
            || id.Generation == Guid.Empty || image.CaptureNs == 0
            || image.Width != Crop.ClientWidth || image.Height != Crop.ClientHeight
            || pixels.Length != Crop.Region.Width * Crop.Region.Height * 4) return null;
        if (generation != id.Generation) (generation, lastFrame) = (id.Generation, 0);
        if (id.FrameId <= lastFrame) return null;
        lastFrame = id.FrameId;
        var cells = new HudCell[ids.Length];
        if (Read(plan, id.FrameId, image.CaptureNs, pixels, (nuint)pixels.Length, cells, (nuint)cells.Length, out var n) != 0
            || (int)n != ids.Length) return new(id.FrameId, image.CaptureNs);
        ushort? Bar(string key) => Cell(key) is { Kind: 1, Value: <= 10000 } c ? (ushort)c.Value : null;
        string? State(string key, out bool none)
        {
            none = false;
            var i = Array.IndexOf(ids, key);
            if (i < 0) return null;
            if (cells[i].Kind == 4) { none = true; return null; }
            return cells[i].Kind == 3 && cells[i].Value < states[i].Length ? states[i][cells[i].Value] : null;
        }
        HudCell? Cell(string key) => Array.IndexOf(ids, key) is >= 0 and var i ? cells[i] : null;
        bool? Flag(string key, string on, string? off)
        {
            var s = State(key, out var none);
            if (s == on) return true;
            if (s != null && s == off) return false;
            return none && off == null ? false : null;
        }
        var shown = Flag("target.present", "shown", null);
        var dead = shown == true ? Flag("target.dead", "dead", null) : null;
        // A state id's first segment is its meaning: "hostile.combat" is the hostile band under the
        // target's red combat glow.
        var reaction = shown == true ? State("target.reaction", out _)?.Split('.')[0] switch
        {
            "hostile" => TargetReaction.Hostile,
            "neutral" => TargetReaction.Neutral,
            "friendly" => TargetReaction.Friendly,
            _ => (TargetReaction?)null,
        } : null;
        return new(id.FrameId, image.CaptureNs)
        {
            PlayerHealthBp = Bar("player.health"),
            PlayerManaBp = Bar("player.mana"),
            PlayerInCombat = Flag("player.combat", "combat", "idle"),
            TargetShown = shown,
            TargetHealthBp = shown != true ? null : dead == true ? (ushort)0 : Bar("target.health"),
            Reaction = reaction,
            TargetInCombat = shown == true ? Flag("target.combat", "combat", "idle") : null,
            TargetDead = dead,
        };
    }
}

/// <summary>Floating number colour (0xRRGGBB), per-channel tolerance, calibrated normal glyph height
/// in client pixels and the longest on-screen life of one number.</summary>
public sealed record NumberCalibration(HitKind Kind, int Rgb, int Tolerance, int GlyphHeight, ulong MaxLifeNs, int ConfidenceFloorBp = 9500);

/// <summary>Measured at 3840 x 2036, 100% UI scale (docs/COMBAT_HUD.md). Recalibrate for other clients.</summary>
public sealed record HudCalibration(PreviewRegion DealtArea, NumberCalibration[] Dealt, NumberCalibration Taken)
{
    public static readonly HudCalibration Measured4K = new(
        new(960, 80, 1920, 1000),
        [
            // Measured lives are 1.0-1.5 s; equal hits 1.9 s apart at one spot must stay two hits.
            new(HitKind.DealtPhysical, 0xFAFAFA, 50, 56, 1_500_000_000UL),
            new(HitKind.DealtSpell, 0xFCD600, 45, 56, 1_500_000_000UL),
        ],
        new(HitKind.Taken, 0xFAFAFA, 50, 36, 1_200_000_000UL));
}

/// <summary>
/// Floating numbers of one calibration across frames (analyzer_number_lines/advance): a read that
/// disagrees with a track is a new number, unread tracks are reported separately and never count
/// as a value. Not thread-safe.
/// </summary>
internal sealed class NumberTracks(NumberCalibration calibration)
{
    private const int MaxTracks = 8, MaxLines = 16;
    private readonly AwardTrack[] tracks = new AwardTrack[MaxTracks];
    // Tallest read glyph per live track slot (audit 2026-12-22 #6): two hits first seen on one frame
    // keep separate heights, and state never outgrows the fixed track array.
    private readonly uint[] tallest = new uint[MaxTracks];
    private readonly ulong[] owner = new ulong[MaxTracks];
    internal int RetainedHeights => tallest.Count(h => h != 0);
    public NumberCalibration Calibration => calibration;
    public long Unread { get; private set; }

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_number_lines", ExactSpelling = true)]
    private static extern int Lines(uint version, ref byte pixels, nuint len, uint width, uint height, uint stride,
        uint rgb, uint tolerance, uint glyph, [Out] NumberLine[] lines, nuint capacity, out nuint count);
    [DllImport("analyzer_ffi", EntryPoint = "analyzer_number_advance", ExactSpelling = true)]
    private static extern int Advance(uint version, [In, Out] AwardTrack[] tracks, ulong frame, ulong now,
        [In] AwardSighting[] sightings, nuint count, uint glyph, ulong maxLife, uint confirm,
        [Out] AwardEvent[] events, nuint capacity, out nuint written);
    [DllImport("analyzer_ffi", EntryPoint = "analyzer_award_finish", ExactSpelling = true)]
    private static extern int Finish(uint version, [In, Out] AwardTrack[] tracks, [Out] AwardEvent[] events, nuint capacity, out nuint written);

    /// <summary>Numbers inside a sub-rectangle of a packed BGRA crop; boxes in sub-rectangle pixels.
    /// Null when the colour matched too much to analyse (the frame proves nothing).</summary>
    public NumberLine[]? Find(byte[] pixels, int cropWidth, PreviewRegion area)
    {
        var lines = new NumberLine[MaxLines];
        var offset = (area.Y * cropWidth + area.X) * 4;
        var status = Lines(ProfileResolver.AbiVersion, ref pixels[offset], (nuint)(pixels.Length - offset),
            (uint)area.Width, (uint)area.Height, (uint)cropWidth * 4, (uint)calibration.Rgb, (uint)calibration.Tolerance,
            (uint)calibration.GlyphHeight, lines, MaxLines, out var found);
        return status == 0 ? lines[..(int)found] : null;
    }

    /// <summary>Advance by one analysed frame. Sighting boxes must use one coordinate space per instance.</summary>
    public List<Hit> Step(ulong frame, ulong ns, IReadOnlyList<(NumberLine Line, uint? Value)> seen)
    {
        var sightings = seen.Select(s => new AwardSighting(s.Line.Line, s.Value ?? 0, s.Value == null ? 0u : 1u)).ToArray();
        var events = new AwardEvent[MaxTracks + sightings.Length];
        var emittedBefore = tracks.Select(t => t.Emitted != 0 ? t.FirstFrame : 0UL).ToArray();
        if (Advance(ProfileResolver.AbiVersion, tracks, frame, ns, sightings, (nuint)sightings.Length, (uint)calibration.GlyphHeight,
                calibration.MaxLifeNs, 1, events, (nuint)events.Length, out var written) != 0) return [];
        // A slot that ended or holds a new track releases its height.
        for (var i = 0; i < MaxTracks; i++)
            if (tracks[i].FirstFrame != owner[i])
                (tallest[i], owner[i]) = (0, tracks[i].FirstFrame);
        // Each sighting's slot now ends at this frame at its position. Readable confirmations are
        // emitted in sighting order. Unread candidates (sparkles) never make a track critical.
        var confirmed = new List<int>();
        foreach (var (line, value) in seen)
        {
            var slot = Array.FindIndex(tracks, t => t.FirstFrame != 0 && t.LastFrame == frame && t.X == line.Line.X && t.Y == line.Line.Y);
            if (slot < 0) continue;
            if (value != null) tallest[slot] = Math.Max(tallest[slot], line.GlyphHeight);
            // A slot can expire and take a new track on one frame: compare the track, not the index.
            if (tracks[slot].Emitted != 0 && emittedBefore[slot] != tracks[slot].FirstFrame && !confirmed.Contains(slot)) confirmed.Add(slot);
        }
        return Emit(events.AsSpan(0, (int)written), confirmed);
    }

    public List<Hit> End()
    {
        var events = new AwardEvent[MaxTracks];
        Array.Clear(tallest);
        Array.Clear(owner);
        return Finish(ProfileResolver.AbiVersion, tracks, events, MaxTracks, out var written) == 0 ? Emit(events.AsSpan(0, (int)written), []) : [];
    }

    private List<Hit> Emit(ReadOnlySpan<AwardEvent> events, List<int> confirmed)
    {
        var hits = new List<Hit>();
        var next = 0;
        foreach (var e in events)
        {
            if (e.Readable == 0) { Unread++; UnreadAt.Add(e.FirstNs); continue; }
            var glyph = next < confirmed.Count ? tallest[confirmed[next++]] : 0;
            hits.Add(new(calibration.Kind, e.FirstFrame, e.FirstNs, e.Value, glyph * 10 >= calibration.GlyphHeight * 13));
        }
        return hits;
    }

    /// <summary>First-seen times of unread numbers since the caller last cleared this list.</summary>
    public List<ulong> UnreadAt { get; } = [];
}

/// <summary>
/// Live combat HUD: rotates analysis crops (unit frames and the floating-text areas), reads the unit
/// frames natively, levels and the target name by OCR when they may have changed, damage numbers by
/// OCR only around fights, and feeds a <see cref="CombatTracker"/>. The primary area reads hits and XP;
/// an optional second award field reads XP only, never action-bar numbers as damage.
/// Not thread-safe: call ObserveAsync sequentially.
/// </summary>
public sealed class HudWatch : IAsyncDisposable
{
    /// <summary>Most digit reads per frame; more candidates than this are mostly scenery.</summary>
    public const int MaxReadsPerFrame = 6;
    /// <summary>Re-read the player level at most this often outside level-relevant moments.</summary>
    public const ulong LevelRefreshNs = 30_000_000_000UL;
    /// <summary>Retry interval until the player level has been read once.</summary>
    public const ulong LevelRetryNs = 2_000_000_000UL;

    private readonly HudReader reader;
    private readonly HudCalibration calibration;
    private readonly Func<CancellationToken, Task<OcrPreviewClient>> openOcr;
    private readonly AwardWatch? award;
    private readonly NumberTracks[] dealt;
    private readonly NumberTracks taken;
    private OcrPreviewClient? ocr;
    private Guid? generation;
    private ulong lastCentreFrame, lastLevelNs;
    private ulong? combatEndNs;
    private long polls;
    private ulong lastUnitNs;
    private bool? lastShown;
    private TargetReaction? lastReaction;

    public CombatTracker Tracker { get; }
    public LiveCrop UnitCrop => reader.Crop;
    public IReadOnlyList<LiveCrop> TextCrops { get; }
    public LiveCrop TextCrop => TextCrops[0];
    public long Snapshots { get; private set; }
    public long TextFrames { get; private set; }
    public long DigitReads { get; private set; }
    public long SkippedCandidates { get; private set; }
    public string? TargetName { get; private set; }
    private bool lastTargetAlive;
    public int? TargetLevel { get; private set; }

    public HudWatch(HudReader reader, HudCalibration calibration, Func<CancellationToken, Task<OcrPreviewClient>> openOcr,
        AwardWatch? award = null, CombatTracker? tracker = null)
    {
        (this.reader, this.calibration, this.openOcr, this.award) = (reader, calibration, openOcr, award);
        Tracker = tracker ?? new();
        TextCrops = award?.Crops ?? Array.AsReadOnly(new[] { LiveCrop.AnalysisField(calibration.DealtArea,
            reader.Crop.ClientWidth, reader.Crop.ClientHeight) ?? throw new ArgumentException("Invalid damage field.", nameof(calibration)) });
        if (TextCrop.Region != calibration.DealtArea || TextCrop.ClientWidth != reader.Crop.ClientWidth
            || TextCrop.ClientHeight != reader.Crop.ClientHeight)
            throw new ArgumentException("The first award field must match the client's damage field.", nameof(award));
        dealt = [.. calibration.Dealt.Select(c => new NumberTracks(c))];
        taken = new(calibration.Taken);
    }

    /// <summary>The crop to request next. Outside fights unit frames and floating text alternate;
    /// during a fight and its grace period floating text gets two polls of every three, because
    /// numbers live about 1-1.5 s while unit-frame state changes slowly.</summary>
    public LiveCrop NextCrop()
    {
        var turn = polls++;
        if (NearFight(lastUnitNs))
            return turn % 3 == 0 ? reader.Crop : TextCrops[(int)((turn % 3 - 1) % TextCrops.Count)];
        return turn % 2 == 0 ? reader.Crop : TextCrops[(int)(turn / 2 % TextCrops.Count)];
    }

    public async Task<IReadOnlyList<CombatEvent>> ObserveAsync(WindowStatus image, CancellationToken cancel = default)
    {
        var events = new List<CombatEvent>();
        if (image is not { Receiving: true, Identity: { } id, Crop: { } field, Pixels: { } data }
            || (field != reader.Crop && !TextCrops.Contains(field)) || id.Generation == Guid.Empty || id.FrameId == 0
            || image.CaptureNs == 0 || image.Width != field.ClientWidth || image.Height != field.ClientHeight
            || data.Length != field.Region.Width * field.Region.Height * 4) return events;
        if (generation != id.Generation)
        {
            // A new capture helper: floating numbers from the old one cannot continue.
            if (generation != null) events.AddRange(EndNumbers());
            generation = id.Generation;
            lastCentreFrame = 0;
        }
        if (image.Crop == reader.Crop) await UnitAsync(image, events, cancel);
        else await FloatingAsync(image, field, events, cancel);
        return events;
    }

    private async Task UnitAsync(WindowStatus image, List<CombatEvent> events, CancellationToken cancel)
    {
        if (reader.Read(image) is not { } s) return;
        Snapshots++;
        lastUnitNs = s.CaptureNs;
        var wasInFight = Tracker.InFight;
        var frame = new FramePixels(s.FrameId, s.CaptureNs, reader.Crop.Region.Width, reader.Crop.Region.Height, image.Pixels!);
        // A Dead frame right after a live selection: one name read separates a kill from a swap to
        // another, already dead unit of the same reaction (audit 2026-12-22 #2).
        if (s.TargetDead == true && lastTargetAlive && TargetName != null
            && CleanName(await TextAsync(frame, "target.name", 2, cancel)) is { } deadName && deadName != TargetName)
        {
            Tracker.TargetChanged();
            TargetName = deadName;
        }
        if (s.TargetShown == true) lastTargetAlive = s.TargetDead == false;
        events.AddRange(Tracker.Observe(s));
        if (wasInFight && !Tracker.InFight) combatEndNs = s.CaptureNs;
        // Target name and level: when a target appears or changes reaction, and at fight start.
        var targetChanged = s.TargetShown == true && (lastShown != true || s.Reaction != lastReaction);
        if (s.TargetShown != null) (lastShown, lastReaction) = (s.TargetShown, s.Reaction);
        if (targetChanged || events.OfType<FightStarted>().Any())
        {
            TargetName = CleanName(await TextAsync(frame, "target.name", 2, cancel));
            TargetLevel = await NumberAsync(frame, "target.level", 3, cancel);
            Tracker.ObserveTarget(TargetName, TargetLevel);
            // Publish the start with what was just read about the target.
            var start = events.FindIndex(e => e is FightStarted);
            if (start >= 0 && Tracker.CurrentTarget is { } target)
                events[start] = (FightStarted)events[start] with { Target = target };
        }
        else if (s.TargetShown == false) (TargetName, TargetLevel) = (null, null);
        // Player level: until the first reading every 2 s, then after each fight or kill (a kill can
        // level up) and periodically.
        if (s.PlayerHealthBp != null && (lastLevelNs == 0 || events.OfType<FightEnded>().Any() || events.OfType<TargetKilled>().Any()
            || s.CaptureNs - lastLevelNs >= (Tracker.PlayerLevel == null ? LevelRetryNs : LevelRefreshNs)))
        {
            lastLevelNs = s.CaptureNs;
            if (await NumberAsync(frame, "player.level", 3, cancel) is { } level) events.AddRange(Tracker.ObserveLevel(s.CaptureNs, level));
        }
        // Damage taken: the portrait number, only around fights.
        if (NearFight(s.CaptureNs) && reader.TextRegion("player.feedback") is { } area)
            Hits(taken, await ReadNumbersAsync(taken, frame, area, cancel), s.FrameId, s.CaptureNs, events);
        else Hits(taken, [], s.FrameId, s.CaptureNs, events);
    }

    private async Task FloatingAsync(WindowStatus image, LiveCrop crop, List<CombatEvent> events, CancellationToken cancel)
    {
        if (image is not { Receiving: true, Identity: { } id, Pixels: { } pixels } || id.FrameId <= lastCentreFrame
            || pixels.Length != crop.Region.Width * crop.Region.Height * 4) return;
        lastCentreFrame = id.FrameId;
        TextFrames++;
        if (award != null)
            foreach (var xp in await award.ObserveAsync(image, cancel))
            {
                events.Add(new AwardRead(xp.FirstNs, xp.Sequence, xp.Value));
                if (xp.Value is { } v) events.AddRange(Tracker.ObserveXp(xp.FirstNs, v));
            }
        if (crop != TextCrop) return; // Secondary field is for awards only.
        var frame = new FramePixels(id.FrameId, image.CaptureNs, TextCrop.Region.Width, TextCrop.Region.Height, pixels);
        var whole = new PreviewRegion(0, 0, TextCrop.Region.Width, TextCrop.Region.Height);
        var active = NearFight(image.CaptureNs);
        foreach (var tracks in dealt)
            Hits(tracks, active ? await ReadNumbersAsync(tracks, frame, whole, cancel) : [], id.FrameId, image.CaptureNs, events);
    }

    // Floating numbers are only read during a fight and while its last texts are still rising.
    private bool NearFight(ulong ns) =>
        Tracker.InFight || (combatEndNs is { } end && ns >= end && ns - end < CombatTracker.DefaultGraceNs);

    private void Hits(NumberTracks tracks, List<(NumberLine, uint?)> seen, ulong frame, ulong ns, List<CombatEvent> events)
    {
        foreach (var hit in tracks.Step(frame, ns, seen)) events.AddRange(Tracker.Observe(hit));
        foreach (var at in tracks.UnreadAt) Tracker.ObserveUnread(at);
        tracks.UnreadAt.Clear();
    }

    private async Task<List<(NumberLine, uint?)>> ReadNumbersAsync(NumberTracks tracks, FramePixels frame, PreviewRegion area, CancellationToken cancel)
    {
        var found = tracks.Find(frame.Bgra, frame.Width, area);
        if (found == null) return [];
        var seen = new List<(NumberLine, uint?)>(found.Length);
        var reads = 0;
        foreach (var line in found)
        {
            uint? value = null;
            if (reads < MaxReadsPerFrame)
            {
                reads++;
                var d = line.Digits;
                var scale = line.GlyphHeight < 48 ? 3 : 1;
                var read = await ReadAsync(frame, area.X + (int)d.X, area.Y + (int)d.Y, (int)d.Width, (int)d.Height, scale, cancel);
                DigitReads++;
                if (read is { Ok: true, Number: decimal n, MinConfidence: double c } && c * 10000 >= tracks.Calibration.ConfidenceFloorBp
                    && n == decimal.Truncate(n) && n is >= 1 and <= 9_999_999) value = (uint)n;
            }
            else SkippedCandidates++;
            // Boxes in crop pixels so one track's positions are comparable across frames.
            var shifted = line with { Line = line.Line with { X = line.Line.X + (uint)area.X, Y = line.Line.Y + (uint)area.Y } };
            seen.Add((shifted, value));
        }
        return seen;
    }

    /// <summary>A level badge as a whole number 1-1000. The badge box touches the portrait ring; when the
    /// full box does not read as a clean number, one retry 4 px inside it (live 2026-12-23: level 9 read
    /// as "r 9" on the full box for a whole session, and as 9 at confidence 1.00 inside it).</summary>
    private async Task<int?> NumberAsync(FramePixels frame, string region, int scale, CancellationToken cancel)
    {
        if (reader.TextRegion(region) is not { } r) return null;
        static int? Whole(OcrPreviewResult? read) => read is { Ok: true, Number: decimal n, MinConfidence: >= 0.9 }
            && n == decimal.Truncate(n) && n is >= 1 and <= 1000 ? (int)n : null;
        if (Whole(await ReadAsync(frame, r.X, r.Y, r.Width, r.Height, scale, cancel)) is int full) return full;
        const int inset = 4;
        return r.Width > 3 * inset && r.Height > 3 * inset
            ? Whole(await ReadAsync(frame, r.X + inset, r.Y + inset, r.Width - 2 * inset, r.Height - 2 * inset, scale, cancel))
            : null;
    }

    /// <summary>A unit name as read, or null when the read cannot be a name. Live 2026-12-23: a boss
    /// read as "/ulgara the Insatiable" stuck to its fight, because a fight keeps its first name.
    /// Unknown is better than wrong: the first character must be a letter or digit, and the rest
    /// letters, digits, single spaces, hyphens or apostrophes.</summary>
    internal static string? CleanName(string? text)
    {
        var name = text?.Trim();
        if (name is not { Length: >= 2 and <= 64 } || !char.IsLetterOrDigit(name[0]) || name.Contains("  ", StringComparison.Ordinal)) return null;
        foreach (var c in name)
            if (!(char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'' or '’')) return null;
        return name;
    }

    private async Task<string?> TextAsync(FramePixels frame, string region, int scale, CancellationToken cancel) =>
        reader.TextRegion(region) is { } r && await ReadAsync(frame, r.X, r.Y, r.Width, r.Height, scale, cancel) is
        { Ok: true, Text: { } text, MinConfidence: >= 0.8 } ? text.Trim() : null;

    private async Task<OcrPreviewResult?> ReadAsync(FramePixels frame, int x, int y, int w, int h, int scale, CancellationToken cancel)
    {
        if (award != null)
            return await (await award.ServiceAsync(cancel)).ReadAsync(frame, x, y, w, h, scale, cancel);
        ocr ??= await openOcr(cancel);
        try { return await ocr.ReadAsync(frame, x, y, w, h, scale, cancel); }
        catch (OcrPreviewException) { ocr = null; return null; }
    }

    private List<CombatEvent> EndNumbers()
    {
        var events = new List<CombatEvent>();
        foreach (var tracks in dealt.Append(taken))
        {
            foreach (var hit in tracks.End()) events.AddRange(Tracker.Observe(hit));
            foreach (var at in tracks.UnreadAt) Tracker.ObserveUnread(at);
            tracks.UnreadAt.Clear();
        }
        return events;
    }

    /// <summary>Stop: end every floating number, every unconfirmed award (unread, never zero) and
    /// the open fight (stopped, partial), and settle pending fights. Call once per watch.</summary>
    public IReadOnlyList<CombatEvent> End()
    {
        var events = EndNumbers();
        if (award != null)
            foreach (var xp in award.End())
                events.Add(new AwardRead(xp.FirstNs, xp.Sequence, xp.Value));
        events.AddRange(Tracker.Finish());
        return events;
    }

    public async ValueTask DisposeAsync()
    {
        reader.Dispose();
        if (ocr is { } client) await client.DisposeAsync();
        ocr = null;
    }
}
