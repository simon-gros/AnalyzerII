using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using AnalyzerII.Core.Ledger;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Reference;

namespace AnalyzerII.Core.Shell;

/// Measured geometric fill, never an absolute value or a confirmed gameplay event.
public sealed record BarObservation(string Detector, CaptureIdentity Source, ulong CaptureNs, ushort BasisPoints, bool? Rested = null);

/// Evidence for a geometric rise, not an XP award. Keep the four source identities and times, not pixels.
public sealed record XpBarRise(BarObservation Baseline, BarObservation Before, BarObservation After, BarObservation Confirmed);

/// Basis points of the current level per active hour and seconds to a full bar. Null is unavailable, never zero.
/// Checking: a lower reading is waiting for confirmation, so no pace is published.
public sealed record BarPace(double? BasisPointsPerHour, double? EtaSeconds, ulong ActiveNs, bool Checking = false);

/// P16.03 recent pace in basis points of the current level per hour over one trailing window.
/// Active: per covered hour. Elapsed: per wall-clock hour, gaps included. Null rates are unavailable.
public sealed record RollingPace(double? ActivePerHour, double? ElapsedPerHour, ulong CoveredNs, ulong WindowNs, bool Checking = false);

/// Layouts match analyzer_covered_span, analyzer_timed_gain and analyzer_rolling_rate_result.
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CoveredSpan(ulong StartNs, ulong EndNs);
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct TimedGain(ulong AtNs, ulong Amount);
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct RollingRateResult(double ActivePerHour, double ElapsedPerHour, ulong Gained, ulong CoveredNs, ulong ElapsedNs);

