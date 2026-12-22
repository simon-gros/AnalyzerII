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

public abstract record CombatEvent(ulong AtNs);
public sealed record FightStarted(ulong AtNs, ulong Frame, bool JoinedInProgress, FightTarget Target) : CombatEvent(AtNs);
public sealed record TargetKilled(ulong AtNs, ulong Frame, FightTarget Target) : CombatEvent(AtNs);
public sealed record FightEnded(ulong AtNs, FightSummary Summary) : CombatEvent(AtNs);
public sealed record HitObserved(ulong AtNs, Hit Hit, bool InFight) : CombatEvent(AtNs);
public sealed record LevelChanged(ulong AtNs, int? From, int To) : CombatEvent(AtNs);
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

        public FightTarget Target => new(Name, Level, Reaction);
    }

    private Open? open;
    // The last fight stays open for late hits during the grace period.
    private (Open Fight, ulong EndNs, FightEnd End)? closing;
    private readonly List<FightSummary> fights = [];
    private ulong lastNs;
    private bool seenAny;
    private int? level;
    private (int Value, int Count)? levelCandidate;

    public const int HistoryLimit = 64;
    /// Recent settled fights, oldest first; watch totals survive history eviction.
    public IReadOnlyList<FightSummary> Fights => fights;
    public CombatTotals Totals { get; private set; } = new();
    public bool InFight => open != null;
    internal bool Settling => open == null && closing != null;
    internal FightSummary? DisplayFight => open is { } active ? Summary(active, active.LastCombatNs, FightEnd.Stopped)
        : closing is { } pending ? Summary(pending.Fight, pending.EndNs, pending.End) : fights.LastOrDefault();
    public int? PlayerLevel => level;
    public FightTarget? CurrentTarget => open?.Target;
    public HudSnapshot? Last { get; private set; }
    /// <summary>Hits outside any fight and its grace period (diagnostics, not totals).</summary>
    public int StrayHits { get; private set; }

    public IReadOnlyList<CombatEvent> Observe(HudSnapshot s)
    {
        var events = new List<CombatEvent>();
        if (s.CaptureNs <= lastNs) return events;
        lastNs = s.CaptureNs;
        Last = s;
        Settle(s.CaptureNs, events);
        if (open is { } f && s.CaptureNs - f.LastCombatNs > gapLimitNs && s.PlayerInCombat == null)
            Close(f.LastCombatNs, FightEnd.EvidenceLost, events);
        var first = !seenAny && s.PlayerInCombat != null;
        if (s.PlayerInCombat != null) seenAny = true;
        if (s.PlayerInCombat == true && open == null)
        {
            open = new() { StartFrame = s.FrameId, StartNs = s.CaptureNs, LastCombatNs = s.CaptureNs, Joined = first };
            Fold(open, s, events);
            events.Add(new FightStarted(s.CaptureNs, s.FrameId, open.Joined, open.Target));
        }
        else if (open is { } fight)
        {
            Fold(fight, s, events);
            if (s.PlayerInCombat == true) fight.LastCombatNs = s.CaptureNs;
            else if (s.PlayerInCombat == false) Close(s.CaptureNs, FightEnd.LeftCombat, events);
        }
        else if (closing is { } c)
        {
            // A kill seen just after the flag dropped still belongs to the fight.
            Fold(c.Fight, s, events);
        }
        return events;
    }

    /// <summary>Record a player level reading. A change needs two consecutive equal readings.</summary>
    public IReadOnlyList<CombatEvent> ObserveLevel(ulong atNs, int value)
    {
        if (value is < 1 or > 1000) return [];
        if (level == value) { levelCandidate = null; return []; }
        levelCandidate = levelCandidate is { } c && c.Value == value ? (value, c.Count + 1) : (value, 1);
        if (levelCandidate.Value.Count < 2 && level != null) return [];
        var from = level;
        level = value;
        levelCandidate = null;
        return [new LevelChanged(atNs, from, value)];
    }

    /// <summary>Name or level of the current target from OCR; ignored outside a fight.</summary>
    public void ObserveTarget(string? name, int? targetLevel)
    {
        var fight = open ?? closing?.Fight;
        if (fight == null) return;
        if (!string.IsNullOrWhiteSpace(name)) fight.Name = name.Trim();
        if (targetLevel is >= 1 and <= 1000) fight.Level = targetLevel;
    }

    public IReadOnlyList<CombatEvent> Observe(Hit hit)
    {
        var fight = open;
        if (fight != null && hit.FirstNs < fight.StartNs) fight = null;
        if (fight == null && closing is { } c && hit.FirstNs <= c.EndNs + graceNs && hit.FirstNs >= c.Fight.StartNs) fight = c.Fight;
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
        else if (closing is { } c && firstNs <= c.EndNs + graceNs) c.Fight.Unread++;
    }

    /// <summary>Experience awarded (floating XP text), attributed by its first-seen time to the open
    /// fight, or to the fight that ended at most the settle time before it (kill XP).</summary>
    public IReadOnlyList<CombatEvent> ObserveXp(ulong firstNs, uint xp)
    {
        var fight = open is { } f && firstNs >= f.StartNs ? f
            : closing is { } c && firstNs >= c.Fight.StartNs && firstNs <= c.EndNs + settleNs ? c.Fight : null;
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

    private void Fold(Open f, HudSnapshot s, List<CombatEvent> events)
    {
        if (s.PlayerHealthBp is { } hp) { f.HealthStart ??= hp; f.HealthEnd = hp; }
        if (s.PlayerManaBp is { } mp) { f.ManaStart ??= mp; f.ManaEnd = mp; }
        if (s.TargetShown != true) return;
        if (s.Reaction is { } r) f.Reaction ??= r;
        if (s.TargetDead == true)
        {
            if (f.TargetAlive == true)
            {
                f.Kills++;
                events.Add(new TargetKilled(s.CaptureNs, s.FrameId, f.Target));
            }
            f.TargetAlive = false;
        }
        else if (s.TargetDead == false && s.TargetHealthBp is > 0) f.TargetAlive = true;
    }

    private void Close(ulong endNs, FightEnd end, List<CombatEvent> events)
    {
        if (open == null) return;
        Settle(ulong.MaxValue, events);
        closing = (open, endNs, end);
        open = null;
    }

    // Publish the closing fight once its grace period has passed.
    private void Settle(ulong nowNs, List<CombatEvent> events)
    {
        if (closing is not { } c || (nowNs != ulong.MaxValue && nowNs <= c.EndNs + Math.Max(settleNs, graceNs))) return;
        closing = null;
        var f = c.Fight;
        var summary = Summary(f, c.EndNs, c.End);
        Totals = Totals.Add(summary);
        if (fights.Count == HistoryLimit) fights.RemoveAt(0);
        fights.Add(summary);
        events.Add(new FightEnded(c.EndNs, summary));
    }

    private static FightSummary Summary(Open f, ulong endNs, FightEnd end) =>
        new(f.StartFrame, f.StartNs, endNs, end, f.Joined, f.Target, f.Kills,
            f.Dealt, f.HitsDealt, f.Crits, f.Taken, f.HitsTaken, f.Unread,
            f.HealthStart, f.HealthEnd, f.ManaStart, f.ManaEnd, f.Xp);
}
