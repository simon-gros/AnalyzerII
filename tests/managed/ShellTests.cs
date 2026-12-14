using System.Collections.Concurrent;
using AnalyzerII.Core.Shell;
using AnalyzerII.Core.Health;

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

    private sealed class Playback : IDemoSource, IHealthDemoSource
    {
        public Task<DemoCounts> ReadAsync(CancellationToken cancellation) => throw new NotSupportedException();
        public CancellationToken Token { get; private set; }
        public TaskCompletionSource<HealthCard[][]> Request { get; private set; } = new();
        public Task<HealthCard[][]> ReadHealthAsync(CancellationToken cancellation)
        {
            Token = cancellation;
            Request = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return Request.Task;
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
        var replay = new BundledDemos(AppContext.BaseDirectory).ReadHealthAsync(default).GetAwaiter().GetResult();
        var provider = new Playback();
        using var player = new ShellViewModel(windows, provider, ui);
        void Start() => player.StartSession.Execute(null);
        void Stop() => player.StopSession.Execute(null);
        void Pause() => player.PauseSession.Execute(null);
        OverviewTile Tile(string id) => player.Overview.Tiles.Single(t => t.Id == id);
        Check(player.StartSession.CanExecute(null) && !player.StopSession.CanExecute(null) && !player.PauseSession.CanExecute(null), "idle playback controls");
        player.ShowSample = true;
        player.SelectedSection = Navigation.Find("settings");
        Start();
        Check(player.Phase == ReplayPhase.Loading && !player.ShowSample && !player.CanSample && player.SelectedSection.Id == "overview", "clear samples and show Overview");
        var old = provider.Request;
        Start(); Pause();
        Check(old == provider.Request && player.Phase == ReplayPhase.Loading, "single flight and no pause during load");
        Stop();
        Check(provider.Token.IsCancellationRequested && player.Overview == Overview.Empty, "stop cancels load and clears data");
        Start(); old.SetResult(replay); ui.Take()();
        Check(player.Phase == ReplayPhase.Loading && player.Overview.Mode == Provenance.None, "abandoned job cannot overwrite restart");
        provider.Request.SetResult(replay); ui.Take()();
        Check(player.Phase == ReplayPhase.Playing && player.SessionDetail.EndsWith("1 of 17"), "first frame appears immediately");
        player.ShowSample = true;
        Check(!player.ShowSample && player.Overview.Mode == Provenance.Replay && player.Overview.Chart == null, "sample isolation");
        Check(Tile("duration").Value == "0 s" && Tile("alerts").Value == "0" && Tile("connection").Value == null, "start with actual zeroes and no connectivity claim");
        Check(player.Overview.Tiles.All(t => t.Value == null || t.Source == Provenance.Replay), "all observations labelled replay");
        Pause(); var captured = player.Overview;
        player.AdvanceDemo(); Start();
        Check(player.Phase == ReplayPhase.Paused && player.PauseLabel == "Resume" && captured == player.Overview, "paused tick ignored");
        Pause();
        for (var i = 0; i < 5; i++) player.AdvanceDemo();
        Check(player.SessionDetail.EndsWith("6 of 17") && Tile("alerts").Value == "1", "resumed crossings counted once");
        for (var i = 0; i < 30; i++) player.AdvanceDemo();
        Check(player.Phase == ReplayPhase.Complete && Tile("duration").Value == "8 s" && Tile("alerts").Value == replay.SelectMany(r => r).Count(c => c.Alert).ToString(), "end holds final frame and totals");
        Check(Tile("health").Value == "0%" && Tile("health").Detail.Contains("Bar estimate"), "zero estimate identified");
        Start(); provider.Request.SetResult([[replay[3][2]]]); ui.Take()();
        Check(player.Phase == ReplayPhase.Complete && Tile("health").Value == null && Tile("alerts").Value == "0", "single stale frame and reset totals");
        Stop(); Start(); provider.Request.SetException(new IOException("private path")); ui.Take()();
        Check(player.Phase == ReplayPhase.Failed && !player.SessionDetail.Contains("private") && player.StartSession.CanExecute(null), "safe retry");
        Start(); provider.Request.SetResult([]); ui.Take()();
        Check(player.Phase == ReplayPhase.Failed, "empty replay rejected");
        Start(); provider.Request.SetResult(replay); ui.Take()(); Pause(); Stop(); player.AdvanceDemo();
        Check(player.Phase == ReplayPhase.Idle && player.CanSample && player.Overview == Overview.Empty, "stop while paused");
        Start(); player.Dispose(); provider.Request.SetResult(replay); ui.Take()();
        Check(provider.Token.IsCancellationRequested && player.Phase == ReplayPhase.Idle && !player.StartSession.CanExecute(null), "shutdown ignores late frame");
        return count;
    }
}
