using System.Windows.Input;

namespace AnalyzerII.Core.Shell;

public enum Tool { Calibration, Abilities, Health, Threat }
public interface IToolWindows { void Open(Tool tool); }
public interface IUiDispatcher { void Post(Action publish); }
public interface IDemoSource { Task<DemoCounts> ReadAsync(CancellationToken cancellation); }
public sealed record DemoCounts(int Abilities, int Health, int Threat);

public sealed class ShellCommand(Action execute, Func<bool> enabled) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => enabled();
    public void Execute(object? parameter)
    {
        if (enabled()) execute();
    }
    internal void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// The UI thread owns state and command calls. Only immutable worker results cross the dispatcher.
public sealed class ShellViewModel : ObservableObject, IDisposable
{
    private readonly IDemoSource source;
    private readonly IUiDispatcher ui;
    private CancellationTokenSource? active;
    private bool closed;
    private string status = "Check the bundled synthetic replays before exploring them.";
    private DemoCounts? counts;

    public ShellCommand Calibration { get; }
    public ShellCommand Abilities { get; }
    public ShellCommand Health { get; }
    public ShellCommand Threat { get; }
    public ShellCommand Check { get; }
    public ShellCommand Cancel { get; }
    public string Status { get => status; private set => Set(ref status, value); }
    public DemoCounts? Counts { get => counts; private set => Set(ref counts, value); }
    public bool Busy => active != null;

    public ShellViewModel(IToolWindows windows, IDemoSource source, IUiDispatcher ui)
    {
        this.source = source;
        this.ui = ui;
        ShellCommand Open(Tool tool) => new(() => windows.Open(tool), () => !closed);
        Calibration = Open(Tool.Calibration);
        Abilities = Open(Tool.Abilities);
        Health = Open(Tool.Health);
        Threat = Open(Tool.Threat);
        Check = new(() => _ = CheckAsync(), () => !closed && !Busy);
        Cancel = new(CancelCheck, () => !closed && active is { IsCancellationRequested: false });
    }

    private void Refresh()
    {
        Raise(nameof(Busy));
        Check.Refresh();
        Cancel.Refresh();
    }

    private void CancelCheck()
    {
        Status = "Cancelling demo check...";
        active!.Cancel();
        Cancel.Refresh();
    }

    private async Task CheckAsync()
    {
        var job = new CancellationTokenSource();
        active = job;
        Counts = null;
        Status = "Checking synthetic replays...";
        Refresh();
        DemoCounts? result = null;
        try
        {
            result = await source.ReadAsync(job.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ICommand has no awaiting caller. Recover the controls even for a failed
            // provider, without exposing file names or replay contents in diagnostics.
            System.Diagnostics.Trace.TraceError("Demo validation failed: {0}", ex.GetType().Name);
        }

        ui.Post(() =>
        {
            if (closed) return;
            var cancelled = job.IsCancellationRequested;
            active = null;
            job.Dispose();
            Counts = cancelled ? null : result;
            Status = cancelled ? "Demo check cancelled." : result == null
                ? "Demo check failed. Restore the bundled JSON files and matching native library, then retry."
                : "All three synthetic replays verified.";
            Refresh();
        });
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        active?.Cancel();
        active?.Dispose();
        active = null;
        Refresh();
        foreach (var command in new[] { Calibration, Abilities, Health, Threat }) command.Refresh();
    }
}
