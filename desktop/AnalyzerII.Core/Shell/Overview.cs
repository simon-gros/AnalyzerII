using AnalyzerII.Core.Reference;

namespace AnalyzerII.Core.Shell;

/// <summary>Where a displayed value came from. Only Replay and Live are observations.
/// Reference: derived from a reference pack plus user input, never an observation.</summary>
public enum Provenance { None, Sample, Replay, Live, Reference }

/// <summary>
/// One Overview card. <see cref="Value"/> null means unknown and renders as a dash, never zero.
/// <see cref="Phase"/> names the roadmap phase that delivers the real metric.
/// </summary>
public sealed record OverviewTile(string Id, string Title, string? Value, string Detail, Provenance Source, string Phase)
{
    public string DisplayValue => Value ?? "—";
    public string SourceLabel => Source switch
    {
        Provenance.Sample => "SAMPLE",
        Provenance.Replay => "REPLAY",
        Provenance.Live => "LIVE",
        Provenance.Reference => "REFERENCE ESTIMATE",
        _ => "No data · " + Phase,
    };
    public string AutomationName => $"{Title}: {(Value is null ? "no data" : Value)}, {SourceLabel}";
}

/// <summary>
/// One rate series sampled once per minute. A null point is a gap (no valid observation), not zero.
/// </summary>
public sealed record RateSeries(string Id, string Label, string Unit, double?[] Points, string?[]? ExactLabels = null)
{
    // The sub-basis-point marker is a plotting position, not a measured midpoint.
    public string PointLabel(int index, IFormatProvider culture) => Points[index] switch
    {
        null => "no data (gap)",
        _ when ExactLabels?[index] is string label => label + " " + Unit,
        double v when Unit == "HP %" && v is > 0 and < 0.01 => "<" + 0.01.ToString("0.00", culture) + " HP %",
        double v => v.ToString(Unit == "HP %" ? "0.##" : "N1", culture) + " " + Unit
    };
}

/// <summary>
/// Common time axis: point i is at <see cref="StartSeconds"/> + i x <see cref="StepSeconds"/>.
/// Without <see cref="SharedMax"/> every series keeps its own unit axis (P32: unlike units are never
/// drawn on one scale). With it, all series share one 0..SharedMax axis in the first series' unit,
/// which callers may only use when every series has that unit (for example HP percent).
/// </summary>
public sealed record RateChart(int Span, RateSeries[] Series, double StepSeconds = 60, double StartSeconds = 0,
    double? SharedMax = null, string Name = "Rate chart")
{
    /// Optional categorical axis for encounter comparisons; never label a fight as elapsed time.
    public long? FirstFight { get; init; }
    public const int MaxSeries = 9;
    public const int MaxPoints = 240;

    /// <summary>Axis label for point <paramref name="index"/>: minutes for minute steps, seconds otherwise.</summary>
    public string TimeLabel(int index, IFormatProvider? culture = null)
    {
        if (FirstFight is long first) return "#" + (first + index).ToString(culture);
        var seconds = StartSeconds + index * StepSeconds;
        return StepSeconds >= 60 && seconds % 60 == 0
            ? string.Format(culture, "{0:0} min", seconds / 60)
            : string.Format(culture, "{0:0.#} s", seconds);
    }
}

public sealed record TimelineEntry(int Minute, string Text, XpBarRise? Rise = null, ulong? ElapsedNs = null)
{
    public string TimeLabel => ElapsedNs is ulong ns
        ? FormattableString.Invariant($"{ns / 60_000_000_000UL}:{ns / 1_000_000_000UL % 60:00}")
        : $"{Minute} min";

    public bool HasEvidence => Rise != null;
    public string? Evidence => Rise is not { } rise ? null : string.Join(Environment.NewLine,
        new[] { rise.Baseline, rise.Before, rise.After, rise.Confirmed }.Select(p =>
            FormattableString.Invariant($"+{(p.CaptureNs - rise.Baseline.CaptureNs) / 1_000_000UL} ms  |  {p.BasisPoints / 100m:0.00}%  |  #{p.Source.FrameId}")));
    public string EvidenceTitle => Rise?.Confirmed.Rested == true ? "Rested XP evidence" : "Normal XP evidence";
}

