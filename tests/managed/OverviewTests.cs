using System.Runtime.InteropServices;
using AnalyzerII.Core.Ledger;
using AnalyzerII.Core.Shell;

internal static class OverviewTests
{
    private sealed class NoWindows : IToolWindows { public void Open(Tool tool) { } }
    private sealed class NoDemos : IDemoSource
    {
        public Task<DemoCounts> ReadAsync(CancellationToken cancellation) => throw new InvalidOperationException();
    }
    private sealed class Inline : IUiDispatcher { public void Post(Action publish) => publish(); }

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Overview: " + description); }

        // No session: nothing measured, nothing invented.
        var empty = Overview.Empty;
        Check(empty.Mode == Provenance.None && !empty.IsSample && empty.Chart is null && empty.Timeline.Length == 0, "empty has no chart or timeline");
        Check(empty.Tiles.Length >= 12 && empty.Tiles.All(t => t.Value is null && t.Source == Provenance.None), "empty tiles are unknown");
        Check(empty.Tiles.All(t => t.DisplayValue == "—" && t.SourceLabel.Contains(t.Phase) && t.AutomationName.Contains("no data")), "unknown renders as dash with phase");
        Check(empty.Tiles.Select(t => t.Id).Distinct().Count() == empty.Tiles.Length, "unique tile ids");

        var waiting = Overview.LiveBar("xp.fill", null, 0, 0, null);
        Check(waiting.Mode == Provenance.Live && waiting.Tiles.All(t => t.Source == Provenance.Live && t.Value == null),
            "waiting for first strip is not zero coverage");
        var partial = Overview.LiveBar("xp.fill", 3914, 2, 3, 478);
        Check(partial.Tiles is [{ Value: "39.14%" }, { Value: "2 / 3" }, { Value: "478 ms" }]
            && partial.Chart == null && partial.Timeline.Length == 0, "geometric reading with explicit denominator and latency");
        var rested = Overview.LiveBar("xp.fill", 3914, 1, 1, 400, rested: true).Tiles[0];
        var normal = Overview.LiveBar("xp.fill", 3914, 2, 2, 400, rested: false).Tiles[0];
        Check(rested.Detail == "Rested XP" && normal.Detail == "Normal XP" && rested.Value == normal.Value,
            "XP status is independent of fill percentage");
        var unknown = Overview.LiveBar("xp.fill", null, 0, 3, 500);
        Check(unknown.Tiles is [{ Value: null }, { Value: "0 / 3" }, { Value: "500 ms" }]
            && unknown.Tiles[0].AutomationName.Contains("no data"), "unknown fill distinct from zero usable frames");
        Check(Overview.LiveBar("test", 1, 1, 1, 0).Tiles[0].Value == "0.01%", "one basis point preserved");

