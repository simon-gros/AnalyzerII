using System.Collections.Concurrent;
using AnalyzerII.Core.Shell;

internal static class ShellTests
{
    private sealed class Windows : IToolWindows
    {
        public List<Tool> Opened { get; } = [];
        public void Open(Tool tool) => Opened.Add(tool);
    }

    private sealed class Dispatcher : IUiDispatcher
    {
        private readonly BlockingCollection<Action> pending = new();
        public void Post(Action publish) => pending.Add(publish);
        public Action Take() => pending.TryTake(out var action, 5000) ? action : throw new TimeoutException("No UI callback");
    }

    private sealed class Source : IDemoSource
    {
        public int Calls { get; private set; }
        public CancellationToken Token { get; private set; }
        public TaskCompletionSource<DemoCounts> Result { get; private set; } = new();
        public Task<DemoCounts> ReadAsync(CancellationToken token)
        {
            Calls++;
            Token = token;
            Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return Result.Task;
        }
    }

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Shell: " + description); }
        var ui = new Dispatcher();
        var source = new Source();
        var windows = new Windows();
        using var vm = new ShellViewModel(windows, source, ui);
        var thread = Environment.CurrentManagedThreadId;
        var changed = new List<string?>();
        var wrongThread = false;
        vm.PropertyChanged += (_, e) => { changed.Add(e.PropertyName); wrongThread |= thread != Environment.CurrentManagedThreadId; };
        var refresh = 0;
        vm.Check.CanExecuteChanged += (_, _) => refresh++;
        Check(!vm.Busy && vm.Counts == null && source.Calls == 0, "no startup work or synthetic values");
        Check(vm.Check.CanExecute(null) && !vm.Cancel.CanExecute(null), "initial command states");
        foreach (var command in new[] { vm.Calibration, vm.Abilities, vm.Health, vm.Threat }) command.Execute(null);
        Check(windows.Opened.SequenceEqual(Enum.GetValues<Tool>()), "navigation routes");
        vm.Check.Execute(null);
        vm.Check.Execute(null);
        Check(source.Calls == 1 && vm.Busy && !vm.Check.CanExecute(null) && vm.Cancel.CanExecute(null), "single flight");
        var sample = new DemoCounts(5, 6, 7);
        source.Result.SetResult(sample);
        var publish = ui.Take();
        Check(vm.Counts == null && vm.Busy, "results wait for dispatcher");
        publish();
        Check(vm.Counts == sample && !vm.Busy && refresh == 2, "atomic success and command refresh");
        Check(!wrongThread && changed.Contains("Status") && changed.Contains("Busy") && changed.Contains("Counts"), "UI notifications");
        vm.Check.Execute(null);
        Check(vm.Counts == null, "previous counts cleared");
        source.Result.SetResult(sample);
        publish = ui.Take();
        vm.Cancel.Execute(null);
        Check(source.Token.IsCancellationRequested && !vm.Cancel.CanExecute(null), "cancellation signalled once");
        publish();
        Check(vm.Counts == null && !vm.Busy && vm.Status.Contains("cancelled"), "cancel beats late success");
        vm.Check.Execute(null);
        vm.Cancel.Execute(null);
        source.Result.SetCanceled(source.Token);
        ui.Take()();
        Check(vm.Check.CanExecute(null) && !vm.Busy, "cooperative cancellation");
        vm.Check.Execute(null);
        source.Result.SetException(new InvalidDataException("private path"));
        ui.Take()();
        Check(vm.Counts == null && vm.Status.Contains("retry") && !vm.Status.Contains("private"), "safe recovery message");
        vm.Check.Execute(null);
        source.Result.SetResult(sample);
        ui.Take()();
        Check(vm.Counts == sample, "retry succeeds");
        vm.Check.Execute(null);
        vm.Dispose();
        var notifications = changed.Count;
        source.Result.SetResult(sample);
        ui.Take()();
        vm.Threat.Execute(null);
        vm.Check.Execute(null);
        Check(source.Token.IsCancellationRequested && !vm.Busy && !vm.Check.CanExecute(null), "shutdown cancels work");
        Check(changed.Count == notifications && vm.Counts == null && windows.Opened.Count == 4, "late completion and navigation ignored");
        var demos = new BundledDemos(AppContext.BaseDirectory).ReadAsync(default).GetAwaiter().GetResult();
        Check(demos is { Abilities: > 0, Health: 17, Threat: 13 }, "bundled demo readers");
        return count;
    }
}
