using System.Threading.Channels;
using AnalyzerII.Core.History;
using AnalyzerII.Core.Ledger;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;

namespace AnalyzerII.Core.Shell;

internal sealed class CombatDashboard
{
    private CombatTotals? displayed;
    private RateChart? history;

    private static string Session(CombatTotals t, LedgerSummary? awards, bool awardsComplete)
    {
        var read = awards is { } a ? $"\nXP read this watch: {(a.Events > 0 ? a.Total.ToString("N0") : "\u2014")} in {a.Events} awards, in or out of fights."
            + (awardsComplete ? "" : " Incomplete: the session ledger is full, later awards were not recorded.") : "";
        if (t.Count == 0) return "Watch totals start once a fight settles." + read;
        static string Read(long amount) => amount > 0 ? amount.ToString("N0") : "\u2014";
        return $"Settled this watch: {t.Count} fights ({t.Partial} joined late or interrupted), {t.DurationNs / 1e9:0.#} s in combat."
            + $"\n{t.Kills} kills seen | {Read(t.Xp)} XP attributed"
            + $"\n{Read(t.Dealt)} dealt ({t.HitsDealt} hits, {t.Crits} critical) | {Read(t.Taken)} taken ({t.HitsTaken} hits) | {t.Unread} unread" + read;
    }

    private static RateChart? History(CombatTracker tracker)
    {
        if (tracker.Totals.Count == 0) return null;
        var fights = tracker.Fights.TakeLast(12).ToArray();
        RateSeries Series(string id, string label, Func<FightSummary, long?> read)
        {
            var points = fights.Select(read).ToArray();
            return new(id, label, "damage", [.. points.Select(n => (double?)n)],
                [.. points.Select(n => n?.ToString("N0"))]);
        }
        RateSeries[] series =
        [
            Series("combat-dealt", "Dealt", f => f.HitsDealt > 0 ? f.DamageDealt : null),
            Series("combat-taken", "Taken", f => f.HitsTaken > 0 ? f.DamageTaken : null)
        ];
        return new RateChart(fights.Length, series, SharedMax: ChartScale.NiceMax(series.SelectMany(s => s.Points)),
            Name: "Observed damage by fight") { FirstFight = tracker.Totals.Count - fights.Length + 1 };
    }

