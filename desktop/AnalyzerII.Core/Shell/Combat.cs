namespace AnalyzerII.Core.Shell;

public enum TargetReaction { Hostile, Neutral, Friendly }

/// <summary>
/// Unit-frame evidence from one identified frame. Null is unknown, never zero or false: an
/// occluded, resized or absent panel reads null. TargetShown false means the player frame was
/// visible and the target frame was not (no target selected).
/// </summary>
public sealed record HudSnapshot(ulong FrameId, ulong CaptureNs)
{
    public ushort? PlayerHealthBp { get; init; }
    public ushort? PlayerManaBp { get; init; }
    public bool? PlayerInCombat { get; init; }
    public bool? TargetShown { get; init; }
    /// <summary>Zero only with the target's "Dead" text; an empty bar alone stays null.</summary>
    public ushort? TargetHealthBp { get; init; }
    public TargetReaction? Reaction { get; init; }
    public bool? TargetInCombat { get; init; }
    public bool? TargetDead { get; init; }
}

public enum HitKind
{
    /// <summary>White floating number above the target: physical (melee, ranged, auto attack).</summary>
    DealtPhysical,
    /// <summary>Yellow floating number above the target: spell or ability damage, periodic ticks.</summary>
    DealtSpell,
    /// <summary>Number on the player portrait: damage taken.</summary>
    Taken,
}

/// <summary>One floating number, counted once, identified by the frame where it first appeared.
/// Critical: drawn enlarged (at least 1.3x the calibrated glyph height).</summary>
public sealed record Hit(HitKind Kind, ulong FirstFrame, ulong FirstNs, uint Value, bool Critical);

/// <summary>What the target was, as read during the fight. Null fields were never read.</summary>
public sealed record FightTarget(string? Name, int? Level, TargetReaction? Reaction);

public enum FightEnd
{
    /// <summary>The player portrait showed idle again.</summary>
    LeftCombat,
    /// <summary>No combat reading for longer than the gap limit (occlusion, capture stopped).</summary>
    EvidenceLost,
    /// <summary>The watch stopped while the fight was open.</summary>
    Stopped,
}

/// <summary>
/// One fight from the first in-combat portrait to the first idle one. Totals cover only hits
/// that were read; <see cref="UnreadHits"/> were on screen but never read, so totals are a lower
/// bound when it is non-zero. JoinedInProgress: combat was already on at the first reading.
/// </summary>
public sealed record FightSummary(
    ulong StartFrame, ulong StartNs, ulong EndNs, FightEnd End, bool JoinedInProgress,
    FightTarget Target, int Kills,
    long DamageDealt, int HitsDealt, int Crits, long DamageTaken, int HitsTaken, int UnreadHits,
    ushort? HealthStartBp, ushort? HealthEndBp, ushort? ManaStartBp, ushort? ManaEndBp, long Xp)
{
    public double DurationSeconds => (EndNs - StartNs) / 1e9;
    /// <summary>Read damage per second of fight; null for fights under one second.</summary>
    public double? Dps => EndNs - StartNs >= 1_000_000_000UL ? DamageDealt / DurationSeconds : null;
}

/// Settled fights only. Missing observations contribute no amount, not evidence of zero.
public sealed record CombatTotals(long Count = 0, long Partial = 0, long Kills = 0, long Dealt = 0,
    long Taken = 0, long HitsDealt = 0, long HitsTaken = 0, long Crits = 0, long Unread = 0, long Xp = 0,
    ulong DurationNs = 0)
{
    internal CombatTotals Add(FightSummary f) => new(Count + 1,
        Partial + (f.JoinedInProgress || f.End != FightEnd.LeftCombat ? 1 : 0), Kills + f.Kills,
        Dealt + f.DamageDealt, Taken + f.DamageTaken, HitsDealt + f.HitsDealt, HitsTaken + f.HitsTaken,
        Crits + f.Crits, Unread + f.UnreadHits, Xp + f.Xp, DurationNs + (f.EndNs - f.StartNs));
}