        Check(empty.Watch == null && waiting.Watch is { Fill: null, Rises: null } && partial.Watch is { Fill: 3914, Unknown: 1 },
            "watch distinguishes generic fill, missing readings and no watch");
        var expired = Overview.LiveBar("xp.fill", null, 2, 3, null, expired: true, rises: 1);
        Check(expired.Watch is { Fill: null, State: "Frame expired", Rises: 1, Analyzed: 3, Unknown: 1 },
            "expiry hides gauge without inventing unknown frames or discarding history");
        Check(waiting.Tiles.Length == 3 && expired.Tiles.Length == 6 && expired.Tiles[3] is { Id: "level-pace", Value: null }
            && expired.Tiles[5] is { Id: "recent-pace", Title: "Recent pace (60 s)", Value: null, Detail: "Needs 10 s of readings in the last 60 s" }
            && expired.Tiles[4] is { Id: "time-to-level", Value: null, Detail: "Needs a pace" }, "pace tiles only for XP watches, unknown until warm-up");
        var paced = Overview.LiveBar("xp.fill", 6000, 3, 3, 400, rested: false, rises: 1, pace: new(1000, 14400, 1_830_000_000_000));
        Check(paced.Tiles[3] is { Value: "10.00% / h", Detail: "Confirmed bar rises per active hour | 30:30 active" }
            && paced.Tiles[4] is { Value: "4 h 00 min", Detail: "Estimate at this watch's pace" }, "pace and estimate labelled");
        Check(Overview.LiveBar("xp.fill", 6000, 3, 3, 400, rises: 0, pace: new(0, null, 20_000_000_000)).Tiles[4].Detail == "No confirmed movement yet",
            "zero pace never estimates");
        var tracker = new BarPaceTracker(1_000_000_000, 10_000_000_000);
        var pg = Guid.NewGuid();
        BarObservation At(ulong ms, ushort bp, bool rested = false) => new("xp.fill", new(pg, ms), ms * 1_000_000, bp, rested);
        for (ulong t = 1000; t <= 11000; t += 500) tracker.Observe(At(t, 4000));
        Check(tracker.Current(4000) is { BasisPointsPerHour: 0, EtaSeconds: null, ActiveNs: 10_000_000_000 }, "continuous time counted, no gain");
        tracker.Observe(At(13000, 4000));
        Check(tracker.Current(4000).ActiveNs == 10_000_000_000, "gap beyond lifetime adds no time");
        tracker.Observe(At(13500, 4000, true));
        Check(tracker.Current(4000).ActiveNs == 10_000_000_000, "mode switch adds no time");
        tracker.Observe(At(14000, 4000, true));
        tracker.Add(new(At(14000, 4000, true), At(14100, 4000, true), At(14200, 4100, true), At(14300, 4100, true)));
        Check(tracker.Current(4100) is { BasisPointsPerHour: var r, EtaSeconds: var e } && Math.Abs(r!.Value - 34285.714) < 0.01
            && Math.Abs(e!.Value - 5900 / r.Value * 3600) < 0.001 && tracker.Current(null).EtaSeconds == null, "rate from confirmed gain over active time");
        tracker.Observe(At(14500, 100, true));
        Check(tracker.Current(100) is { BasisPointsPerHour: null, EtaSeconds: null, Checking: true }
            && Overview.LiveBar("xp.fill", 100, 1, 1, 1, rises: 1, pace: tracker.Current(100)).Tiles[3].Detail.StartsWith("Paused: checking"),
            "one lower reading suspends the pace, labelled");
        tracker.Observe(At(15000, 100, true)); tracker.Observe(At(15500, 150, true));
        Check(tracker.Current(150) is { BasisPointsPerHour: null, Checking: false, ActiveNs: 1_000_000_000 }, "three consistent lower readings confirm a rollover; warm-up restarts from the drop");
        tracker.Break(); tracker.Observe(At(16000, 150, true));
        Check(tracker.Current(150).ActiveNs == 1_000_000_000, "break adds no time");
        Check(tracker.Ledger.Summary(LedgerSignal.XpBarBasisPoints, tracker.Source) is
            { Events: 1, Total: 100, SinceBaseline: 0, Baselines: 1, Gaps: 3, Duplicates: 0, Rejected: 0 },
            "rise, time gap, mode switch, rollover and break all land in the ledger");

        // P17.01 ledger: multiplicity, identity, scope, bounds.
        Check(Marshal.SizeOf<LedgerEntry>() == 40 && Marshal.SizeOf<LedgerSummary>() == 56, "ledger layout matches the C ABI");
        var ledger = new ObservedLedger(4);
        var w1 = ledger.NewSource();
        var w2 = ledger.NewSource();
        LedgerEntry Gain(ulong src, ulong frame, long bp) => new(src, frame, frame * 1000, bp, LedgerSignal.XpBarBasisPoints, LedgerKind.Gain);
        ledger.Append(Gain(w1, 10, 92));
        ledger.Append(Gain(w1, 20, 92));
        ledger.Append(Gain(w1, 20, 92));
        ledger.Append(Gain(w2, 10, 50));
        Check(ledger.Summary(LedgerSignal.XpBarBasisPoints, w1) is { Events: 2, Duplicates: 1, Total: 184 }, "identical rises at different frames both count, a repeat does not");
        Check(ledger.Summary(LedgerSignal.XpBarBasisPoints) is { Events: 3, Total: 234 } && w1 != w2, "watches are separate sources; session total aggregates");
        Check(ledger.Summary(99).Events == 0, "signals never mix");
        Check(!ledger.Append(Gain(w2, 11, 1)) && ledger.Overflowed && ledger.Count == 4, "full ledger refuses and reports overflow");