    public OverviewSnapshot Render(CombatTracker tracker, string? name, int? level, ulong origin, bool fresh,
        PlayerResourceWatch? resources = null, LedgerSummary? awards = null, IEnumerable<(ulong At, string Text)>? notes = null, bool awardsComplete = true)
    {
        // Totals are replaced once per settlement. Keep the same WPF chart during HUD refreshes.
        if (!ReferenceEquals(displayed, tracker.Totals))
        {
            displayed = tracker.Totals;
            history = History(tracker);
        }
        var s = fresh ? tracker.Last : null;
        var fight = tracker.DisplayFight;
        var phase = tracker.InFight ? "Current fight" : tracker.Settling ? "Settling fight" : "Last fight";
        if (tracker.InFight && s?.PlayerInCombat != true) fight = null;
        static string? Percent(ushort? bp) => bp is null ? null : $"{bp / 100m:0.##}%";
        static OverviewTile Card(string id, string title, string? value, string detail) =>
            new(id, title, value, detail, Provenance.Live, "P17");
        var target = s?.TargetShown switch { false => "None", true => name ?? "Selected", _ => null };
        var description = s?.TargetShown == true ? $"{s.Reaction?.ToString() ?? "Unknown"} · Lv {level?.ToString() ?? "?"}" : "Target frame";
        string Bar(PlayerResource r) => resources?.LowBp(r) is ushort low
            ? fresh && resources.IsLow(r) ? $"LOW ? at or below {low / 100}%" : $"Player bar fill ? low at {low / 100}%"
            : "Player bar fill";
        var fights = tracker.Fights.TakeLast(8).Select(f => (At: f.EndNs, Entry: new TimelineEntry(0,
            $"{f.Target.Name ?? "Fight"} · {f.DurationSeconds:0.#} s · {f.Kills} kills · " +
            $"{(f.HitsDealt > 0 ? f.DamageDealt.ToString() : "—")} dealt · {(f.Xp > 0 ? f.Xp.ToString() : "—")} XP" +
            (f.JoinedInProgress ? " · joined late" : "") + (f.End == FightEnd.EvidenceLost ? " · lost signal" : ""),
            ElapsedNs: f.EndNs >= origin ? f.EndNs - origin : 0)));
        // Low and recovered bars interleave with settled fights by capture time.
        var lows = (resources?.Log ?? Array.Empty<ResourceChange>()).TakeLast(8).Select(c => (At: c.AtNs, Entry: new TimelineEntry(0,
            PlayerResourceWatch.Describe(c), ElapsedNs: c.AtNs >= origin ? c.AtNs - origin : 0)));
        var other = (notes ?? []).TakeLast(8).Select(n => (n.At, Entry: new TimelineEntry(0, n.Text, ElapsedNs: n.At >= origin ? n.At - origin : 0)));
        var timeline = fights.Concat(lows).Concat(other).OrderByDescending(e => e.At).Take(8).Select(e => e.Entry).ToArray();
        var levelDetail = tracker.LastLevelKind switch
        {
            LevelKind.Reached => "Reached during this watch",
            LevelKind.Baseline => "Baseline at watch start",
            LevelKind.Rebaseline => "New baseline after a gap",
            LevelKind.Correction => "Badge reread",
            _ => "Last confirmed badge"
        };
        return new(Provenance.Live, $"LIVE | Combat · {phase} · Read hits only; damage and DPS may undercount. Missing XP is unknown.",
        [
            Card("combat", "Combat", s?.PlayerInCombat switch { true => "In combat", false => "Idle", _ => null }, $"{tracker.Totals.Count} settled fights"),
            Card("health", "Health", Percent(s?.PlayerHealthBp), Bar(PlayerResource.Health)),
            Card("mana", "Mana", Percent(s?.PlayerManaBp), Bar(PlayerResource.Mana)),
            Card("level", "Level", s?.PlayerHealthBp != null ? tracker.PlayerLevel?.ToString() : null, levelDetail),
            Card("target", "Target (last read)", target, description),
            Card("target-health", "Target health", s?.TargetDead == true ? "Dead" : Percent(s?.TargetHealthBp), "Target bar fill"),
            Card("dealt", "Damage dealt", fight is { HitsDealt: > 0 } ? fight.DamageDealt.ToString() : null,
                fight == null ? phase : $"{fight.HitsDealt} hits · {fight.Crits} crits"),
            Card("taken", "Damage taken", fight is { HitsTaken: > 0 } ? fight.DamageTaken.ToString() : null, phase),
            Card("dps", "Observed DPS", fight is { HitsDealt: > 0 } ? fight.Dps?.ToString("N1") : null,
                fight == null ? phase : $"{fight.DurationSeconds:0.#} s · {fight.UnreadHits} unread"),
            Card("kills", "Kills seen", fight?.Kills.ToString(), phase),
            Card("fight-xp", "XP observed", fight is { Xp: > 0 } ? fight.Xp.ToString() : null, phase)
        ], null, timeline)
        {
            DamageHistory = history,
            CombatDetail = (s == null ? "Waiting for fresh unit frames." : "Health and mana are bar percentages, not points.")
                + "\n\n" + (fight == null ? "No confirmed fight to display." :
                    $"{phase}: {fight.Target.Name ?? "unknown target"} | {fight.DurationSeconds:0.#} s" +
                    (fight.JoinedInProgress ? " | joined in progress" : "") +
                    $"\n{fight.HitsDealt} hits dealt | {fight.Crits} critical | {fight.HitsTaken} hits taken | {fight.UnreadHits} unread")
                + "\n\n" + Session(tracker.Totals, awards, awardsComplete)
                + "\n\nLate hits and XP may update the fight for eight seconds. Activity lists up to eight settled fights."
        };
    }
}