/// <summary>One finished combat watch, closed once when it stopped: settled fights (an open one
/// ends as stopped and counts as partial), XP read into the session ledger and unread awards.
/// AwardsComplete is false when the session ledger refused entries, so XP read is a lower bound.</summary>
public sealed record CombatWatchResult(CombatTotals Totals, IReadOnlyList<FightSummary> Fights, long XpRead, ulong Awards,
    long UnreadAwards, bool AwardsComplete, ulong EndedNs);

public abstract record CombatEvent(ulong AtNs);
public sealed record FightStarted(ulong AtNs, ulong Frame, bool JoinedInProgress, FightTarget Target) : CombatEvent(AtNs);
public sealed record TargetKilled(ulong AtNs, ulong Frame, FightTarget Target) : CombatEvent(AtNs);
public sealed record FightEnded(ulong AtNs, FightSummary Summary) : CombatEvent(AtNs);
public sealed record HitObserved(ulong AtNs, Hit Hit, bool InFight) : CombatEvent(AtNs);
/// <summary>How a confirmed level reading relates to what this watch saw before.</summary>
public enum LevelKind
{
    /// <summary>First confirmed badge of the watch: the level the player already had.</summary>
    Baseline,
    /// <summary>A confirmed increase above every level seen during continuous observation. The only milestone.</summary>
    Reached,
    /// <summary>A confirmed lower or already-seen level: a reread, never a milestone.</summary>
    Correction,
    /// <summary>First badge after the player frame was out of view longer than the gap limit
    /// (loading screen, relog, possibly another character): a new baseline, never a milestone.</summary>
    Rebaseline,
}
public sealed record LevelChanged(ulong AtNs, int? From, int To) : CombatEvent(AtNs)
{
    public LevelKind Kind { get; init; } = LevelKind.Reached;
}
/// <summary>A floating XP award as confirmed by the award watch, before fight attribution. Value null:
/// seen but unread. Sequence is the award watch's identity (0 when unread).</summary>
public sealed record AwardRead(ulong AtNs, ulong Sequence, uint? Value) : CombatEvent(AtNs);
/// <summary>An XP award; InFight when it was added to the open or just-ended fight.</summary>
public sealed record XpAwarded(ulong AtNs, uint Value, bool InFight) : CombatEvent(AtNs);