/// Per-watch progress pace. Time counts only between consecutive fresh samples of one XP mode;
/// gains count only from confirmed rises, recorded in the shared session ledger under this watch's
/// source. A break records a coverage gap. A lower reading alone is not a level change: it stays
/// pending (pace suspended) until DropConfirmSamples consistent lower readings confirm a rollover,
/// then a baseline is recorded. A return to the trusted level cancels it. Gains count only above the
/// highest confirmed position since the baseline, so a rebound after bad frames never adds.
public sealed class BarPaceTracker(ulong lifetimeNs, ulong warmupNs = BarPaceTracker.DefaultWarmupNs,
    ObservedLedger? ledger = null, ulong source = 0)
{
    private readonly (ObservedLedger Ledger, ulong Source) scope = Scope(ledger, source);
    public ObservedLedger Ledger => scope.Ledger;
    public ulong Source => scope.Source;

    private static (ObservedLedger, ulong) Scope(ObservedLedger? shared, ulong source)
    {
        var target = shared ?? new ObservedLedger(1024);
        return (target, source != 0 ? source : target.NewSource());
    }
    /// Not the P16.03 ten-second default: bar progress arrives in discrete steps (quest turn-ins, kills),
    /// and live testing showed one step over 17 s extrapolating to ~1000% / h. Five active minutes.
    public const ulong DefaultWarmupNs = 300_000_000_000UL;
    /// Consecutive non-decreasing readings below the trusted level needed to accept a rollover.
    public const int DropConfirmSamples = 3;
    /// Confirmed bar restarts (level-up or reset) in this watch.
    public int Rollovers { get; private set; }
    /// The trusted position before and the first reading after the latest confirmed restart.
    public (BarObservation Before, BarObservation After)? LastRollover { get; private set; }
    /// P16.03 reference defaults: 60 s window, 10 s of covered time before a recent pace exists.
    public const ulong DefaultRollingWindowNs = 60_000_000_000UL, RollingWarmupNs = 10_000_000_000UL;
    /// Longest selectable window (the 15-minute chart span). Older coverage and gains are dropped.
    public const ulong MaxRollingWindowNs = 900_000_000_000UL;
    // Working window only: totals stay in the ledger. Gains are those this watch appended there.
    private readonly List<CoveredSpan> spans = [];
    private readonly List<TimedGain> gains = [];
    private ulong scopeStartNs;
    // last: continuity for active time (cleared by breaks). trusted: last accepted level, kept across
    // breaks so a rollover during unknown frames is still detected. high: highest credited position.
    private BarObservation? last, trusted;
    private ushort high;
    private ulong active;
    private (BarObservation First, BarObservation Latest, int Count, ulong ActiveAtStart)? drop;
    private readonly List<XpBarRise> held = [];

    public void Break()
    {
        if (last is { } prev) Record(prev, LedgerKind.Gap, 0);
        last = null;
    }

    private bool Record(BarObservation at, LedgerKind kind, long amount) =>
        scope.Ledger.Append(new(scope.Source, at.Source.FrameId, at.CaptureNs, amount, LedgerSignal.XpBarBasisPoints, kind));

    public void Observe(BarObservation sample)
    {
        if (sample.Rested == null) { Break(); return; }
        if (last is { } prev)
        {
            if (prev.Rested == sample.Rested && sample.CaptureNs > prev.CaptureNs
                && sample.CaptureNs - prev.CaptureNs < lifetimeNs)
            {
                active += sample.CaptureNs - prev.CaptureNs;
                Cover(prev.CaptureNs, sample.CaptureNs);
            }
            else Record(prev, LedgerKind.Gap, 0);
        }
        last = sample;
        if (trusted is not { } level) { trusted = sample; high = sample.BasisPoints; scopeStartNs = sample.CaptureNs; return; }
        if (sample.BasisPoints >= level.BasisPoints)
        {
            // Isolated low readings: keep the baseline and credit held rises against the old level.
            if (drop != null) { drop = null; Release(); }
            trusted = sample;
            return;
        }
        // Within one level the bar never falls, so a further fall restarts the evidence.
        drop = drop is { } d && sample.BasisPoints >= d.Latest.BasisPoints
            ? (d.First, sample, d.Count + 1, d.ActiveAtStart)
            : (sample, sample, 1, active);
        if (drop.Value.Count < DropConfirmSamples) return;
        var confirmed = drop.Value;
        drop = null;
        Record(confirmed.First, LedgerKind.Baseline, 0);
        Rollovers++;
        LastRollover = (level, confirmed.First);
        scopeStartNs = confirmed.First.CaptureNs;
        active -= confirmed.ActiveAtStart;
        trusted = sample;
        high = confirmed.First.BasisPoints;
        Release();
    }

    /// <summary>The single decision whether a qualified rise adds new progress. False: held during an
    /// unconfirmed drop (credited later, never announced) or no gain above the credited high.</summary>
    public bool Add(XpBarRise rise)
    {
        if (drop != null) { held.Add(rise); return false; }
        return Credit(rise);
    }

    private void Release()
    {
        foreach (var rise in held) _ = Credit(rise);
        held.Clear();
    }

    private bool Credit(XpBarRise rise)
    {
        var from = Math.Max(rise.Before.BasisPoints, high);
        var credited = false;
        if (rise.Confirmed.BasisPoints > from && Record(rise.Confirmed, LedgerKind.Gain, rise.Confirmed.BasisPoints - from))
        {
            credited = true;
            var gain = new TimedGain(rise.Confirmed.CaptureNs, (ulong)(rise.Confirmed.BasisPoints - from));
            var at = gains.Count;
            while (at > 0 && gains[at - 1].AtNs > gain.AtNs) at--;
            gains.Insert(at, gain);
        }
        high = Math.Max(high, rise.Confirmed.BasisPoints);
        return credited;
    }

    private void Cover(ulong start, ulong end)
    {
        if (spans.Count > 0 && spans[^1].EndNs == start) spans[^1] = spans[^1] with { EndNs = end };
        else spans.Add(new(start, end));
        var oldest = end > MaxRollingWindowNs ? end - MaxRollingWindowNs : 0;
        spans.RemoveAll(s => s.EndNs <= oldest);
        gains.RemoveAll(g => g.AtNs <= oldest);
    }

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_rolling_rate", ExactSpelling = true)]
    private static extern int Rolling(uint version, [In] CoveredSpan[] spans, nuint spanCount, [In] TimedGain[] gains, nuint gainCount,
        ulong now, ulong window, ulong warmup, ulong since, out RollingRateResult result);

    /// Recent pace over (now - window, now], clamped to this watch's current level. Coverage that has
    /// aged out of the window makes it unavailable, so a stopped watch never shows an old rate.
    public RollingPace Recent(ulong nowNs, ulong windowNs = DefaultRollingWindowNs)
    {
        windowNs = Math.Clamp(windowNs, 1, MaxRollingWindowNs);
        if (drop != null) return new(null, null, 0, windowNs, Checking: true);
        if (scope.Ledger.Overflowed || spans.Count == 0) return new(null, null, 0, windowNs);
        nowNs = Math.Max(nowNs, spans[^1].EndNs);
        var lastGain = gains.Count > 0 ? gains[^1].AtNs : 0;
        nowNs = Math.Max(nowNs, lastGain);
        var status = Rolling(ProfileResolver.AbiVersion, [.. spans], (nuint)spans.Count, [.. gains], (nuint)gains.Count,
            nowNs, windowNs, RollingWarmupNs, Math.Min(scopeStartNs, nowNs), out var r);
        if (status != 0) return new(null, null, 0, windowNs);
        return new(r.ActivePerHour, r.ElapsedPerHour, r.CoveredNs, windowNs);
    }

    public const ulong ChartStepNs = 60_000_000_000UL;
    public const int ChartPoints = (int)(MaxRollingWindowNs / ChartStepNs);
    private (long Key, RateChart? Chart)? chartCache;

    /// <summary>
    /// P32.03 measured recent-pace chart: one point per completed minute of the watch (minute k at
    /// origin + k minutes), covering at most the last 15 minutes of retained coverage. Each point is
    /// the same Rust rolling rate as <see cref="Recent"/>, computed over the window ending at that
    /// minute from coverage and gains up to it only. Two series share one scale: per active (covered)
    /// hour and per elapsed hour including gaps. A point without the warm-up, before the current
    /// level's baseline or older than retained coverage is a gap, never zero. Null while a lower
    /// reading is being checked, after ledger overflow, or before the first complete minute.
    /// The chart object is reused until a minute completes or a gain or restart changes history.
    /// </summary>
    public RateChart? RecentChart(ulong nowNs, ulong originNs, ulong windowNs = DefaultRollingWindowNs)
    {
        windowNs = Math.Clamp(windowNs, 1, MaxRollingWindowNs);
        if (drop != null || scope.Ledger.Overflowed || nowNs <= originNs) return null;
        var last = (long)((nowNs - originNs) / ChartStepNs);
        if (last < 1) return null;
        var key = HashCode.Combine(last, gains.Count, scopeStartNs, Rollovers, windowNs, originNs, spans.Count > 0 ? spans[0].StartNs : 0);
        if (chartCache is { } hit && hit.Key == key) return hit.Chart;
        var first = Math.Max(1, last - ChartPoints + 1);
        var span = (int)(last - first + 1);
        var active = new double?[span];
        var elapsed = new double?[span];
        for (var i = 0; i < span; i++)
        {
            var at = originNs + (ulong)(first + i) * ChartStepNs;
            // Rust rejects input ending after its clock: clip coverage and gains at this minute.
            var clipped = spans.Where(s => s.StartNs < at).Select(s => s with { EndNs = Math.Min(s.EndNs, at) }).ToArray();
            var upto = gains.Where(g => g.AtNs <= at).ToArray();
            if (clipped.Length == 0 || at < scopeStartNs) continue;
            if (Rolling(ProfileResolver.AbiVersion, clipped, (nuint)clipped.Length, upto, (nuint)upto.Length,
                    at, windowNs, RollingWarmupNs, scopeStartNs, out var r) != 0) continue;
            (active[i], elapsed[i]) = (r.ActivePerHour / 100, r.ElapsedPerHour / 100);
        }
        RateChart? chart = null;
        if (active.Any(v => v != null))
        {
            static string?[] Labels(double?[] v) => [.. v.Select(x => x?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))];
            RateSeries[] series =
            [
                new("pace-active", "Per active hour", "% / h", active, Labels(active)),
                new("pace-elapsed", "Per elapsed hour", "% / h", elapsed, Labels(elapsed))
            ];
            chart = new RateChart(span, series, StepSeconds: 60, StartSeconds: first * 60,
                SharedMax: ChartScale.NiceMax(series.SelectMany(s => s.Points)), Name: "Recent pace by minute");
        }
        chartCache = (key, chart);
        return chart;
    }

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_xp_bar_pace", ExactSpelling = true)]
    private static extern int Pace(uint version, uint gained, ulong active, uint current, ulong warmup, out double rate, out double eta);

    /// Pass null when the current position is unknown: the rate stays, the estimate does not.
    public BarPace Current(ushort? position)
    {
        // A full ledger refuses gains: a pace from an incomplete record would be silently low.
        if (drop != null) return new(null, null, active, Checking: true);
        if (scope.Ledger.Overflowed) return new(null, null, active);
        var gained = (uint)Math.Clamp(scope.Ledger.Summary(LedgerSignal.XpBarBasisPoints, scope.Source).SinceBaseline, 0, 10001);
        Pace(ProfileResolver.AbiVersion, gained, active, position ?? 0, warmupNs, out var rate, out var eta);
        return new(double.IsFinite(rate) ? rate : null, double.IsFinite(eta) ? eta : null, active);
    }
}

