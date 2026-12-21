using System.Globalization;

namespace AnalyzerII.Core.Shell;

public sealed class CaptureRetirementException(Exception inner) : Exception("Helper exit unconfirmed", inner);

public interface IWindowMonitor
{
    Task RunAsync(uint pid, Func<LiveCrop?> getCrop, Action<WindowStatus> report, CancellationToken stop);
}

// Frame numbers are scoped to one pinned WGC helper, not a PID or a selected rectangle.
public readonly record struct CaptureIdentity(Guid Generation, ulong FrameId);

public sealed record WindowStatus(bool Receiving, string Detail)
{
    public CaptureIdentity? Identity { get; init; }
    public ulong CaptureNs { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public LiveCrop? Crop { get; init; }
    public byte[]? Pixels { get; init; }
    public static WindowStatus Parse(string? line)
    {
        static bool Dimension(string s, out int n) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n)
            && n is > 0 and <= 16384;
        if (line?.Split(' ') is ["v1", "frame" or "unchanged", var w, var h] parts
            && Dimension(w, out var width) && Dimension(h, out var height))
            return new(true, $"{width} x {height} px - {(parts[1] == "frame" ? "new frame" : "unchanged")}") { Width = width, Height = height };
        return new(false, line switch
        {
            "v1 ambiguous" => "Multiple windows for this PID",
            "v1 missing" => "No selectable window",
            "v1 minimized" => "Restore window and retry",
            "v1 hidden" => "Window hidden or empty",
            "v1 resized" => "Window resized - restart capture",
            "v1 lost" => "Selected window closed",
            _ => "WGC unavailable or timed out"
        });
    }
}

public sealed partial class ShellViewModel
{
    private readonly IWindowMonitor? monitor;
    private CancellationTokenSource? monitoring;
    private bool retirementFailed;
    private ulong resumeAfterNs;
    public Task CaptureRetirement { get; private set; } = Task.CompletedTask;
    private string targetPid = "";
    private string windowDetail = "";
    public string TargetPid
    {
        get => targetPid;
        set { if (CanChooseWindow && Set(ref targetPid, value)) StartMonitor.Refresh(); }
    }
    private uint ProcessId => uint.TryParse(targetPid, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
    public bool CanChooseWindow => !closed && !retirementFailed && Phase is ReplayPhase.Idle or ReplayPhase.Failed or ReplayPhase.Disconnected;
    public ShellCommand StartMonitor { get; }

    private void StartWindow()
    {
        ShowSample = false;
        resumeAfterNs = 0;
        var pid = ProcessId;
        var job = monitoring = new CancellationTokenSource();
        var token = job.Token;
        windowDetail = "Waiting for WGC";
        Overview = Shell.Overview.Empty with { Banner = "WGC selected. Preview requires a region. Numeric OCR is opt-in. No recording, game connectivity checks or actions." };
        Transition(ReplayPhase.Connecting);
        CaptureRetirement = ObserveAsync();

        async Task ObserveAsync()
        {
            WindowStatus? failure = null;
            var exitUnconfirmed = false;
            try
            {
                var pending = 0;
                LiveCrop? NextCrop()
                {
                    var crop = requestedCrop;
                    return token.IsCancellationRequested || Volatile.Read(ref pending) != 0 ? null : crop;
                }
                await monitor!.RunAsync(pid, NextCrop, status =>
                {
                    if (!status.Receiving) { failure = status; return; }
                    // Keep at most one dispatcher callback, even while the UI is blocked.
                    if (token.IsCancellationRequested || Interlocked.Exchange(ref pending, 1) != 0) return;
                    ui.Post(() =>
                    {
                        Interlocked.Exchange(ref pending, 0);
                        if (closed || monitoring != job || token.IsCancellationRequested) return;
                        AcceptPreview(status);
                        if (windowDetail == status.Detail) return;
                        windowDetail = status.Detail;
                        if (Phase == ReplayPhase.Connecting) Transition(ReplayPhase.Monitoring);
                        else Raise(nameof(SessionDetail));
                    });
                }, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (CaptureRetirementException) { exitUnconfirmed = true; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                System.Diagnostics.Trace.TraceError("Window monitor stopped: {0}", ex.GetType().Name);
            }
            ui.Post(() =>
            {
                job.Dispose();
                if (monitoring != job) return;
                monitoring = null;
                if (closed) return;
                if (exitUnconfirmed)
                {
                    retirementFailed = true;
                    windowDetail = "Helper exit unconfirmed - capture disabled";
                    Overview = Shell.Overview.Empty with { Banner = windowDetail };
                    Transition(ReplayPhase.Disconnected);
                    return;
                }
                if (token.IsCancellationRequested)
                {
                    Transition(ReplayPhase.Idle);
                    return;
                }
                windowDetail = (failure ?? WindowStatus.Parse(null)).Detail;
                Overview = Shell.Overview.Empty with { Banner = "Capture stopped. Check the target window and start again." };
                Transition(ReplayPhase.Disconnected);
            });
        }
    }
}