/// <summary>
/// Turns unit-frame snapshots and floating-number hits into fights, kills and level changes.
/// Pure and deterministic: no capture, OCR or clock. Feed snapshots in capture order; hits may
/// arrive late (they are confirmed after their first frame) and are attributed by first-seen
/// time. Not thread-safe.
/// </summary>
public sealed class CombatTracker(ulong gapLimitNs = CombatTracker.DefaultGapLimitNs, ulong graceNs = CombatTracker.DefaultGraceNs,
    ulong settleNs = CombatTracker.DefaultSettleNs)
{
    /// <summary>A finished fight is published this long after it ended. Kill XP text is confirmed
    /// after two reads at about 1 Hz and can arrive 3-5 s after the portrait turns idle.</summary>
    public const ulong DefaultSettleNs = 8_000_000_000UL;
    /// <summary>A fight with no combat reading for this long ends as evidence lost.</summary>
    public const ulong DefaultGapLimitNs = 10_000_000_000UL;
    /// <summary>Floating texts outlive the combat flag: a kill shot is still rising after the
    /// portrait turns idle. Hits first seen this long after the end still belong to the fight.</summary>
    public const ulong DefaultGraceNs = 2_500_000_000UL;

    private sealed class Open
    {
        public ulong StartFrame, StartNs, LastCombatNs;
        public bool Joined;
        public string? Name;
        public int? Level;
        public TargetReaction? Reaction;
        public int Kills, HitsDealt, Crits, HitsTaken, Unread;
        public long Dealt, Taken, Xp;
        public ushort? HealthStart, HealthEnd, ManaStart, ManaEnd;
        public bool? TargetAlive;
        public TargetReaction? AliveReaction;
        public ulong? AbsentSinceNs;

        public FightTarget Target => new(Name, Level, Reaction);
    }

    private Open? open;
    // Ended fights awaiting late hits and XP, oldest first. Each settles at its own deadline.
    private readonly List<(Open Fight, ulong EndNs, FightEnd End)> closing = [];
    public const int PendingLimit = 4;
    /// <summary>A target frame missing longer than this ends the selection's alive evidence.</summary>
    public const ulong TargetAbsenceNs = 1_500_000_000UL;
    private readonly List<FightSummary> fights = [];
    private ulong lastNs;
    private bool seenAny;
    private int? level, highest;
    private (int Value, int Count)? levelCandidate;
    // Level continuity: the player frame has been in view without a gap since the last confirmation.
    private bool levelContinuous;
    private ulong lastPlayerNs;

    public const int HistoryLimit = 64;
    /// Recent settled fights, oldest first; watch totals survive history eviction.
    public IReadOnlyList<FightSummary> Fights => fights;
    public CombatTotals Totals { get; private set; } = new();
    public bool InFight => open != null;
    internal bool Settling => open == null && closing.Count > 0;
    internal int Pending => closing.Count;
    internal FightSummary? DisplayFight => open is { } active ? Summary(active, active.LastCombatNs, FightEnd.Stopped)
        : closing.Count > 0 ? Summary(closing[^1].Fight, closing[^1].EndNs, closing[^1].End) : fights.LastOrDefault();
    public int? PlayerLevel => level;
    public FightTarget? CurrentTarget => open?.Target;
    public HudSnapshot? Last { get; private set; }
    /// <summary>Hits outside any fight and its grace period (diagnostics, not totals).</summary>
    public int StrayHits { get; private set; }
    /// <summary>XP that fit more than one pending fight: counted by the session ledger, not by a fight.</summary>
    public int AmbiguousXp { get; private set; }

    public IReadOnlyList<CombatEvent> Observe(HudSnapshot s)
    {
        var events = new List<CombatEvent>();
        if (s.CaptureNs <= lastNs) return events;
        lastNs = s.CaptureNs;
        Last = s;
        if (s.PlayerHealthBp != null)
        {
            if (lastPlayerNs != 0 && s.CaptureNs - lastPlayerNs > gapLimitNs) levelContinuous = false;
            lastPlayerNs = s.CaptureNs;
        }
        Settle(s.CaptureNs, events);
        // Elapsed time first: whatever the returning flag says, a blind interval longer than the gap
        // limit ends the fight at its last supported instant; a fight still on is joined in progress.
        var gapped = false;
        if (open is { } f && s.CaptureNs - f.LastCombatNs > gapLimitNs)
        {
            Close(f.LastCombatNs, FightEnd.EvidenceLost, events);
            gapped = true;
        }
        var first = !seenAny && s.PlayerInCombat != null;
        if (s.PlayerInCombat != null) seenAny = true;
        if (s.PlayerInCombat == true && open == null)
        {
            open = new() { StartFrame = s.FrameId, StartNs = s.CaptureNs, LastCombatNs = s.CaptureNs, Joined = first || gapped };
            Fold(open, s, events, true);
            events.Add(new FightStarted(s.CaptureNs, s.FrameId, open.Joined, open.Target));
        }
        else if (open is { } fight)
        {
            Fold(fight, s, events, true);
            if (s.PlayerInCombat == true) fight.LastCombatNs = s.CaptureNs;
            else if (s.PlayerInCombat == false) Close(s.CaptureNs, FightEnd.LeftCombat, events);
        }
        else if (closing.Count > 0)
        {
            // A kill seen just after the flag dropped still belongs to the latest fight. Its ending
            // resources were frozen when it closed; recovery afterwards is not part of the fight.
            Fold(closing[^1].Fight, s, events, false);
        }
        return events;
    }

    /// <summary>Record a player level reading. A change needs two consecutive equal readings; the
    /// first badge of the watch is a baseline. Only a confirmed increase above every level seen
    /// during continuous observation is <see cref="LevelKind.Reached"/>.</summary>
    public IReadOnlyList<CombatEvent> ObserveLevel(ulong atNs, int value)
    {
        if (value is < 1 or > 1000) return [];
        if (level == value) { levelCandidate = null; levelContinuous = true; return []; }
        levelCandidate = levelCandidate is { } c && c.Value == value ? (value, c.Count + 1) : (value, 1);
        if (levelCandidate.Value.Count < 2 && level != null) return [];
        var from = level;
        var kind = from == null ? LevelKind.Baseline : !levelContinuous ? LevelKind.Rebaseline
            : value > highest ? LevelKind.Reached : LevelKind.Correction;
        highest = kind is LevelKind.Baseline or LevelKind.Rebaseline ? value : Math.Max(highest ?? value, value);
        level = value;
        levelCandidate = null;
        levelContinuous = true;
        LastLevelKind = kind;
        return [new LevelChanged(atNs, from, value) { Kind = kind }];
    }

    /// <summary>How the current level badge was confirmed (null before the first reading).</summary>
    public LevelKind? LastLevelKind { get; private set; }

    /// <summary>Name or level read for the current selection. Fills the open fight's target once;
    /// a later selection never renames a fight, and an ended fight is never changed.</summary>
    public void ObserveTarget(string? name, int? targetLevel)
    {
        if (open is not { } fight) return;
        if (fight.Name == null && !string.IsNullOrWhiteSpace(name)) fight.Name = name.Trim();
        if (fight.Level == null && targetLevel is >= 1 and <= 1000) fight.Level = targetLevel;
    }

    /// <summary>The selection changed to another unit (for example a different name on a Dead
    /// frame): earlier alive evidence cannot support a kill.</summary>
    public void TargetChanged()
    {
        if (open is { } f) f.TargetAlive = null;
        foreach (var c in closing) c.Fight.TargetAlive = null;
    }

    public IReadOnlyList<CombatEvent> Observe(Hit hit)
    {
        var fight = open;
        if (fight != null && hit.FirstNs < fight.StartNs) fight = null;
        fight ??= closing.LastOrDefault(c => hit.FirstNs <= c.EndNs + graceNs && hit.FirstNs >= c.Fight.StartNs).Fight;
        if (fight == null)
        {
            StrayHits++;
            return [new HitObserved(hit.FirstNs, hit, false)];
        }
        if (hit.Kind == HitKind.Taken) { fight.Taken += hit.Value; fight.HitsTaken++; }
        else
        {
            fight.Dealt += hit.Value;
            fight.HitsDealt++;
            if (hit.Critical) fight.Crits++;
        }
        return [new HitObserved(hit.FirstNs, hit, true)];
    }

    /// <summary>A floating number that was on screen but never read (amount unknown).</summary>
    public void ObserveUnread(ulong firstNs)
    {
        if (open is { } f && firstNs >= f.StartNs) f.Unread++;
        else if (closing.LastOrDefault(c => firstNs >= c.Fight.StartNs && firstNs <= c.EndNs + graceNs).Fight is { } late) late.Unread++;
    }

    /// <summary>Experience awarded (floating XP text), attributed by its first-seen time to the one
    /// fight whose window contains it: the open fight from its start, or an ended fight up to the
    /// settle time after its end (kill XP). Several candidates leave it unattributed.</summary>
    public IReadOnlyList<CombatEvent> ObserveXp(ulong firstNs, uint xp)
    {
        var candidates = closing.Where(c => firstNs >= c.Fight.StartNs && firstNs <= c.EndNs + settleNs).Select(c => c.Fight).ToList();
        if (open is { } f && firstNs >= f.StartNs) candidates.Add(f);
        if (candidates.Count > 1) AmbiguousXp++;
        var fight = candidates.Count == 1 ? candidates[0] : null;
        if (fight != null) fight.Xp += xp;
        return [new XpAwarded(firstNs, xp, fight != null)];
    }

    /// <summary>Close the open fight (watch stopped) and publish anything pending.</summary>
    public IReadOnlyList<CombatEvent> Finish()
    {
        var events = new List<CombatEvent>();
        if (open is { } f) Close(Math.Max(f.LastCombatNs, lastNs), FightEnd.Stopped, events);
        Settle(ulong.MaxValue, events);
        return events;
    }

    private void Fold(Open f, HudSnapshot s, List<CombatEvent> events, bool active)
    {
        if (active && s.PlayerHealthBp is { } hp) { f.HealthStart ??= hp; f.HealthEnd = hp; }
        if (active && s.PlayerManaBp is { } mp) { f.ManaStart ??= mp; f.ManaEnd = mp; }
        // Alive evidence belongs to one continuous selection. The target frame blinks out for about
        // a second when a unit dies (recorded K2 frames 89-91); a longer absence is a new selection.
        if (s.TargetShown == false) { f.AbsentSinceNs ??= s.CaptureNs; return; }
        if (s.TargetShown != true) return;
        if (f.AbsentSinceNs is ulong gone && s.CaptureNs - gone > TargetAbsenceNs) { f.TargetAlive = null; f.AliveReaction = null; }
        f.AbsentSinceNs = null;
        if (s.Reaction is { } r)
        {
            if (active) f.Reaction ??= r;
            // Dead units recolour their band; compare reactions only between live readings.
            if (s.TargetDead == false && f.AliveReaction is { } seen && seen != r) f.TargetAlive = null;
        }
        if (s.TargetDead == true)
        {
            if (f.TargetAlive == true)
            {
                f.Kills++;
                events.Add(new TargetKilled(s.CaptureNs, s.FrameId, f.Target));
            }
            f.TargetAlive = false;
        }
        else if (s.TargetDead == false && s.TargetHealthBp is > 0)
        {
            // A live target after an ended fight is a new selection, not continuity for that fight.
            if (!active && f.TargetAlive != true) return;
            f.TargetAlive = true;
            f.AliveReaction = s.Reaction ?? f.AliveReaction;
        }
    }

    private void Close(ulong endNs, FightEnd end, List<CombatEvent> events)
    {
        if (open == null) return;
        closing.Add((open, endNs, end));
        open = null;
        while (closing.Count > PendingLimit) Publish(0, events);
    }

    // Publish each ended fight once its own settle time has passed, oldest first.
    private void Settle(ulong nowNs, List<CombatEvent> events)
    {
        while (closing.Count > 0 && (nowNs == ulong.MaxValue || nowNs > closing[0].EndNs + Math.Max(settleNs, graceNs)))
            Publish(0, events);
    }

    private void Publish(int index, List<CombatEvent> events)
    {
        var (f, endNs, end) = closing[index];
        closing.RemoveAt(index);
        var summary = Summary(f, endNs, end);
        Totals = Totals.Add(summary);
        if (fights.Count == HistoryLimit) fights.RemoveAt(0);
        fights.Add(summary);
        events.Add(new FightEnded(endNs, summary));
    }

    private static FightSummary Summary(Open f, ulong endNs, FightEnd end) =>
        new(f.StartFrame, f.StartNs, endNs, end, f.Joined, f.Target, f.Kills,
            f.Dealt, f.HitsDealt, f.Crits, f.Taken, f.HitsTaken, f.Unread,
            f.HealthStart, f.HealthEnd, f.ManaStart, f.ManaEnd, f.Xp);
}