/// One field, authorization and helper generation. No pixel history or queued frames.
public sealed class BarReader : IDisposable
{
    public string Detector { get; }
    internal bool TracksXp { get; }
    private readonly PlanHandle plan;
    private readonly LiveCrop crop;
    internal LiveCrop Strip => crop;
    private Guid? generation;
    private ulong lastFrame, lastStamp;
    private readonly ulong lifetimeNs;

    // P/Invoke holds a reference during each read, including when a watch is revoked mid-call.
    private sealed class PlanHandle : SafeHandle
    {
        public PlanHandle() : base(IntPtr.Zero, true) { }
        public override bool IsInvalid => handle == IntPtr.Zero;
        protected override bool ReleaseHandle() => Release(handle) == 0;
    }

    public void Dispose() => plan.Dispose();

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_bar_prepare", ExactSpelling = true)]
    private static extern int Compile(uint version, byte[] request, nuint length, out PlanHandle plan);

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_bar_release", ExactSpelling = true)]
    private static extern int Release(IntPtr plan);

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_bar_read", ExactSpelling = true)]
    private static extern int Measure(PlanHandle plan, ulong frameId, ulong stamp,
        byte[] pixels, nuint size, out ushort bp, out byte mode);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Position(BarObservation sample)
    {
        public readonly ulong Frame = sample.Source.FrameId, Stamp = sample.CaptureNs;
        public readonly uint BasisPoints = sample.BasisPoints, Mode = sample.Rested switch { true => 1u, false => 2u, _ => 0u };
    }

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_xp_bar_rise", ExactSpelling = true)]
    private static extern int Qualify(uint version, [In] Position[] points, ulong lifetime);

