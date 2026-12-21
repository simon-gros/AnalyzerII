using AnalyzerII.Core.Health;

namespace AnalyzerII.Core.Shell;

public interface IHealthDemoSource
{
    Task<HealthCard[][]> ReadHealthAsync(CancellationToken cancellation);
}

public enum ReplayPhase { Idle, Loading, Playing, Paused, Complete, Failed, Connecting, Monitoring, Disconnected, LivePaused, Stopping }

/// The dispatcher owns playback. One pulse consumes one frame, never skipped wall-clock time.
public sealed partial class ShellViewModel
{
    private CancellationTokenSource? loading;
    private HealthCard[][] frames = [];
    private int position, crossings;
    public ReplayPhase Phase { get; private set; }
    public bool CanSample => !closed && Phase is ReplayPhase.Idle or ReplayPhase.Failed;
    public bool CanExport => !closed && Phase is ReplayPhase.Paused or ReplayPhase.Complete;
    public ReplayExport? Snapshot() => CanExport ? new ReplayExport(frames, position) : null;
    public string PauseLabel => Phase is ReplayPhase.Paused or ReplayPhase.LivePaused ? "Resume" : "Pause";
    public string SessionState => Phase switch
    {
        ReplayPhase.Connecting => "Opening window",
        ReplayPhase.Monitoring => "WGC active",
        ReplayPhase.LivePaused => "Analysis paused",
        ReplayPhase.Stopping => "Stopping capture",
        ReplayPhase.Disconnected => "Capture stopped",
        ReplayPhase.Loading => "Loading demo",
        ReplayPhase.Playing => "Demo playing",
        ReplayPhase.Paused => "Demo paused",
        ReplayPhase.Complete => "Demo complete",
        ReplayPhase.Failed => "Demo unavailable",
        _ => "No session"
    };
    public string SessionDetail => Phase switch
    {
        ReplayPhase.Connecting or ReplayPhase.Monitoring or ReplayPhase.Disconnected => windowDetail,
        ReplayPhase.LivePaused => "Window status only - no preview or readings",
        ReplayPhase.Stopping => "Waiting for the capture helper to exit",
        ReplayPhase.Failed => "Check demo files and native library.",
        ReplayPhase.Idle => "Offline - no capture",
        ReplayPhase.Loading => "Synthetic health replay",
        _ => $"Health replay - frame {position + 1} of {frames.Length}"
    };
    public ShellCommand StartSession { get; }
    public ShellCommand PauseSession { get; }
    public ShellCommand StopSession { get; }

    private void TogglePause()
    {
        switch (Phase)
        {
            case ReplayPhase.Playing: Transition(ReplayPhase.Paused); break;
            case ReplayPhase.Paused: Transition(ReplayPhase.Playing); break;
            case ReplayPhase.Monitoring:
                Transition(ReplayPhase.LivePaused);
                Overview = Shell.Overview.Empty with { Banner = "Analysis paused. WGC still checks the pinned window. Stop disconnects it." };
                break;
            case ReplayPhase.LivePaused:
                // A cached surface may predate resume even after a new rectangle is authorized.
                resumeAfterNs = Ocr.NumericPreview.NowNs;
                Overview = Shell.Overview.Empty with { Banner = "Resumed. Select a region or bar strip again to authorize fresh readings." };
                Transition(ReplayPhase.Monitoring);
                break;
        }
    }

    private void Transition(ReplayPhase next)
    {
        Phase = next;
        if (!CanPreview) HidePreview();
        Raise(nameof(CanPreview));
        Raise(nameof(Phase));
        Raise(nameof(SessionState));
        Raise(nameof(SessionDetail));
        Raise(nameof(PauseLabel));
        Raise(nameof(CanSample));
        Raise(nameof(CanExport));
        Raise(nameof(CanChooseWindow));
        StartMonitor.Refresh();
        StartSession.Refresh();
        PauseSession.Refresh();
        StopSession.Refresh();
    }

    private async Task StartDemoAsync()
    {
        ShowSample = false;
        Overview = new(Provenance.None, "Loading synthetic health replay. No capture.", Shell.Overview.Empty.Tiles, null, []);
        SelectedSection = Navigation.Find("overview");
        frames = [];
        position = crossings = 0;
        var job = loading = new CancellationTokenSource();
        Transition(ReplayPhase.Loading);
        HealthCard[][]? result = null;
        try { result = await ((IHealthDemoSource)source).ReadHealthAsync(job.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.TraceError("Health demo failed: {0}", ex.GetType().Name);
        }
        ui.Post(() =>
        {
            if (closed || loading != job) return;
            loading = null;
            job.Dispose();
            if (result is not { Length: > 0 })
            {
                Overview = Shell.Overview.Empty;
                Transition(ReplayPhase.Failed);
                return;
            }
            frames = result;
            PublishFrame();
        });
    }

    public void AdvanceDemo()
    {
        if (closed || Phase != ReplayPhase.Playing) return;
        position++;
        PublishFrame();
    }

    private void PublishFrame()
    {
        var cards = frames[position];
        crossings += cards.Count(c => c.Alert);
        var lowest = ReplayExport.Lowest(cards);
        var tiles = Shell.Overview.Empty.Tiles.Select(tile => tile.Id switch
        {
            "duration" => tile with { Value = $"{position * HealthTrend.FrameSeconds:0.#} s", Detail = "Replay time", Source = Provenance.Replay },
            "health" when lowest != null => tile with { Value = lowest.BelowOneBp ? "<0.01%" : $"{lowest.PercentBp / 100m:0.##}%",
                Detail = $"{lowest.Role} / {lowest.Source}", Source = Provenance.Replay },
            "health" => tile with { Detail = "No fresh percentage" },
            "alerts" => tile with { Value = crossings.ToString(), Detail = "Low HP crossings - silent", Source = Provenance.Replay },
            _ => tile with { Detail = "Not in this replay" }
        }).ToArray();
        Overview = new(Provenance.Replay, "SYNTHETIC HEALTH REPLAY - no live capture, notifications or actions.", tiles, null, []);
        if (position == frames.Length - 1) Transition(ReplayPhase.Complete);
        else if (Phase == ReplayPhase.Loading) Transition(ReplayPhase.Playing);
        else Raise(nameof(SessionDetail));
    }

    private void EndDemo()
    {
        var watch = monitoring;
        watch?.Cancel();
        var job = loading;
        loading = null;
        job?.Cancel();
        job?.Dispose();
        frames = [];
        position = crossings = 0;
        Overview = Shell.Overview.Empty;
        Raise(nameof(ShowSample));
        Transition(watch == null ? ReplayPhase.Idle : ReplayPhase.Stopping);
    }
}