public sealed record WatchSummary(ushort? Fill, string State, long Analyzed, long Unknown, long? Rises, bool Numeric = false)
{
    public string Quality => Analyzed == 0 ? "Waiting for the first observation."
        : FormattableString.Invariant($"{Analyzed - Unknown} usable   /   {Unknown} unknown   /   {Analyzed} analyzed");
    public string Activity => Numeric ? "Numeric OCR" : Rises is long n ? $"Confirmed bar rises this watch: {n}" : "Position only";
    public string Explanation => Numeric ? "One fresh number with matching anchors and at least 95% model confidence. No alerts." : Rises == null ? "This bar does not report XP or health amounts."
        : "Two matching readings at each position, in one XP mode. A rise measures bar movement, not XP earned. Activity shows the latest eight.";
}

public sealed record OverviewSnapshot(Provenance Mode, string Banner, OverviewTile[] Tiles, RateChart? Chart, TimelineEntry[] Timeline)
{
    public WatchSummary? Watch { get; init; }
    public RateChart? DamageHistory { get; init; }
    /// <summary>P32.03 measured bar pace by minute for the current XP bar watch (bar-relative, not XP).</summary>
    public RateChart? RecentPace { get; init; }
    public string? CombatDetail { get; init; }
    public bool IsSample => Mode == Provenance.Sample;
}

public static class Overview
{
    public static OverviewSnapshot LiveNumber(string detector, string unit, decimal? value, long accepted, long analyzed, ulong? ageMs)
    {
        var state = value != null ? "Qualified reading" : analyzed == 0 ? "Waiting for a frame" : "No fresh reading";
        return new(Provenance.Live, $"LIVE | {detector} - local numeric OCR. Coverage is availability, not accuracy.",
            [
                new("number", "Numeric field", value?.ToString(System.Globalization.CultureInfo.CurrentCulture), $"{unit} | {state}", Provenance.Live, "P08.09"),
                new("quality", "Reading coverage", analyzed == 0 ? null : $"{accepted} / {analyzed}", "Usable / analyzed", Provenance.Live, "P08.09"),
                new("capture-age", "Capture age", ageMs == null ? null : $"{ageMs} ms", "At last publication", Provenance.Live, "P08.09")
            ], null, []) { Watch = new(null, value == null ? state : $"{value} {unit}", analyzed, analyzed - accepted, null, true) };
    }

    // Show only evidence we have. A configured detector name does not prove a gameplay unit.
    public static OverviewSnapshot LiveBar(string detector, ushort? fillBp, long accepted, long analyzed,
        ulong? ageAtPublishMs, bool expired = false, bool? rested = null, long? rises = null, BarPace? pace = null,
        OverviewTile? xp = null, RollingPace? recent = null, RateChart? recentChart = null)
    {
        var fill = fillBp is ushort bp ? FormattableString.Invariant($"{bp / 100m:0.00}%") : null;
        var coverage = analyzed == 0 ? null : FormattableString.Invariant($"{accepted} / {analyzed}");
        var age = ageAtPublishMs is ulong ms ? FormattableString.Invariant($"{ms} ms") : null;
        var state = expired ? "Frame expired" : analyzed == 0 ? "Waiting for a frame" : "No usable reading";
        var mode = rested switch { true => "Rested XP", false => "Normal XP", _ => "Fresh reading" };
        return new(Provenance.Live,
            $"LIVE | {detector} - geometric fill only. Coverage counts usable readings among distinct analyzed frames, not accuracy.",
            [
                new("bar-fill", "Bar fill", fill, fill == null ? state : mode, Provenance.Live, "P08.09"),
                new("quality", "Reading coverage", coverage, "Usable / analyzed", Provenance.Live, "P08.09"),
                new("capture-age", "Capture age", age, "At last publication", Provenance.Live, "P08.09"),
                .. rises == null ? [] : PaceTiles(pace),
                .. rises == null || xp == null ? [] : new[] { xp },
                .. rises == null ? [] : new[] { RecentTile(recent) }
            ], null, [])
        {
            Watch = new(fillBp, fill == null ? state : $"{mode}  |  {fill}", analyzed, analyzed - accepted, rises),
            RecentPace = rises == null ? null : recentChart
        };
    }

    /// <summary>
    /// P16.04 / P33.09 reference conversion card. The value is labelled as an estimate from a reference
    /// table and a user-entered level; the measured cards stay in bar units. Null estimate shows why.
    /// </summary>
    public static OverviewTile XpTile(XpEstimate? estimate, string note)
    {
        if (estimate is null) return new("xp-reference", "XP to level", null, note, Provenance.Reference, "P33.09");
        var rate = estimate.XpPerHour is double r ? FormattableString.Invariant($" | about {r:N0} XP / h") : "";
        var basis = estimate.VerifiedForBuild ? "reference table" : "reference table, not verified for this build";
        return new("xp-reference", "XP to level", FormattableString.Invariant($"about {estimate.RemainingXp:N0} XP"),
            FormattableString.Invariant($"Level {estimate.Level} entered by you | {estimate.CurrentXp:N0} / {estimate.XpToNext:N0}{rate} | {basis}"),
            Provenance.Reference, "P33.09");
    }