    // Dispatcher only: don't qualify speculative, superseded or duplicate worker results.
    private readonly Queue<BarObservation> recent = new(4);
    internal BarPaceTracker? Pace { get; private set; }
    /// Qualified geometric rises that added no new progress (rebounds, held during a pending drop).
    internal int UncreditedRises { get; private set; }
    /// Record this watch in the session ledger under a new source. Call before the first sample.
    internal void UseLedger(ObservedLedger ledger)
    {
        if (TracksXp) Pace = new(lifetimeNs, ledger: ledger);
    }
    internal void BreakContinuity() { recent.Clear(); Pace?.Break(); }
    internal XpBarRise? Publish(BarObservation sample)
    {
        if (sample.Rested == null) { Pace?.Break(); return null; }
        Pace?.Observe(sample);
        if (recent.Count == 4) recent.Dequeue();
        recent.Enqueue(sample);
        if (recent.Count < 4) return null;
        var points = recent.ToArray();
        if (Qualify(ProfileResolver.AbiVersion, Array.ConvertAll(points, p => new Position(p)), lifetimeNs) != 0) return null;
        var rise = new XpBarRise(points[0], points[1], points[2], points[3]);
        // Ledger, Activity, counter and alerts share one decision (audit 2026-12-22 #4): a rebound to
        // an already credited position is kept as a raw diagnostic only.
        if (Pace != null && !Pace.Add(rise)) { UncreditedRises++; return null; }
        return rise;
    }