public sealed partial class ShellViewModel
{
    private sealed record CombatPlan(HudReader Reader, LiveCrop Text, ulong Lifetime, Func<CancellationToken, Task<OcrPreviewClient>> Start);
    private sealed class CombatSession
    {
        public readonly CombatDashboard Dashboard = new();
        public readonly PlayerResourceWatch Resources = new();
        public ulong AwardSource;
        public bool Finished;
        // Captured at approval: a later edit of the label never relabels a running watch.
        public string? Character;
        public string? Profile;
        public ulong OriginNs;
        /// Level and other typed watch events for Activity, consumed once from each HUD result.
        public readonly Queue<(ulong At, string Text)> Notes = new();
        public void Note(ulong at, string text) { Notes.Enqueue((at, text)); if (Notes.Count > 32) Notes.Dequeue(); }
        public readonly CancellationTokenSource Stop = new();
        public readonly Channel<WindowStatus> Frames = Channel.CreateBounded<WindowStatus>(1);
        public CaptureIdentity? Last;
        public ulong Stamp;
    }
    private CombatPlan? combatProposal;
    private CombatSession? combat;

    public async Task ReviewCombatAsync(string scale, Func<LayoutTarget, string, ProfileResolution> resolve,
        Func<CancellationToken, Task<OcrPreviewClient>> start)
    {
        HidePreview();
        if (!CanPreview || SelectedSection.Id != "overview" || SelectedProfile is not string profile
            || clientWidth != 3840 || clientHeight != 2036 || scale != "100")
        {
            ReadingNote = "Combat needs an exact 3840 x 2036 HUD profile at 100% UI scale.";
            return;
        }
        using var job = reading = new CancellationTokenSource();
        var target = new LayoutTarget(3840, 2036, 100);
        HudReader? reader = null;
        try
        {
            ReadingNote = "Checking combat calibration...";
            var resolved = await Task.Run(() => resolve(target, profile), job.Token);
            if (job != reading || closed || !CanPreview) return;
            ReadingNote = "Choose an exact live HUD profile with enabled player and target detectors.";
            if (resolved.Layout?.Target != target || resolved.Profile is not { } json) return;
            var detectors = json.GetProperty("detectors").EnumerateArray().Where(d => d.GetProperty("enabled").GetBoolean()
                && HudReader.Known.Contains(d.GetProperty("id").GetString())).ToArray();
            if (detectors.Length != HudReader.Known.Length) return;
            var lifetime = detectors.Min(d => d.GetProperty("staleAfterMs").GetUInt64()) * 1_000_000UL;
            reader = await Task.Run(() => HudReader.Prepare(resolved), job.Token);
            if (reader == null || job != reading || closed || !CanPreview) return;
            var text = LiveCrop.AnalysisField(HudCalibration.Measured4K.DealtArea, clientWidth, clientHeight)!;
            static string Bounds(LiveCrop c) => $"{c.Region.Width} x {c.Region.Height} px at {c.Region.X}, {c.Region.Y}";
            ReadingNote = $"{profile}: units {Bounds(reader.Crop)}; damage and XP {Bounds(text)}. Local OCR: levels, target name and floating numbers. Not capturing yet.";
            combatProposal = new(reader, text, lifetime, start);
            reader = null;
            Raise(nameof(CanApproveBar));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (job == reading) ReadingNote = "Could not prepare combat profile.";
        }
        finally { reader?.Dispose(); if (job == reading) reading = null; }
    }

    private void StartCombat(CombatPlan plan)
    {
        if (!CombatHistoryStore.TryLabel(CharacterLabel, out var character))
        {
            ReadingNote = $"Character label: up to {CombatHistoryStore.MaxLabelLength} letters, digits, spaces and - ' . _ (or leave it empty).";
            return;
        }
        combatProposal = null;
        Raise(nameof(CanApproveBar));
        plan.Reader.Crop.CombatPoll = plan.Text.CombatPoll = true;
        var session = combat = new CombatSession { AwardSource = SessionLedger.NewSource(), Character = character, Profile = SelectedProfile };
        ReadingNote = "Starting local combat OCR...";
        Overview = session.Dashboard.Render(new(), null, null, 0, false);
        OcrRetirement = RunCombatAsync(session, plan, OcrRetirement);
    }