        // Review finding 5: cached summaries equal full reconciliation after every append.
        var mixed = new ObservedLedger(4096);
        var sources = new[] { mixed.NewSource(), mixed.NewSource() };
        var rng = new Random(17);
        var frames = new ulong[3];
        var agree = true;
        for (var i = 0; i < 2000 && agree; i++)
        {
            var s = rng.Next(2);
            var kind = (LedgerKind)(1 + rng.Next(3));
            var repeat = rng.Next(5) == 0 && frames[s] > 0;
            var frame = repeat ? frames[s] : ++frames[s];
            mixed.Append(new(sources[s], frame, frame * 1000, kind == LedgerKind.Gain ? rng.Next(1, 200) : 0, LedgerSignal.XpBarBasisPoints, kind));
            foreach (var scope in new ulong[] { 0, sources[0], sources[1] })
                agree &= mixed.Summary(LedgerSignal.XpBarBasisPoints, scope) == mixed.Recompute(LedgerSignal.XpBarBasisPoints, scope)
                    && mixed.Summary(LedgerSignal.XpBarBasisPoints, scope) == mixed.Recompute(LedgerSignal.XpBarBasisPoints, scope);
        }
        Check(agree && mixed.Summary(LedgerSignal.XpBarBasisPoints) is { Duplicates: > 0, Baselines: > 0, Gaps: > 0 }, "cached summary matches full reconciliation after each of 2000 appends");
        var atCapacity = new ObservedLedger();
        var big = atCapacity.NewSource();
        for (ulong f = 1; atCapacity.Append(new(big, f, f, 1, LedgerSignal.XpBarBasisPoints, LedgerKind.Gain)); f++) { }
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var reference = atCapacity.Recompute(LedgerSignal.XpBarBasisPoints, big);
        var fullMs = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        var same = true;
        for (var i = 0; i < 10_000; i++) same &= atCapacity.Summary(LedgerSignal.XpBarBasisPoints, big) == reference;
        var cachedMs = timer.Elapsed.TotalMilliseconds;
        Console.WriteLine(FormattableString.Invariant($"Ledger at capacity ({atCapacity.Count}): full reconcile {fullMs:0.00} ms, 10000 cached reads {cachedMs:0.00} ms"));
        Check(same && atCapacity.Overflowed && reference.Total == ObservedLedger.DefaultCapacity && cachedMs < fullMs * 10,
            "repeated reads at capacity cost less than ten full reconciliations");