    private BarReader(string detector, LiveCrop crop, Guid? generation, PlanHandle plan, uint staleMs, bool tracksXp)
    {
        Detector = detector;
        TracksXp = tracksXp;
        this.crop = crop;
        this.generation = generation;
        this.plan = plan;
        lifetimeNs = staleMs * 1_000_000UL;
        if (tracksXp) Pace = new(lifetimeNs);
    }

    public static BarReader? Create(WindowStatus image, ProfileResolution resolved, string detector)
    {
        if (image is not { Receiving: true, Crop: { IsBarStrip: true } strip, Identity: { } source }
            || source.Generation == Guid.Empty) return null;
        return Prepare(resolved, detector, strip, source.Generation);
    }

    internal static BarReader? Prepare(ProfileResolution resolved, string detector, LiveCrop? strip = null, Guid? source = null)
    {
        if (resolved is not { Ok: true, Layout: { Exact: true } layout, Profile: { } profile }
            || profile.GetProperty("source").GetString() != "live") return null;
        foreach (var d in profile.GetProperty("detectors").EnumerateArray())
        {
            if (d.GetProperty("id").GetString() != detector || !d.GetProperty("enabled").GetBoolean()
                || d.GetProperty("kind").GetString() != "colorCoverage") continue;
            strip ??= RequiredStrip(layout, d);
            if (strip == null || layout.Target.Width != strip.ClientWidth || layout.Target.Height != strip.ClientHeight) return null;
            var r = strip.Region;
            var request = JsonSerializer.SerializeToUtf8Bytes(new
            {
                profile = profile.GetRawText(), detector, target = layout.Target, r.X, r.Y, r.Width, r.Height
            }, JsonSerializerOptions.Web);
            var staleMs = d.GetProperty("staleAfterMs").GetUInt32();
            var tracksXp = d.GetProperty("fill").TryGetProperty("normalXp", out _);
            if (Compile(ProfileResolver.AbiVersion, request, (nuint)request.Length, out var plan) != 0)
            {
                plan.Dispose();
                return null;
            }
            return new(detector, strip, source, plan, staleMs, tracksXp);
        }
        return null;
    }

    // Never widen a manual grant. This is only a proposal until the user confirms it.
    private static LiveCrop? RequiredStrip(ProfileLayout layout, JsonElement detector)
    {
        var field = layout.Regions.SingleOrDefault(r => r.Id == detector.GetProperty("region").GetString());
        if (field is not { Height: 1, Anchors.Length: > 0 }) return null;
        var offset = detector.GetProperty("fill").TryGetProperty("normalXp", out var normal)
            ? normal.GetProperty("rowOffset").GetInt32() : 0;
        int left = field.X, right = field.X + field.Width - 1;
        int top = field.Y + Math.Min(0, offset), bottom = field.Y + Math.Max(0, offset);
        foreach (var id in field.Anchors)
        {
            var anchor = layout.Anchors.SingleOrDefault(a => a.Id == id);
            if (anchor == null) return null;
            left = Math.Min(left, anchor.X); right = Math.Max(right, anchor.X);
            top = Math.Min(top, anchor.Y); bottom = Math.Max(bottom, anchor.Y);
        }
        return LiveCrop.AnalysisStrip(new(left, top, right - left + 1, bottom - top + 1),
            (int)layout.Target.Width, (int)layout.Target.Height);
    }

    public bool Fresh(ulong stamp, ulong now) => stamp > 0 && now >= stamp && now - stamp < lifetimeNs;
    public int RemainingMs(ulong stamp, ulong now) => Fresh(stamp, now)
        ? (int)((lifetimeNs - (now - stamp) + 999_999) / 1_000_000) : 0;

    // Called sequentially. False means no new observation, never refresh the previous deadline.
    public bool TryRead(WindowStatus image, ulong now, out ushort? value) => TryRead(image, now, out value, out _);

