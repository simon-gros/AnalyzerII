using AnalyzerII.Core.Ocr;

namespace AnalyzerII.Core.Shell;

public enum AlertResult { Submitted, Disabled, NotRegistered, Failed }

public interface IAlertSink
{
    AlertPolicy XpPolicy { get; }
    Task<AlertResult> SendXpAsync(ushort from, ushort to, AlertPolicy policy, CancellationToken stop);
    /// Saved policy for a category, or its default.
    AlertPolicy Policy(string id);
    Task<AlertResult> SendLowAsync(PlayerResource resource, ushort bp, AlertPolicy policy, CancellationToken stop);
    Task<AlertResult> SendLevelAsync(int level, AlertPolicy policy, CancellationToken stop);
}

public enum AlertDecision { Off, Duplicate, Cooldown, Send }

public static class XpAlertRule
{
    // One detector per watch. Deduplicate independently of the configurable throttle.
    public static AlertDecision Decide(Provenance source, AlertPolicy policy, BarObservation current, BarObservation? previous)
    {
        if (source != Provenance.Live || !policy.Enabled || current.Rested == null) return AlertDecision.Off;
        if (previous == null) return AlertDecision.Send;
        if (previous.Source.Generation != current.Source.Generation || previous.Detector != current.Detector
            || current.Source.FrameId <= previous.Source.FrameId || current.CaptureNs <= previous.CaptureNs)
            return AlertDecision.Duplicate;
        return current.CaptureNs - previous.CaptureNs < (ulong)policy.CooldownSeconds * 1_000_000_000UL
            ? AlertDecision.Cooldown : AlertDecision.Send;
    }
}

public sealed partial class ShellViewModel
{
    private readonly IAlertSink? alerts;
    private BarObservation? lastAttempt;
    private CancellationTokenSource? delivery;
    private string alertStatus = "";
    public string AlertStatus { get => alertStatus; private set => Set(ref alertStatus, value); }

    private bool muteAlerts;
    public bool MuteAlerts
    {
        get => muteAlerts;
        set
        {
            if (!Set(ref muteAlerts, value)) return;
            if (value) delivery?.Cancel();
            AlertStatus = "";
        }
    }

    private readonly Dictionary<PlayerResource, ulong> lowSentNs = [];

    private void CancelAlerts()
    {
        delivery?.Cancel();
        lastAttempt = null;
        lowSentNs.Clear();
        AlertStatus = "";
    }

    // Called only after recording the event. One OS call in flight, no queue or retries.
    private async Task NotifyRiseAsync(BarReader reader, XpBarRise rise)
    {
        if (alerts == null || MuteAlerts || closed || bar != reader || Phase != ReplayPhase.Monitoring) return;
        const string fallback = "Windows alert unavailable. Rise recorded in Activity.";
        try
        {
            var policy = alerts.XpPolicy;
            var decision = XpAlertRule.Decide(Overview.Mode, policy, rise.Confirmed, lastAttempt);
            if (decision != AlertDecision.Send || delivery != null) return;
            var ms = reader.RemainingMs(rise.Confirmed.CaptureNs, NumericPreview.NowNs);
            if (ms <= 0) return;
            lastAttempt = rise.Confirmed;
            using var job = delivery = new CancellationTokenSource(ms);
            try
            {
                var result = await alerts.SendXpAsync(rise.Before.BasisPoints, rise.Confirmed.BasisPoints, policy, job.Token);
                if (closed || bar != reader || MuteAlerts || job.IsCancellationRequested) return;
                AlertStatus = result switch
                {
                    AlertResult.Submitted => "Last XP alert submitted to Windows.",
                    AlertResult.NotRegistered => "Rise recorded in Activity. Register Windows alerts in Settings.",
                    AlertResult.Disabled => "Windows notifications disabled. Rise recorded in Activity.",
                    _ => fallback
                };
            }
            finally { delivery = null; }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!closed && !MuteAlerts && bar == reader) AlertStatus = fallback;
        }
    }

    // Entry to Low only (recorded in Activity first). Per-resource cooldown by capture time.
    private Task NotifyLowAsync(CombatSession owner, ResourceChange change, AlertPolicy policy, ulong lifetimeNs)
    {
        if (alerts is not { } sink || change.Change != LowChange.Entered) return Task.CompletedTask;
        if (lowSentNs.TryGetValue(change.Resource, out var sent)
            && change.AtNs - sent < (ulong)policy.CooldownSeconds * 1_000_000_000UL) return Task.CompletedTask;
        var label = change.Resource == PlayerResource.Health ? "low health" : "low mana";
        return DeliverAsync(owner, change.AtNs, lifetimeNs, policy, label,
            () => lowSentNs[change.Resource] = change.AtNs, stop => sink.SendLowAsync(change.Resource, change.Bp, policy, stop));
    }

    // A level reached during continuous observation (recorded in Activity first). Once per level per watch.
    private Task NotifyLevelAsync(CombatSession owner, LevelChanged change, AlertPolicy policy, ulong lifetimeNs) =>
        alerts is { } sink && change.Kind == LevelKind.Reached
            ? DeliverAsync(owner, change.AtNs, lifetimeNs, policy, $"level {change.To}", () => { },
                stop => sink.SendLevelAsync(change.To, policy, stop))
            : Task.CompletedTask;

    // Combat watch delivery: live readings only, one OS call in flight shared with XP alerts, no
    // queue or retry, abandoned once the supporting reading expires or the watch changes.
    private async Task DeliverAsync(CombatSession owner, ulong atNs, ulong lifetimeNs, AlertPolicy policy, string label,
        Action claim, Func<CancellationToken, Task<AlertResult>> send)
    {
        if (alerts == null || MuteAlerts || closed || combat != owner || Overview.Mode != Provenance.Live
            || !policy.Enabled || delivery != null) return;
        var now = NumericPreview.NowNs;
        if (atNs + lifetimeNs <= now) return;
        claim();
        var fallback = $"Windows alert unavailable. {char.ToUpperInvariant(label[0])}{label[1..]} recorded in Activity.";
        try
        {
            using var job = delivery = new CancellationTokenSource(TimeSpan.FromMilliseconds((atNs + lifetimeNs - now) / 1_000_000.0));
            try
            {
                var result = await send(job.Token);
                if (closed || combat != owner || MuteAlerts || job.IsCancellationRequested) return;
                AlertStatus = result switch
                {
                    AlertResult.Submitted => $"Last {label} alert submitted to Windows.",
                    AlertResult.NotRegistered => $"{char.ToUpperInvariant(label[0])}{label[1..]} recorded in Activity. Register Windows alerts in Settings.",
                    AlertResult.Disabled => $"Windows notifications disabled. {char.ToUpperInvariant(label[0])}{label[1..]} recorded in Activity.",
                    _ => fallback
                };
            }
            finally { delivery = null; }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!closed && !MuteAlerts && combat == owner) AlertStatus = fallback;
        }
    }
}