        // Rollover during unknown frames restarts the pace; shared ledger, own source.
        var shared = new ObservedLedger();
        var rolled = new BarPaceTracker(1_000_000_000, 0, shared);
        var other = new BarPaceTracker(1_000_000_000, 0, shared);
        for (ulong t = 1000; t <= 3000; t += 500) rolled.Observe(At(t, 9000));
        rolled.Observe(At(3500, 9500)); rolled.Observe(At(4000, 9500));
        rolled.Add(new(At(2500, 9000), At(3000, 9000), At(3500, 9500), At(4000, 9500)));
        rolled.Break();
        rolled.Observe(At(5000, 300));
        Check(rolled.Current(300).Checking, "a lower reading after a gap is only pending");
        rolled.Observe(At(5500, 300)); rolled.Observe(At(6000, 300));
        Check(rolled.Current(300) is { BasisPointsPerHour: 0, ActiveNs: 1_000_000_000, Checking: false } && other.Source != rolled.Source
            && shared.Summary(LedgerSignal.XpBarBasisPoints) is { Total: 500, Baselines: 1, Rejected: 0 }, "rollover across a break restarts the baseline, history keeps the gain");
        // Audit P16.03: 40% -> 39% -> 40% keeps the warmed-up estimate and the rebound is not a gain.
        var flicker = new BarPaceTracker(1_000_000_000, 0);
        for (ulong t = 1000; t <= 4000; t += 500) flicker.Observe(At(t, 3900));
        flicker.Observe(At(4500, 4000)); flicker.Observe(At(5000, 4000));
        flicker.Add(new(At(3500, 3900), At(4000, 3900), At(4500, 4000), At(5000, 4000)));
        var before = flicker.Current(4000);
        flicker.Observe(At(5500, 3900)); flicker.Observe(At(6000, 3900));
        Check(flicker.Current(3900).Checking, "two low frames are still pending");
        flicker.Observe(At(6500, 4000)); flicker.Observe(At(7000, 4000));
        Check(!flicker.Add(new(At(5500, 3900), At(6000, 3900), At(6500, 4000), At(7000, 4000))), "a rebound rise adds no progress");
        Check(flicker.Current(4000) is { Checking: false, ActiveNs: 6_000_000_000, BasisPointsPerHour: var fr } && fr == 100 * 3600.0 / 6
            && before.ActiveNs == 4_000_000_000
            && flicker.Ledger.Summary(LedgerSignal.XpBarBasisPoints, flicker.Source) is { Events: 1, Total: 100, Baselines: 0 },
            "isolated drop cancelled: baseline and time kept, rebound credits nothing");
        // A rise that only re-covers already credited ground adds only the new part.
        flicker.Observe(At(7500, 3950)); flicker.Observe(At(8000, 3950)); flicker.Observe(At(8500, 4050)); flicker.Observe(At(9000, 4050));
        Check(flicker.Add(new(At(7500, 3950), At(8000, 3950), At(8500, 4050), At(9000, 4050))), "a rise past the high adds progress");
        Check(flicker.Ledger.Summary(LedgerSignal.XpBarBasisPoints, flicker.Source).Total == 150, "partial rebound credits only above the high mark");
        // A further fall restarts the evidence; the confirmed level is the last fall.
        var falls = new BarPaceTracker(1_000_000_000, 0);
        foreach (var (t, bp) in new (ulong, ushort)[] { (1000, 4000), (1500, 3000), (2000, 3000), (2500, 2000), (3000, 2000) })
            falls.Observe(At(t, bp));
        Check(falls.Current(2000).Checking, "falling again restarts the count");
        falls.Observe(At(3500, 2000));
        Check(!falls.Current(2000).Checking && falls.Ledger.Summary(LedgerSignal.XpBarBasisPoints, falls.Source).Baselines == 1, "one baseline after consistent evidence");
        var full = new BarPaceTracker(1_000_000_000, 0, new ObservedLedger(1));
        for (ulong t = 1000; t <= 2000; t += 500) full.Observe(At(t, 4000));
        full.Break(); full.Observe(At(2500, 4000)); full.Observe(At(3000, 4000)); full.Break();
        Check(full.Ledger.Overflowed && full.Current(4000).BasisPointsPerHour == null, "incomplete ledger never reports a pace");
        var defaults = new BarPaceTracker(1_000_000_000);
        for (ulong t = 1000; t <= 20000; t += 500) defaults.Observe(At(t, 6611));
        defaults.Add(new(At(1, 6611), At(2, 6611), At(3, 6998), At(4, 6998)));
        Check(defaults.Current(6998) is { BasisPointsPerHour: null, EtaSeconds: null } && BarPaceTracker.DefaultWarmupNs == 300_000_000_000,
            "one live-sized step in 19 s does not become a pace");
        // P16.03 rolling pace: 60 s window, 10 s covered warm-up, active vs elapsed denominators, level scope.
        const ulong Sec = 1_000_000_000;
        var recent = new BarPaceTracker(1_000_000_000, 0);
        for (ulong t = 1000; t <= 10500; t += 500) recent.Observe(At(t, 4000));
        Check(recent.Recent(10_500 * 1_000_000UL) is { ActivePerHour: null, CoveredNs: 0, Checking: false }, "under 10 s covered: no recent pace");
        for (ulong t = 11000; t <= 30000; t += 500) recent.Observe(At(t, 4000));
        recent.Observe(At(30500, 4100)); recent.Observe(At(31000, 4100));
        recent.Add(new(At(29500, 4000), At(30000, 4000), At(30500, 4100), At(31000, 4100)));
        Check(recent.Recent(31 * Sec) is { ActivePerHour: 12000, ElapsedPerHour: 12000, CoveredNs: 30 * Sec },
            "window clamped to the watch start: 1% in 30 s");
        recent.Break();
        for (ulong t = 41000; t <= 71000; t += 500) recent.Observe(At(t, 4100));
        Check(recent.Recent(71 * Sec) is { ActivePerHour: 7200, ElapsedPerHour: 6000, CoveredNs: 50 * Sec },
            "a 10 s gap lowers covered time, not the gain; elapsed rate counts the gap");
        Check(recent.Recent(92 * Sec) is { ActivePerHour: 0, CoveredNs: 30 * Sec } && recent.Recent(200 * Sec).ActivePerHour == null,
            "the gain leaves the window; coverage older than the window is unavailable, never an old rate");
        Check(recent.Recent(71 * Sec, 15 * 60 * Sec) is { ActivePerHour: 6000, WindowNs: 900 * Sec }
            && recent.Recent(71 * Sec, ulong.MaxValue).WindowNs == BarPaceTracker.MaxRollingWindowNs, "window is selectable up to 15 min");
        recent.Observe(At(71500, 200));
        Check(recent.Recent(72 * Sec) is { Checking: true, ActivePerHour: null }, "a pending lower reading pauses the recent pace");
        recent.Observe(At(72000, 200)); recent.Observe(At(72500, 200));
        Check(recent.LastRollover is ({ BasisPoints: 4100 }, { BasisPoints: 200, CaptureNs: 71_500_000_000 })
            && recent.Recent(72_500_000_000).ActivePerHour == null, "confirmed restart scopes the window to the new level");
        for (ulong t = 73000; t <= 82000; t += 500) recent.Observe(At(t, 200));
        Check(recent.Recent(82 * Sec) is { ActivePerHour: 0, CoveredNs: 10_500_000_000 }, "the old level's gain is never in the new level's rate");