    public bool TryRead(WindowStatus image, ulong now, out ushort? value, out bool? rested)
    {
        rested = null;
        value = null;
        if (plan.IsClosed || !image.Receiving || image.Crop != crop || image.Identity is not { } id || id.Generation == Guid.Empty
            || (generation != null && id.Generation != generation)
            || id.FrameId <= lastFrame || image.CaptureNs < lastStamp) return false;
        generation ??= id.Generation;
        lastFrame = id.FrameId;
        lastStamp = image.CaptureNs;
        if (!Fresh(lastStamp, now) || image.Width != crop.ClientWidth || image.Height != crop.ClientHeight
            || image.Pixels is not { } pixels || pixels.Length != crop.Region.Width * crop.Region.Height * 4) return true;
        var status = Measure(plan, lastFrame, lastStamp,
            pixels, (nuint)pixels.Length, out var bp, out var mode);
        if (status == 0 && bp is > 0 and <= 10000 && mode <= 2)
        {
            value = bp;
            rested = mode switch { 1 => true, 2 => false, _ => null };
        }
        return true;
    }
}

public sealed partial class ShellViewModel
{
    private readonly SemaphoreSlim barSetup = new(1, 1);
    private BarObservation? currentBar;
    public BarObservation? CurrentBar { get => currentBar; private set => Set(ref currentBar, value); }
    private BarReader? bar, proposal;
    private CaptureIdentity? latestBarIdentity;
    private ulong approvedAfterNs;
    public bool CanApproveBar => (proposal != null || numberProposal != null || combatProposal != null || fishingProposal != null) && CanPreview;

    public void ApproveBar()
    {
        if (!CanApproveBar || SelectedSection.Id != "overview") return;
        if (combatProposal is { } hud) { StartCombat(hud); return; }
        if (fishingProposal is { } fish) { StartFishing(fish); return; }
        if (numberProposal is { } numeric) { StartNumber(numeric); return; }
        if (proposal is not { } reader) return;
        proposal = null;
        Raise(nameof(CanApproveBar));
        approvedAfterNs = NumericPreview.NowNs;
        StartBar(reader);
        PreviewNote = "Monitoring strip without preview. Stop watching revokes access.";
        requestedCrop = reader.Strip;
    }

    private void StartBar(BarReader reader)
    {
        bar = reader;
        reader.UseLedger(SessionLedger);
        seenRollovers = 0;
        barAccepted = barAnalyzed = 0;
        firstBarNs = null;
        confirmedRises = reader.TracksXp ? 0 : null;
        Overview = Shell.Overview.LiveBar(reader.Detector, null, 0, 0, null, rises: confirmedRises, xp: XpTileFor(null, null));
        ReadingNote = "Bar: unknown - waiting for a fresh strip.";
    }
    private long? confirmedRises;
    /// P33.09 reference table for XP conversion; null when the shipped pack is missing or invalid.
    public LevelExperienceTable? LevelTable { get; set; }
    private int? characterLevel;
    private string enteredLevel = "";
    private string? levelNote;
    private int seenRollovers;