    // Bar movement, not XP: levels differ in size, so no absolute amount or cross-level total.
    private static OverviewTile[] PaceTiles(BarPace? pace)
    {
        var active = pace is { ActiveNs: var ns } ? FormattableString.Invariant($"{ns / 60_000_000_000UL}:{ns / 1_000_000_000UL % 60:00} active") : "0:00 active";
        var rate = pace?.BasisPointsPerHour is double bp ? FormattableString.Invariant($"{bp / 100:0.00}% / h") : null;
        var eta = pace?.EtaSeconds is double s ? Duration(s) : null;
        return
        [
            new("level-pace", "Level pace", rate, rate == null ? (pace?.Checking == true ? $"Paused: checking a lower reading | {active}" : $"Needs 5 min of continuous readings | {active}") : $"Confirmed bar rises per active hour | {active}", Provenance.Live, "P16"),
            new("time-to-level", "Time to level", eta, eta != null ? "Estimate at this watch's pace"
                : rate == null ? "Needs a pace" : pace?.BasisPointsPerHour == 0 ? "No confirmed movement yet" : "Needs a fresh position", Provenance.Live, "P16"),
        ];
    }

    /// P16.03 rolling pace. The value is per covered hour; the detail adds the elapsed-time rate, gaps included.
    public static OverviewTile RecentTile(RollingPace? recent)
    {
        var window = recent is { WindowNs: var w } ? w / 1_000_000_000UL : BarPaceTracker.DefaultRollingWindowNs / 1_000_000_000UL;
        var title = window % 60 == 0 && window >= 120 ? $"Recent pace ({window / 60} min)" : $"Recent pace ({window} s)";
        if (recent is not { ActivePerHour: double active, ElapsedPerHour: double elapsed })
            return new("recent-pace", title, null, recent?.Checking == true ? "Paused: checking a lower reading"
                : $"Needs {BarPaceTracker.RollingWarmupNs / 1_000_000_000UL} s of readings in the last {window} s", Provenance.Live, "P16.03");
        var covered = recent.CoveredNs / 1_000_000_000UL;
        return new("recent-pace", title, FormattableString.Invariant($"{active / 100:0.00}% / h"),
            FormattableString.Invariant($"Per active hour, {covered} s covered | {elapsed / 100:0.00}% / h counting gaps"), Provenance.Live, "P16.03");
    }

    private static string Duration(double seconds) => seconds switch
    {
        >= 360_000 => FormattableString.Invariant($"{seconds / 3600:0} h"),
        >= 3600 => FormattableString.Invariant($"{(long)seconds / 3600} h {(long)seconds / 60 % 60:00} min"),
        >= 60 => FormattableString.Invariant($"{(long)seconds / 60} min"),
        _ => "< 1 min",
    };

    // Id, title, delivering phase, detail shown when there is no data.
    private static readonly (string Id, string Title, string Phase)[] Cards =
    [
        ("duration", "Session duration", "P08.06"),
        ("observations", "Observation rate", "P08.06"),
        ("active", "Active time", "P18"),
        ("abilities", "Abilities ready", "P05"),
        ("health", "Lowest HP", "P06"),
        ("threat", "Threat margin", "P07"),
        ("fish", "Fish caught", "P13"),
        ("bags", "Bag capacity", "P15"),
        ("goal", "Progression goal", "P16"),
        ("loot", "Gold received", "P17"),
        ("effects", "Status effects", "P20"),
        ("connection", "Connectivity", "P12"),
        ("alerts", "Alerts", "P11"),
        ("quality", "Recognition quality", "P03"),
    ];

    /// <summary>No session: every card unknown, no chart, no timeline.</summary>
    public static OverviewSnapshot Empty { get; } = new(
        Provenance.None,
        "No session is running. Nothing is measured, so every card shows no data.",
        Cards.Select(c => new OverviewTile(c.Id, c.Title, null, "Arrives with " + c.Phase, Provenance.None, c.Phase)).ToArray(),
        null,
        []);