        // P32.03 measured chart: minute k of the watch is the 60 s pace ending at origin + k min.
        var minutes = new BarPaceTracker(1_000_000_000, 0);
        const ulong origin = Sec;
        Check(minutes.RecentChart(30 * Sec, origin) == null, "no chart before the first complete minute");
        for (ulong t = 1000; t <= 125000; t += 500) minutes.Observe(At(t, t < 31000 ? (ushort)4000 : t < 100000 ? (ushort)4100 : (ushort)4150));
        minutes.Add(new(At(29500, 4000), At(30000, 4000), At(30500, 4100), At(31000, 4100)));
        minutes.Add(new(At(98500, 4100), At(99000, 4100), At(99500, 4150), At(100000, 4150)));
        minutes.Break();
        for (ulong t = 190000; t <= 400000; t += 500) minutes.Observe(At(t, 4150));
        var paceChart = minutes.RecentChart(400 * Sec, origin);
        Check(paceChart is { Span: 6, StartSeconds: 60, StepSeconds: 60, Name: "Recent pace by minute" } c
            && c.Series[0].Points is [60, 30, null, 0, 0, 0] && c.Series[1].Points is [60, 30, null, 0, 0, 0]
            && c.SharedMax >= 60 && c.TimeLabel(0) == "1 min" && c.Series[0].PointLabel(2, System.Globalization.CultureInfo.InvariantCulture).Contains("gap"),
            $"1% then 0.5% per minute, a minute with 4 s of coverage is a gap, covered minutes without gains are zero ({string.Join(",", paceChart?.Series[0].Points ?? [])})");
        Check(ReferenceEquals(paceChart, minutes.RecentChart(419 * Sec, origin)) && !ReferenceEquals(paceChart, minutes.RecentChart(421 * Sec, origin)),
            "the chart object is reused until a minute completes");
        Check(minutes.RecentChart(400 * Sec, origin, 300 * Sec)?.Series[0].Points[^1] is double five && Math.Abs(five - 50.0 * 3600 / 235 / 100) < 0.001,
            "the window is selectable; longer windows smooth over the gap");
        for (ulong t = 400500; t <= 1_100_000; t += 500) minutes.Observe(At(t, 4150));
        Check(minutes.RecentChart(1100 * Sec, origin) is { Span: BarPaceTracker.ChartPoints, StartSeconds: 240 } latest
            && latest.Series[0].Points.All(p => p == 0), "at most 15 minutes; older coverage has aged out");
        minutes.Observe(At(1_100_500, 100));
        Check(minutes.RecentChart(1101 * Sec, origin) == null, "a pending lower reading hides the chart");
        minutes.Observe(At(1_101_000, 100)); minutes.Observe(At(1_101_500, 100));
        for (ulong t = 1_102_000; t <= 1_190_000; t += 500) minutes.Observe(At(t, 100));
        Check(minutes.RecentChart(1190 * Sec, origin) is { } restarted && restarted.Series[0].Points[^1] == 0
            && restarted.Series[0].Points.Take(13).All(p => p == null), "after a restart, minutes before the new level are gaps");
        var overflowed = new BarPaceTracker(1_000_000_000, 0, new ObservedLedger(1));
        for (ulong t = 1000; t <= 100000; t += 500) overflowed.Observe(At(t, t < 50000 ? (ushort)4000 : t < 80000 ? (ushort)4100 : (ushort)4200));
        overflowed.Add(new(At(49000, 4000), At(49500, 4000), At(50000, 4100), At(50500, 4100)));
        overflowed.Add(new(At(79000, 4100), At(79500, 4100), At(80000, 4200), At(80500, 4200)));
        Check(overflowed.Ledger.Overflowed && overflowed.RecentChart(100 * Sec, origin) == null, "ledger overflow hides the chart");
        Check(recent.Ledger.Summary(LedgerSignal.XpBarBasisPoints, recent.Source) is { Total: 100, Baselines: 1 }, "ledger keeps the total");
        var recentTile = Overview.RecentTile(new(7200, 6000, 50 * Sec, 60 * Sec));
        Check(recentTile is { Value: "72.00% / h", Detail: "Per active hour, 50 s covered | 60.00% / h counting gaps", Source: Provenance.Live }
            && Overview.RecentTile(new(null, null, 0, 900 * Sec)) is { Title: "Recent pace (15 min)", Value: null }
            && Overview.RecentTile(new(null, null, 0, 60 * Sec, true)).Detail == "Paused: checking a lower reading", "recent pace tile labels both denominators");
        var full2 = new BarPaceTracker(1_000_000_000, 0, new ObservedLedger(1));
        for (ulong t = 1000; t <= 20000; t += 500) full2.Observe(At(t, 4000));
        full2.Break(); full2.Observe(At(21000, 4000)); full2.Observe(At(21500, 4000)); full2.Break();
        Check(full2.Ledger.Overflowed && full2.Recent(21 * Sec).ActivePerHour == null, "incomplete ledger never reports a recent pace");