    /// <summary>
    /// Character level typed by the player for this session (1-60). Not a verified observation and not
    /// tied to a character identity; cleared when the watch confirms the bar restarted.
    /// </summary>
    public string EnteredLevel
    {
        get => enteredLevel;
        set
        {
            if (!Set(ref enteredLevel, (value ?? "").Trim())) return;
            characterLevel = int.TryParse(enteredLevel, System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                && n is >= 1 and <= LevelExperienceTable.CapLevel ? n : null;
            levelNote = null;
            RefreshXpTile();
        }
    }

    private OverviewTile XpTileFor(ushort? fill, BarPace? pace)
    {
        string note;
        if (LevelTable is not { } table) note = "Reference level table unavailable";
        else if (characterLevel is not int level)
            note = levelNote ?? (enteredLevel.Length == 0 ? "Enter your level to convert the bar to XP" : "Level must be a whole number from 1 to 60");
        else if (level == LevelExperienceTable.CapLevel) note = "Level 60 is the cap in the reference table";
        else if (XpEstimate.From(table, level, fill, pace?.BasisPointsPerHour) is { } estimate) return Shell.Overview.XpTile(estimate, "");
        else note = table.XpToNext(level) == null ? $"No reference requirement for level {level}" : "Needs a fresh bar reading";
        return Shell.Overview.XpTile(null, note);
    }

    private void RefreshXpTile()
    {
        if (bar is not { TracksXp: true } reader || Overview.Mode != Provenance.Live) return;
        var fill = CurrentBar?.BasisPoints;
        var tile = XpTileFor(fill, reader.Pace?.Current(fill));
        Overview = Overview with { Tiles = [.. Overview.Tiles.Select(t => t.Id == tile.Id ? tile : t)] };
    }

    /// Session-wide observed events; each watch is a separate source. Lives as long as the shell.
    public ObservedLedger SessionLedger { get; } = new();
    private ulong? firstBarNs;
    private RateChart? PaceChart(BarReader reader) =>
        firstBarNs is ulong start ? reader.Pace?.RecentChart(NumericPreview.NowNs, start) : null;
    private long barAccepted, barAnalyzed;
    private bool barBusy;
    private CaptureIdentity? inFlight;
    private CancellationTokenSource? expiry;

    // Bind once. Subsequent identified strips drive analysis, not a second capture loop.
    public async Task WatchBarAsync(string detector, string scale, Func<LayoutTarget, string, ProfileResolution> resolve, bool prepareOnly = false)
    {
        if (prepareOnly) HidePreview(); else CancelReading();
        var image = Preview;
        if (!CanPreview || SelectedSection.Id != "overview" || (!prepareOnly && image?.Crop?.IsBarStrip != true)
            || SelectedProfile is not string profile
            || !uint.TryParse(scale, NumberStyles.None, CultureInfo.InvariantCulture, out var uiScale) || detector.Length == 0)
        {
            ReadingNote = prepareOnly ? "Choose a live profile, detector ID and UI scale." : "Unknown: show a bar strip and choose a profile, detector ID and UI scale.";
            return;
        }
        var target = new LayoutTarget((uint)clientWidth, (uint)clientHeight, uiScale);
        using var job = reading = new CancellationTokenSource();
        ReadingNote = "Checking bar calibration...";
        try
        {
            await barSetup.WaitAsync(job.Token);
            BarReader? reader;
            try
            {
                reader = await Task.Run(() =>
                {
                    var resolved = resolve(target, profile);
                    if (resolved.Layout?.Target != target) return null;
                    return prepareOnly ? BarReader.Prepare(resolved, detector) : BarReader.Create(image!, resolved, detector);
                }, job.Token);
            }
            finally { barSetup.Release(); }
            if (reading != job || closed || !CanPreview || requestedCrop != image?.Crop)
            {
                reader?.Dispose();
                return;
            }
            if (reader == null) { ReadingNote = "Unknown: check the exact layout, enabled colorCoverage detector and 4096 x 32 strip limit."; return; }
            if (prepareOnly)
            {
                var r = reader.Strip.Region;
                ReadingNote = $"{profile} / {detector}: {r.Width} x {r.Height} px at {r.X}, {r.Y}. Includes anchors. Not capturing this strip yet.";
                proposal = reader;
                Raise(nameof(CanApproveBar));
                return;
            }
            latestBarIdentity = Preview?.Identity;
            StartBar(reader);
            if (Preview is { } current) await ObserveBarAsync(current);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (reading == job) ReadingNote = "Unknown: could not load bar calibration.";
        }
        finally { if (reading == job) reading = null; }
    }

    private async Task ObserveBarAsync(WindowStatus image)
    {
        if (bar is not { } reader) return;
        if (barBusy)
        {
            if (inFlight != image.Identity) reader.BreakContinuity();
            return;
        }
        inFlight = image.Identity;
        barBusy = true;
        try
        {
            var result = await Task.Run(() => (Changed: reader.TryRead(image, NumericPreview.NowNs, out var bp, out var rested), Value: bp, Rested: rested));
            if (bar != reader || closed || requestedCrop != image.Crop || !result.Changed) return;
            if (latestBarIdentity != image.Identity) return;
            expiry?.Cancel();
            var now = NumericPreview.NowNs;
            ulong? ageMs = image.CaptureNs > 0 && image.CaptureNs <= now ? (now - image.CaptureNs) / 1_000_000 : null;
            firstBarNs ??= image.CaptureNs;
            barAnalyzed++;
            if (result.Value is not ushort value || !reader.Fresh(image.CaptureNs, now))
            {
                reader.BreakContinuity();
                CurrentBar = null;
                Overview = Shell.Overview.LiveBar(reader.Detector, null, barAccepted, barAnalyzed, ageMs, rises: confirmedRises, pace: reader.Pace?.Current(null),
                    xp: XpTileFor(null, null), recent: reader.Pace?.Recent(NumericPreview.NowNs), recentChart: PaceChart(reader))
                    with { Timeline = Overview.Timeline };
                ReadingNote = "Bar: unknown - check freshness, track and anchors.";
                return;
            }
            CurrentBar = new(reader.Detector, image.Identity!.Value, image.CaptureNs, value, result.Rested);
            barAccepted++;
            var timeline = Overview.Timeline;
            var rise = reader.Publish(CurrentBar);
            if (rise != null)
            {
                confirmedRises++;
                var elapsed = image.CaptureNs - firstBarNs.Value;
                var minute = (int)(elapsed / 60_000_000_000UL);
                var text = FormattableString.Invariant($"XP bar rose: {rise.Before.BasisPoints / 100m:0.00}% to {value / 100m:0.00}%");
                timeline = [new(minute, text, rise, elapsed), .. timeline.Take(7)];
            }
            if (reader.Pace is { } tracker && tracker.Rollovers != seenRollovers)
            {
                seenRollovers = tracker.Rollovers;
                if (tracker.LastRollover is var (from, to))
                {
                    var at = to.CaptureNs > firstBarNs.Value ? to.CaptureNs - firstBarNs.Value : 0;
                    timeline = [new((int)(at / 60_000_000_000UL), FormattableString.Invariant(
                        $"XP bar restarted: {from.BasisPoints / 100m:0.00}% to {to.BasisPoints / 100m:0.00}% (level-up or reset). Pace restarts."), null, at),
                        .. timeline.Take(7)];
                }
                if (characterLevel != null)
                {
                    EnteredLevel = "";
                    levelNote = "The bar restarted (level-up or reset). Enter the new level.";
                }
            }
            var pace = reader.Pace?.Current(value);
            Overview = Shell.Overview.LiveBar(reader.Detector, value, barAccepted, barAnalyzed, ageMs, rested: result.Rested, rises: confirmedRises,
                pace: pace, xp: XpTileFor(value, pace), recent: reader.Pace?.Recent(NumericPreview.NowNs), recentChart: PaceChart(reader))
                with { Timeline = timeline };
            var mode = result.Rested switch { true => "Rested XP", false => "Normal XP", _ => "geometric fill only" };
            ReadingNote = FormattableString.Invariant($"Live bar: {value / 100m:0.00}% | {mode}");
            _ = ExpireBarAsync(reader, image.CaptureNs);
            if (rise != null) _ = NotifyRiseAsync(reader, rise);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (bar == reader) { CancelReading(); ReadingNote = "Unknown: bar reader unavailable."; }
        }
        finally { barBusy = false; }
    }

    private async Task ExpireBarAsync(BarReader reader, ulong stamp)
    {
        using var timer = expiry = new CancellationTokenSource();
        try
        {
            while (reader.RemainingMs(stamp, NumericPreview.NowNs) is > 0 and var ms)
                await Task.Delay(ms, timer.Token);
            if (bar == reader && expiry == timer)
            {
                reader.BreakContinuity();
                CurrentBar = null;
                Overview = Shell.Overview.LiveBar(reader.Detector, null, barAccepted, barAnalyzed, null, expired: true, rises: confirmedRises,
                    pace: reader.Pace?.Current(null), xp: XpTileFor(null, null), recent: reader.Pace?.Recent(NumericPreview.NowNs), recentChart: PaceChart(reader))
                    with { Timeline = Overview.Timeline };
                ReadingNote = "Bar: unknown - frame expired.";
            }
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
        finally { if (expiry == timer) expiry = null; }
    }
}
