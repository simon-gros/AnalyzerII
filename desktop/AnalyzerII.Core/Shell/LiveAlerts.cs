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

    // Entry to Low only (recorded in Activity first). Live readings, one OS call in flight shared
    // with XP alerts, per-resource cooldown by capture time, abandoned once the reading expires.
    private async Task NotifyLowAsync(CombatSession owner, ResourceChange change, AlertPolicy policy, ulong lifetimeNs)
    {
        if (alerts == null || MuteAlerts || closed || combat != owner || change.Change != LowChange.Entered
            || Overview.Mode != Provenance.Live || !policy.Enabled || delivery != null) return;
        if (lowSentNs.TryGetValue(change.Resource, out var sent)
            && change.AtNs - sent < (ulong)policy.CooldownSeconds * 1_000_000_000UL) return;
        var now = NumericPreview.NowNs;
        if (change.AtNs + lifetimeNs <= now) return;
        lowSentNs[change.Resource] = change.AtNs;
        var label = change.Resource == PlayerResource.Health ? "health" : "mana";
        var fallback = $"Windows alert unavailable. Low {label} recorded in Activity.";
        try
        {
            using var job = delivery = new CancellationTokenSource(TimeSpan.FromMilliseconds((change.AtNs + lifetimeNs - now) / 1_000_000.0));
            try
            {
                var result = await alerts.SendLowAsync(change.Resource, change.Bp, policy, job.Token);
                if (closed || combat != owner || MuteAlerts || job.IsCancellationRequested) return;
                AlertStatus = result switch
                {
                    AlertResult.Submitted => $"Last low {label} alert submitted to Windows.",
                    AlertResult.NotRegistered => $"Low {label} recorded in Activity. Register Windows alerts in Settings.",
                    AlertResult.Disabled => $"Windows notifications disabled. Low {label} recorded in Activity.",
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