        var generation = Guid.NewGuid();
        BarObservation Point(ulong id, ushort bp) => new("xp.fill", new(generation, id), id * 500_000_000, bp, false);
        var entry = new TimelineEntry(1, "Rise", new(Point(2, 916), Point(3, 916), Point(4, 1008), Point(5, 1008)), 65_000_000_000);
        Check(entry.TimeLabel == "1:05" && entry.HasEvidence && entry.EvidenceTitle == "Normal XP evidence"
            && entry.Evidence!.Split(Environment.NewLine).Length == 4 && entry.Evidence.StartsWith("+0 ms  |  9.16%  |  #2")
            && entry.Evidence.EndsWith("+1500 ms  |  10.08%  |  #5"), "relative time and all four measured positions");
        Check(new TimelineEntry(5, "Sample") is { HasEvidence: false, TimeLabel: "5 min", Evidence: null }, "no synthetic rise evidence");

        // Sample: every value labelled, deterministic, same cards as empty.
        var sample = Overview.Sample();
        Check(sample.IsSample && sample.Banner.StartsWith("SAMPLE DATA") && sample.Banner.Contains("Nothing here was observed"), "sample banner");
        Check(sample.Tiles.All(t => t.Source == Provenance.Sample && t.Value is not null && t.SourceLabel == "SAMPLE" && t.AutomationName.EndsWith("SAMPLE")), "every sample tile labelled");
        Check(sample.Tiles.Select(t => t.Id).SequenceEqual(empty.Tiles.Select(t => t.Id)), "sample and empty share cards");
        var again = Overview.Sample();
        Check(sample.Chart!.Series.Zip(again.Chart!.Series).All(p => p.First.Points.SequenceEqual(p.Second.Points)), "sample is deterministic");
        Check(!Overview.Sample(2).Chart!.Series[0].Points.SequenceEqual(sample.Chart.Series[0].Points), "seed changes values");

