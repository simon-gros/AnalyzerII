namespace AnalyzerII.Core.Shell;

public enum PlayerResource { Health, Mana }

/// <summary>
/// Low threshold for one player bar fill, in basis points (10000 = full bar). Mirrors the Rust
/// health rule (docs/HEALTH.md, P06.03): enter Low after <see cref="Samples"/> distinct frames at
/// or below <see cref="LowBp"/>, stay latched until a reading at or above LowBp + GapBp. Bar fills
/// are estimates, never points.
/// </summary>
public sealed record LowResourceRule(ushort LowBp, ushort GapBp = LowResourceRule.DefaultGapBp, int Samples = 2,
    ulong StaleNs = 3_000_000_000UL, ulong ForgetNs = LowResourceRule.DefaultForgetNs)
{
    public const ushort DefaultGapBp = 500;
    /// <summary>No usable reading for this long forgets the latch (same limit as a lost fight).</summary>
    public const ulong DefaultForgetNs = CombatTracker.DefaultGapLimitNs;

    public static LowResourceRule For(PlayerResource resource, AlertPolicy policy, ulong staleNs)
    {
        var id = AlertSettings.ResourceId(resource);
        var percent = policy.LowPercent ?? AlertSettings.Categories.Single(c => c.Id == id).Default.LowPercent!.Value;
        return new((ushort)(Math.Clamp(percent, AlertSettings.MinLowPercent, AlertSettings.MaxLowPercent) * 100),
            StaleNs: staleNs);
    }
}

public enum LowChange { None, Entered, Cleared }

public sealed record ResourceChange(PlayerResource Resource, LowChange Change, ulong AtNs, ushort Bp, ushort LowBp);

/// <summary>
/// Pure low-threshold state for one resource. Feed readings in capture order; repeated or older
/// frames are ignored. Unknown (null) readings interrupt confirmation but keep the latch: a brief
/// occlusion must not re-announce the same low. A gap longer than StaleNs restarts confirmation;
/// longer than ForgetNs also forgets the latch.
/// </summary>
public sealed class LowResourceMonitor
{
    private ulong lastFrame, lastNs, lastKnownNs;
    private int lowCount;
    public bool Low { get; private set; }

    public LowChange Observe(LowResourceRule rule, ulong frameId, ulong ns, ushort? bp)
    {
        if (lastNs != 0 && (frameId <= lastFrame || ns <= lastNs)) return LowChange.None;
        if (lastNs != 0 && ns - lastNs > rule.StaleNs) lowCount = 0;
        lastFrame = frameId;
        lastNs = ns;
        if (lastKnownNs != 0 && ns - lastKnownNs > rule.ForgetNs) Low = false;
        if (bp is not ushort value || value > 10000) { lowCount = 0; return LowChange.None; }
        lastKnownNs = ns;
        if (value <= rule.LowBp)
        {
            lowCount = Math.Min(lowCount + 1, rule.Samples);
            if (Low || lowCount < rule.Samples) return LowChange.None;
            Low = true;
            return LowChange.Entered;
        }
        lowCount = 0;
        if (!Low || value < rule.LowBp + rule.GapBp) return LowChange.None;
        Low = false;
        return LowChange.Cleared;
    }
}

/// <summary>Health and mana thresholds for one combat watch, with a bounded change log for Activity.</summary>
public sealed class PlayerResourceWatch
{
    public const int LogLimit = 32;
    private readonly LowResourceMonitor health = new(), mana = new();
    private readonly Queue<ResourceChange> log = new();
    private readonly Dictionary<PlayerResource, ushort> thresholds = [];

    public IReadOnlyCollection<ResourceChange> Log => log;
    public bool IsLow(PlayerResource r) => (r == PlayerResource.Health ? health : mana).Low;
    public ushort? LowBp(PlayerResource r) => thresholds.TryGetValue(r, out var bp) ? bp : null;

    public ResourceChange[] Observe(HudSnapshot s, LowResourceRule healthRule, LowResourceRule manaRule)
    {
        var changes = new List<ResourceChange>(2);
        void One(PlayerResource r, LowResourceMonitor m, LowResourceRule rule, ushort? bp)
        {
            thresholds[r] = rule.LowBp;
            var change = m.Observe(rule, s.FrameId, s.CaptureNs, bp);
            if (change == LowChange.None) return;
            var entry = new ResourceChange(r, change, s.CaptureNs, bp!.Value, rule.LowBp);
            changes.Add(entry);
            log.Enqueue(entry);
            if (log.Count > LogLimit) log.Dequeue();
        }
        One(PlayerResource.Health, health, healthRule, s.PlayerHealthBp);
        One(PlayerResource.Mana, mana, manaRule, s.PlayerManaBp);
        return [.. changes];
    }

    public static string Describe(ResourceChange c) => c.Change == LowChange.Entered
        ? FormattableString.Invariant($"Low {c.Resource.ToString().ToLowerInvariant()}: {c.Bp / 100m:0.##}% (at or below {c.LowBp / 100}%)")
        : FormattableString.Invariant($"{c.Resource} recovered: {c.Bp / 100m:0.##}%");
}