    /// <summary>
    /// Deterministic synthetic dashboard for layout and accessibility review. Every value is
    /// marked Sample; the same seed always produces the same snapshot. No file or capture access.
    /// </summary>
    public static OverviewSnapshot Sample(int seed = 1)
    {
        var random = new Lcg(seed);
        string[] values =
        [
            "14 min", "3.9 /s", "12 min (86%)", "4 of 6", "41% · Tank", "+18% over party",
            "23", "62 / 96 slots", "Level 24 · 61%", "38g 12s", "2 buffs, 1 debuff",
            "Connected", "3 today", "94% confident",
        ];
        string[] details =
        [
            "Synthetic session", "Frames analysed per second", "Idle 2 min", "2 on cooldown",
            "Party member below 50%", "Tank leads by threat", "Catch rate 1.6 /min", "34 free",
            "XP to next level", "Gross, not net", "Longest 4 min left", "No reconnects",
            "Low health, threat", "Median per field",
        ];
        var tiles = Cards.Select((c, i) => new OverviewTile(c.Id, c.Title, values[i], details[i], Provenance.Sample, c.Phase)).ToArray();

        const int span = 15;
        double?[] Series(double baseline, double spread) => Enumerable.Range(0, span)
            // Minutes 6 and 7 are a capture gap: no valid observation, rendered as a break in every line.
            .Select(m => m is 6 or 7 ? (double?)null : Math.Round(baseline + spread * (random.Next() - 0.5), 1))
            .ToArray();
        var chart = new RateChart(span,
        [
            new RateSeries("exp", "EXP", "EXP/h", Series(42_000, 9_000)),
            new RateSeries("gold", "Gold", "gold/h", Series(160, 60)),
            new RateSeries("drops", "Drops", "drops/h", Series(55, 22)),
        ]);
        TimelineEntry[] timeline =
        [
            new(0, "Sample session started"),
            new(2, "Threat warning: tank margin below 10%"),
            new(5, "Low health alert: party member at 28%"),
            new(6, "Capture paused (window minimized)"),
            new(8, "Capture resumed"),
            new(11, "Level reached: 24"),
        ];
        return new OverviewSnapshot(Provenance.Sample,
            "SAMPLE DATA — synthetic values for layout review. Nothing here was observed.",
            tiles, chart, timeline);
    }

    /// <summary>Small deterministic generator so sample data never depends on the runtime's Random.</summary>
    private sealed class Lcg(int seed)
    {
        private uint state = unchecked((uint)seed * 2654435761u + 1);
        public double Next()
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (state >> 8) / (double)(1 << 24);
        }
    }
}

/// <summary>Axis maths shared by the chart control and its tests.</summary>
public static class ChartScale
{
    /// <summary>
    /// Smallest "nice" ceiling (1, 2, 2.5 or 5 times a power of ten) that is at least the
    /// largest finite value. Empty, all-gap or non-positive input gives 1 so the axis stays drawable.
    /// </summary>
    public static double NiceMax(IEnumerable<double?> values)
    {
        var max = values.Where(v => v is double d && double.IsFinite(d)).Select(v => v!.Value).DefaultIfEmpty(0).Max();
        if (max <= 0) return 1;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(max)));
        foreach (var step in new[] { 1, 2, 2.5, 5, 10 })
            if (step * magnitude >= max) return step * magnitude;
        return 10 * magnitude;
    }

    /// <summary>Compact axis label: 42000 -> 42k, 1500000 -> 1.5M. Uses the current culture by default.</summary>
    public static string Label(double value, IFormatProvider? culture = null) => Math.Abs(value) switch
    {
        > 0 and < 0.1 or >= 1_000_000_000 => string.Format(culture, "{0:0.#E+0}", value),
        >= 1_000_000 => string.Format(culture, "{0:0.#}M", value / 1_000_000),
        >= 1_000 => string.Format(culture, "{0:0.#}k", value / 1_000),
        _ => string.Format(culture, "{0:0.#}", value),
    };

    /// <summary>
    /// Split a series into drawable runs of consecutive known points. A single isolated point is
    /// its own run (drawn as a dot); gaps are never bridged.
    /// </summary>
    public static IReadOnlyList<(int Start, double[] Values)> Runs(double?[] points)
    {
        var runs = new List<(int, double[])>();
        var current = new List<double>();
        var start = 0;
        for (var i = 0; i <= points.Length; i++)
        {
            if (i < points.Length && points[i] is double d && double.IsFinite(d))
            {
                if (current.Count == 0) start = i;
                current.Add(d);
            }
            else if (current.Count > 0)
            {
                runs.Add((start, current.ToArray()));
                current.Clear();
            }
        }
        return runs;
    }
}