        // P32 chart contract: EXP, gold and drops on a common time axis with distinct units and real gaps.
        var chart = sample.Chart;
        Check(chart.Series.Select(s => s.Id).SequenceEqual(["exp", "gold", "drops"]), "default series order");
        Check(chart.Series.Select(s => s.Unit).Distinct().Count() == 3, "independent unit axes");
        Check(chart.Series.All(s => s.Points.Length == chart.Span) && chart.Span == 15, "15-minute span, one point per minute");
        Check(chart.Series.All(s => s.Points[6] is null && s.Points[7] is null), "gap is null, not zero");
        Check(chart.Series.All(s => s.Points.Where(p => p is not null).All(p => p > 0 && double.IsFinite(p!.Value))), "known points are positive and finite");
        Check(chart.Series.Length <= RateChart.MaxSeries && chart.Span <= RateChart.MaxPoints, "chart bounded");
        Check(sample.Timeline.Select(e => e.Minute).SequenceEqual(sample.Timeline.Select(e => e.Minute).Order())
              && sample.Timeline.All(e => e.Minute >= 0 && e.Minute < chart.Span), "timeline ordered inside the span");

        // Axis maths.
        (double?[] Values, double Expected)[] nice =
        [
            ([], 1), ([null, null], 1), ([0, -5], 1), ([double.NaN, 3], 5), ([1], 1), ([1.01], 2), ([2], 2),
            ([2.1], 2.5), ([2.6], 5), ([7], 10), ([42_000, null, 51_000], 100_000), ([0.03], 0.05), ([250], 250),
            ([double.PositiveInfinity, 9], 10),
        ];
        foreach (var (values, expected) in nice)
        {
            var got = ChartScale.NiceMax(values);
            Check(Math.Abs(got - expected) < 1e-9 * Math.Max(1, expected), $"NiceMax [{string.Join(",", values)}] = {got}, expected {expected}");
        }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        Check(ChartScale.Label(42_000, inv) == "42k" && ChartScale.Label(1_500_000, inv) == "1.5M" && ChartScale.Label(12.5, inv) == "12.5" && ChartScale.Label(0, inv) == "0", "axis labels");
        Check(ChartScale.Label(1_500_000, System.Globalization.CultureInfo.GetCultureInfo("sl-SI")) == "1,5M", "axis labels follow culture");
        var runs = ChartScale.Runs([1, 2, null, 4, null, null, 6, 7, 8, double.NaN]);
        Check(runs.Count == 3 && runs[0] is (0, [1, 2]) && runs[1] is (3, [4]) && runs[2] is (6, [6, 7, 8]), "runs split at gaps and never bridge");
        Check(ChartScale.Runs([null, null]).Count == 0 && ChartScale.Runs([]).Count == 0, "all-gap series draws nothing");

        // View model: opt-in, reversible, ignored after shutdown.
        var vm = new ShellViewModel(new NoWindows(), new NoDemos(), new Inline());
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Check(!vm.ShowSample && vm.Overview == Overview.Empty, "starts without sample data");
        vm.ShowSample = true;
        Check(vm.ShowSample && vm.Overview.IsSample && changed.Contains("Overview") && changed.Contains("ShowSample"), "sample on");
        changed.Clear();
        vm.ShowSample = true;
        Check(changed.Count == 0, "repeated toggle is a no-op");
        vm.ShowSample = false;
        Check(!vm.ShowSample && vm.Overview == Overview.Empty, "sample off restores empty dashboard");
        vm.Dispose();
        vm.ShowSample = true;
        Check(!vm.ShowSample, "closed shell ignores toggle");
        return count;
    }
}