    private void OfferCombat(WindowStatus frame)
    {
        if (combat is not { } session || frame.Identity is not { FrameId: > 0 } id || id.Generation == Guid.Empty) return;
        if (session.Last is { } last)
        {
            if (id.Generation != last.Generation) { HidePreview(); return; }
            if (id.FrameId <= last.FrameId || frame.CaptureNs <= session.Stamp) return;
        }
        if (frame.CaptureNs > NumericPreview.NowNs) return;
        session.Last = id;
        session.Stamp = frame.CaptureNs;
        requestedCrop = null; // No more pixels until this observation has been analyzed.
        session.Frames.Writer.TryWrite(frame);
    }

    private async Task RunCombatAsync(CombatSession session, CombatPlan plan, Task previous)
    {
        var stop = session.Stop.Token;
        using var reader = plan.Reader;
        try
        {
            await previous;
            stop.ThrowIfCancellationRequested();
            await using var awards = new AwardWatch(plan.Text, new(0x800870, 32, 56), new(), plan.Start);
            await using var hud = new HudWatch(reader, HudCalibration.Measured4K, plan.Start, awards);
            await Task.Run(() => awards.ServiceAsync(stop), stop);
            stop.ThrowIfCancellationRequested();
            approvedAfterNs = session.OriginNs = NumericPreview.NowNs;
            PreviewNote = "Watching combat without preview.";
            ReadingNote = "Waiting for unit frames.";
            try
            {
                while (true)
                {
                    requestedCrop = hud.NextCrop();
                    var frame = await session.Frames.Reader.ReadAsync(stop);
                    if (NumericPreview.NowNs - frame.CaptureNs >= plan.Lifetime) continue;
                    var events = await Task.Run(() => hud.ObserveAsync(frame, stop), stop);
                    stop.ThrowIfCancellationRequested();
                    if (combat != session || closed) return;
                    // Dispatcher-owned session ledger: the worker never touches it.
                    foreach (var a in events.OfType<AwardRead>())
                        if (a.Value is uint xp && a.Sequence != 0)
                            SessionLedger.Append(new(session.AwardSource, a.Sequence, a.AtNs, xp, LedgerSignal.XpAwardPoints, LedgerKind.Gain));
                    var awardsRead = SessionLedger.Summary(LedgerSignal.XpAwardPoints, session.AwardSource);
                    foreach (var level in events.OfType<LevelChanged>())
                    {
                        session.Note(level.AtNs, Describe(level));
                        _ = NotifyLevelAsync(session, level, alerts?.Policy("levelUp") ?? AlertSettings.Default("levelUp"), plan.Lifetime);
                    }
                    if (hud.Tracker.Last is { } units) WatchResources(session, units, plan.Lifetime);
                    var stamp = hud.Tracker.Last?.CaptureNs ?? 0;
                    var deadline = stamp + plan.Lifetime;
                    var fresh = NumericPreview.NowNs < deadline;
                    Overview = session.Dashboard.Render(hud.Tracker, hud.TargetName, hud.TargetLevel, approvedAfterNs, fresh, session.Resources, awardsRead, session.Notes, !SessionLedger.Overflowed);
                    ReadingNote = $"Units: {hud.Snapshots} · Floating fields: {hud.TextFrames} · Unread awards: {awards.Unreadable}";
                    expiry?.Cancel();
                    if (fresh)
                    {
                        _ = ExpireCombatAsync(session, deadline, session.Dashboard.Render(hud.Tracker, null, null, approvedAfterNs, false, session.Resources, awardsRead, session.Notes, !SessionLedger.Overflowed));
                    }
                }
            }
            // Every exit (stop, switch, failure) closes this watch once, while its state is still in scope.
            finally { FinishCombat(session, hud, awards); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (combat == session)
            {
                CancelReading();
                ReadingNote = "Combat stopped. Check local OCR and calibration, then review again.";
            }
        }
        finally { session.Stop.Dispose(); }
    }

    private CombatWatchResult? lastCombatWatch;
    /// <summary>The previous combat watch, closed when it stopped. Never shown as live; a later
    /// watch replaces it only when that watch stops.</summary>
    public CombatWatchResult? LastCombatWatch { get => lastCombatWatch; private set => Set(ref lastCombatWatch, value); }

    private void FinishCombat(CombatSession session, HudWatch hud, AwardWatch awards)
    {
        if (session.Finished) return;
        session.Finished = true;
        // Readable awards were already appended when confirmed; End adds only unread ones and the
        // stopped fight. The old watch never republishes Overview.
        hud.End();
        var read = SessionLedger.Summary(LedgerSignal.XpAwardPoints, session.AwardSource);
        LastCombatWatch = new(hud.Tracker.Totals, [.. hud.Tracker.Fights], read.Total, read.Events, awards.Unreadable,
            !SessionLedger.Overflowed, NumericPreview.NowNs);
        // Live watches that saw unit frames only; demos and replays never reach this path.
        if (History is { Enabled: true } store && session.OriginNs != 0 && hud.Snapshots > 0)
            HistoryWrite = SaveHistoryAsync(store, CombatHistoryEntry.From(LastCombatWatch, session.Character, session.Profile,
                session.OriginNs, DateTimeOffset.UtcNow));
    }

    public CombatHistoryStore? History { get; }
    /// <summary>The last history write (tests and shutdown wait on it).</summary>
    public Task HistoryWrite { get; private set; } = Task.CompletedTask;
    private string characterLabel = "";
    /// <summary>The player's own name for the character in the next combat watch. Not verified (P34).</summary>
    public string CharacterLabel { get => characterLabel; set => Set(ref characterLabel, value ?? ""); }
    private string historyNote = "";
    public string HistoryNote { get => historyNote; private set => Set(ref historyNote, value); }

    private async Task SaveHistoryAsync(CombatHistoryStore store, CombatHistoryEntry entry)
    {
        await HistoryWrite; // One write at a time, in watch order.
        var problem = await Task.Run(() => store.Append(entry));
        HistoryNote = problem ?? $"Combat watch saved to local history as {(entry.Character is { } c ? $"\"{c}\"" : "no label")} (character unverified).";
    }

    internal static string Describe(LevelChanged c) => c.Kind switch
    {
        LevelKind.Baseline => $"Level {c.To} at watch start (baseline)",
        LevelKind.Reached => $"Level {c.To} reached",
        LevelKind.Rebaseline => $"Level {c.To} after a gap in observation (new baseline, no milestone)",
        _ => $"Level badge reread: {c.From} to {c.To} (no milestone)"
    };

    // Thresholds come from the saved alert policy on every frame; detection runs even when delivery is off.
    private void WatchResources(CombatSession session, HudSnapshot units, ulong lifetime)
    {
        AlertPolicy Policy(PlayerResource r) => alerts?.Policy(AlertSettings.ResourceId(r)) ?? AlertSettings.Default(AlertSettings.ResourceId(r));
        var health = Policy(PlayerResource.Health);
        var mana = Policy(PlayerResource.Mana);
        foreach (var change in session.Resources.Observe(units, LowResourceRule.For(PlayerResource.Health, health, lifetime),
                     LowResourceRule.For(PlayerResource.Mana, mana, lifetime)))
            _ = NotifyLowAsync(session, change, change.Resource == PlayerResource.Health ? health : mana, lifetime);
    }

    private async Task ExpireCombatAsync(CombatSession session, ulong deadline, OverviewSnapshot stale)
    {
        using var timer = expiry = new CancellationTokenSource();
        try
        {
            while (NumericPreview.NowNs is var now && now < deadline)
                await Task.Delay((int)((deadline - now + 999_999) / 1_000_000), timer.Token);
            if (combat == session && expiry == timer) Overview = stale;
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
        finally { if (expiry == timer) expiry = null; }
    }
}
