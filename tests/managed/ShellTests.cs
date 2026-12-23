using System.Diagnostics;
using System.Collections.Concurrent;
using AnalyzerII.Core.Shell;
using AnalyzerII.Core.Health;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;

internal static class ShellTests
{
    private sealed class Windows : IToolWindows
    {
        public List<Tool> Opened { get; } = [];
        public void Open(Tool tool) => Opened.Add(tool);
    }

    private sealed class Dispatcher : SynchronizationContext, IUiDispatcher
    {
        private readonly BlockingCollection<Action> pending = new();
        public override void Post(SendOrPostCallback d, object? state) => Post(() => d(state));
        public void Post(Action publish) => pending.Add(publish);
        public Action Take() => pending.TryTake(out var action, 5000) ? action : throw new TimeoutException("No UI callback");
        public void TryRun(int ms) { if (pending.TryTake(out var action, ms)) action(); }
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

    private sealed class Profiles : IProfileSource
    {
        public IReadOnlyList<string> Ids = ["starter", "second"];
        public bool Fail;
        public IReadOnlyList<string> ListIds() => Fail ? throw new IOException("unreadable") : Ids;
    }

    private sealed class Alerts : IAlertSink
    {
        public AlertPolicy XpPolicy { get; set; } = new(false, false, false, 15);
        public List<(ushort From, ushort To, AlertPolicy Rule)> Calls { get; } = [];
        public CancellationToken Stop;
        public TaskCompletionSource<AlertResult>? Pending;
        public Dictionary<string, AlertPolicy> Policies { get; } = [];
        public List<(PlayerResource Resource, ushort Bp)> Lows { get; } = [];
        public AlertPolicy Policy(string id) => Policies.GetValueOrDefault(id, AlertSettings.Default(id));
        public List<int> Levels { get; } = [];
        public Task<AlertResult> SendLevelAsync(int level, AlertPolicy policy, CancellationToken stop)
        {
            Levels.Add(level);
            return Task.FromResult(AlertResult.Submitted);
        }
        public Task<AlertResult> SendLowAsync(PlayerResource resource, ushort bp, AlertPolicy policy, CancellationToken stop)
        {
            Lows.Add((resource, bp));
            return Task.FromResult(AlertResult.Submitted);
        }
        public Task<AlertResult> SendXpAsync(ushort from, ushort to, AlertPolicy policy, CancellationToken stop)
        {
            Calls.Add((from, to, policy));
            Stop = stop;
            return Pending?.Task ?? Task.FromException<AlertResult>(new IOException());
        }
    }

    private sealed class Monitor : IWindowMonitor
    {
        public Func<LiveCrop?> Crop = null!;
        public uint Pid;
        public CancellationToken Stop;
        public Action<WindowStatus> Report = null!;
        public TaskCompletionSource Done = null!;
        public Task RunAsync(uint pid, Func<LiveCrop?> getCrop, Action<WindowStatus> report, CancellationToken stop)
        {
            Crop = getCrop;
            Pid = pid;
            Stop = stop;
            Report = report;
            Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return Done.Task;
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
        Check(!player.CanExport && player.Snapshot() == null, "no export during load");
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
        Check(player.Snapshot() == null, "playing cannot export");
        Pause(); var captured = player.Overview;
        var partial = player.Snapshot()!;
        Check(partial is { Count: 1, Complete: false }, "paused snapshot stops at displayed frame");
        player.AdvanceDemo(); Start();
        Check(player.Phase == ReplayPhase.Paused && player.PauseLabel == "Resume" && captured == player.Overview, "paused tick ignored");
        Pause();
        for (var i = 0; i < 5; i++) player.AdvanceDemo();
        Check(player.SessionDetail.EndsWith("6 of 17") && Tile("alerts").Value == "1", "resumed crossings counted once");
        for (var i = 0; i < 30; i++) player.AdvanceDemo();
        Check(player.Phase == ReplayPhase.Complete && Tile("duration").Value == "8 s" && Tile("alerts").Value == replay.SelectMany(r => r).Count(c => c.Alert).ToString(), "end holds final frame and totals");
        Check(Tile("health").Value == "0%" && Tile("health").Detail.Contains("Bar estimate"), "zero estimate identified");
        var complete = player.Snapshot()!;
        Check(complete is { Count: 17, Complete: true } && partial.Count == 1, "immutable snapshots across resume");
        using (var doc = System.Text.Json.JsonDocument.Parse(complete.ToJson()))
        {
            var root = doc.RootElement;
            var rows = root.GetProperty("rows");
            Check(root.GetProperty("schemaVersion").GetInt32() == 1 && root.GetProperty("provenance").GetString() == "synthetic-health-replay"
                && root.GetProperty("complete").GetBoolean(), "export version and provenance");
            Check(rows.GetArrayLength() == 17 && rows[16].GetProperty("replayMs").GetInt32() == 8000, "elapsed replay clock");
            Check(rows[5].GetProperty("newCrossings").GetInt32() == 1 && rows[7].GetProperty("totalCrossings").GetInt32() == 1, "frame and cumulative counts");
            Check(rows[16].GetProperty("lowestHpBp").GetInt32() == 0 && rows[16].GetProperty("hpSource").GetString() == "barEstimate", "real zero retains estimate provenance");
        }
        Check(!complete.ToJson().Contains("unit.") && !complete.ToCsv().Contains("unit."), "no entity IDs");
        Check(partial.ToCsv().Split("\r\n", StringSplitOptions.RemoveEmptyEntries) is [_, var first] && first.StartsWith("1,synthetic-health-replay,false,1,0,"), "partial CSV has no future rows");
        var dir = Directory.CreateTempSubdirectory("analyzer-export-");
        try
        {
            var json = Path.Combine(dir.FullName, "test.json");
            var csv = Path.Combine(dir.FullName, "test.CSV");
            complete.SaveNew(json); partial.SaveNew(csv);
            Check(File.ReadAllText(json) == complete.ToJson() && File.ReadAllText(csv) == partial.ToCsv(), "save formats by extension");
            try { partial.SaveNew(json); Check(false, "replaced existing file"); }
            catch (IOException) { Check(File.ReadAllText(json) == complete.ToJson(), "existing file protected"); }
            try { partial.SaveNew(json + ".txt"); Check(false, "invalid format"); }
            catch (ArgumentException) { Check(dir.GetFiles().Length == 2, "no partial or temporary files"); }
        }
        finally { dir.Delete(true); }
        var tiny = replay[0][0] with { BelowOneBp = true, PercentBp = 0, Source = "=private", Id = "secret" };
        Start(); provider.Request.SetResult([[tiny], [replay[3][2]], []]); ui.Take()();
        player.AdvanceDemo(); player.AdvanceDemo();
        var redacted = player.Snapshot()!;
        Check(redacted.ToCsv().Contains(",1,0,,true,,") && !redacted.ToCsv().Contains("private") && !redacted.ToJson().Contains("secret"), "sub-bp positive not zero, unknown text never copied");
        Check(redacted.ToCsv().Contains(",2,500,,false,,") && redacted.ToCsv().Contains(",3,1000,,false,,"), "stale and missing cells blank");
        Start(); provider.Request.SetResult([[replay[3][2]]]); ui.Take()();
        Check(player.Phase == ReplayPhase.Complete && Tile("health").Value == null && Tile("alerts").Value == "0", "single stale frame and reset totals");
        Stop(); Start(); provider.Request.SetException(new IOException("private path")); ui.Take()();
        Check(player.Phase == ReplayPhase.Failed && !player.SessionDetail.Contains("private") && player.StartSession.CanExecute(null), "safe retry");
        Start(); provider.Request.SetResult([]); ui.Take()();
        Check(player.Phase == ReplayPhase.Failed, "empty replay rejected");
        Start(); provider.Request.SetResult(replay); ui.Take()(); Pause(); Stop(); player.AdvanceDemo();
        Check(player.Snapshot() == null && !player.CanExport, "stop clears export eligibility");
        Check(player.Phase == ReplayPhase.Idle && player.CanSample && player.Overview == Overview.Empty, "stop while paused");
        Start(); player.Dispose(); provider.Request.SetResult(replay); ui.Take()();
        Check(provider.Token.IsCancellationRequested && player.Phase == ReplayPhase.Idle && !player.StartSession.CanExecute(null), "shutdown ignores late frame");
        var monitor = new Monitor();
        var alerts = new Alerts();
        var liveProfiles = new Profiles();
        var historyDir = Path.Combine(Path.GetTempPath(), "analyzerii-shell-history-" + Guid.NewGuid().ToString("N"));
        var history = new AnalyzerII.Core.History.CombatHistoryStore(historyDir);
        using var live = new ShellViewModel(windows, provider, ui, new NoShellMemory(), liveProfiles, monitor, alerts, history);
        foreach (var bad in new[] { "0", "-1", "4294967296", " 23", "2x" })
        {
            live.TargetPid = bad;
            Check(!live.StartMonitor.CanExecute(null), "reject PID " + bad);
        }
        foreach (var line in new[] { "v1 frame 0 1", "v1 frame 3 16385", "v2 frame 1 1", "private-path", "v1 unchanged 1 1 extra" })
            Check(WindowStatus.Parse(line) is { Receiving: false } status && !status.Detail.Contains("private"), "reject malformed monitor status");
        live.ShowSample = true;
        live.TargetPid = "4321";
        live.StartMonitor.Execute(null);
        live.TargetPid = "1234";
        Check(monitor.Pid == 4321 && live.TargetPid == "4321" && live.Phase == ReplayPhase.Connecting, "pinned PID");
        Check(!live.ShowSample && !live.CanSample && !live.CanExport && !live.StartSession.CanExecute(null) && !live.StartMonitor.CanExecute(null), "isolate monitor");
        monitor.Report(WindowStatus.Parse("v1 frame 800 600")); ui.Take()();
        Check(live.Phase == ReplayPhase.Monitoring && live.SessionDetail.Contains("800 x 600"), "delivery established");
        Check(live.Overview.Tiles.All(t => t.Value == null), "no fabricated game metrics");
        monitor.Report(WindowStatus.Parse("v1 unchanged 800 600")); ui.Take()();
        Check(live.SessionDetail.Contains("unchanged"), "duplicate frame not new");
        Check(live.CanPreview && monitor.Crop() == null, "WGC starts masked");
        monitor.Report(WindowStatus.Parse("v1 frame 3840 2036")); ui.Take()();
        live.RevealRegion("10", "20", "2074", "1");
        Check(monitor.Crop() == null, "ordinary preview cannot authorize wide row");
        live.RevealBarStrip("10", "20", "2074", "1");
        var strip = monitor.Crop()!;
        Check(strip.IsBarStrip && strip.IdentifiedRequest == "s 3840 2036 10 20 2074 1\n", "strip exact wire bounds");
        var stripBytes = System.Text.Encoding.ASCII.GetBytes("v2 crop 10 20 2074 1 77 900\n" + new string('x', 2074 * 4) + "v1 unchanged 3840 2036\n");
        var stripSample = new MonitorReader().ReadAsync(new MemoryStream(stripBytes), strip, default).GetAwaiter().GetResult();
        monitor.Report(stripSample); ui.Take()();
        Check(live.Preview == stripSample && live.PreviewNote.StartsWith("Live bar strip:"), "full row displayed on explicit request");
        var catalog = ProfileCatalog.Load(Path.Combine(AppContext.BaseDirectory, "profiles"), null).Documents;
        var watchDoc = new ProfileDocument("test/bar.json", """
            {"schemaVersion":2,"id":"test-bar","extends":"starter",
             "reference":{"width":3840,"height":2036,"uiScalePercent":100},
             "anchors":[{"id":"frame.corner","x":10,"y":20,"rgb":[120,120,120]}],
             "regions":[{"id":"value","x":11,"y":20,"height":1}],
             "detectors":[{"id":"value.number","kind":"colorCoverage","unit":"basisPoints","enabled":true,
              "fill":{"rgb":[120,120,120],"tolerance":0,"direction":"leftToRight","dividerColumns":[]}}]}
            """);
        var watchPlan = ProfileResolver.Resolve([.. catalog, watchDoc], "test-bar", target: new LayoutTarget(3840, 2036, 100));
        live.SelectedProfile = "starter";
        var freshStrip = stripSample with { CaptureNs = NumericPreview.NowNs };
        monitor.Report(freshStrip); ui.Take()();
        live.WatchBarAsync("value.number", "100", (_, _) => watchPlan).GetAwaiter().GetResult();
        Check(live.CurrentBar is { BasisPoints: 10000, Detector: "value.number" } observation
            && observation.Source == freshStrip.Identity && observation.CaptureNs == freshStrip.CaptureNs, "identified bar observation");
        Check(live.Overview.Mode == Provenance.Live && live.Overview.Tiles is [{ Value: "100.00%" }, { Value: "1 / 1" }, { Value: not null }],
            "first measured strip reaches live cards");
        monitor.Report(freshStrip); ui.Take()();
        using var expiredBar = new ManualResetEventSlim();
        live.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(live.ReadingNote) && live.ReadingNote.Contains("expired")) expiredBar.Set(); };
        Check(expiredBar.Wait(4000) && live.CurrentBar == null, "capture silence expires bar without another callback");
        Check(live.Overview.Tiles is [{ Value: null, Detail: "Frame expired" }, { Value: "1 / 1" }, { Value: null }],
            "duplicate and silent expiry do not change coverage or keep stale metrics");
        monitor.Report(stripSample);
        live.RevealBarStrip("10", "20", "2074", "1"); ui.Take()();
        Check(live.Overview.Mode == Provenance.None && live.Overview.Tiles.All(t => t.Value == null), "reauthorization clears live metrics");
        Check(live.Preview == null && monitor.Crop() != strip, "late strip revoked on reauthorization");
        live.RevealBarStrip("10", "20", "2074", "33");
        Check(live.Preview == null && monitor.Crop() == null, "too tall clears authorization");
        Check(LiveCrop.CreateBarStrip("0", "0", "4096", "32", 5000, 100) != null
            && LiveCrop.CreateBarStrip("0", "0", "4097", "1", 5000, 100) == null
            && LiveCrop.CreateBarStrip("1", "0", "2074", "1", 2074, 100) == null, "strip limits and no clipping");
        // Profile-driven monitoring is a distinct, revocable grant. Include the second XP row and anchor.
        var privateDoc = watchDoc with { Text = watchDoc.Text.Replace("\"direction\"",
            "\"normalXp\":{\"rowOffset\":-4,\"rgb\":[1,20,45],\"tolerance\":1},\"direction\"") };
        void Review(ProfileDocument doc) => live.WatchBarAsync("value.number", "100", (target, _) =>
            ProfileResolver.Resolve([.. catalog, doc], "test-bar", target: target), prepareOnly: true).GetAwaiter().GetResult();
        Review(privateDoc with { Text = privateDoc.Text.Replace("\"y\":20,\"rgb\"", "\"y\":60,\"rgb\"") });
        Check(!live.CanApproveBar && monitor.Crop() == null, "outlying anchor cannot widen analysis budget");
        Review(privateDoc);
        Check(live.CanApproveBar && live.ReadingNote.Contains("65 x 5 px at 10, 16") && monitor.Crop() == null,
            "review computes exact bounding box but does not request pixels");
        live.CancelReading(); live.ApproveBar();
        Check(!live.CanApproveBar && monitor.Crop() == null, "edited settings invalidate proposal");
        Review(privateDoc);
        var preGrant = NumericPreview.NowNs;
        live.ApproveBar();
        var hidden = monitor.Crop()!;
        Check(hidden.AnalysisOnly && hidden.IdentifiedRequest == "s 3840 2036 10 16 65 5\n" && !live.CanApproveBar,
            "explicit approval requests only the reviewed strip");
        var hiddenPacket = freshStrip with { Crop = hidden, Pixels = Enumerable.Repeat((byte)120, 65 * 5 * 4).ToArray(), CaptureNs = preGrant };
        monitor.Report(hiddenPacket); ui.Take()();
        Check(live.Preview == null && live.CurrentBar == null && live.Overview.Tiles.All(t => t.Value == null), "pre-grant surface ignored");
        using var published = new ManualResetEventSlim();
        var exposed = false;
        void OnPrivateChange(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (live.Preview != null) exposed = true;
            if (e.PropertyName == nameof(live.ReadingNote) && live.CurrentBar != null) published.Set();
        }
        live.PropertyChanged += OnPrivateChange;
        monitor.Report(hiddenPacket with { CaptureNs = NumericPreview.NowNs }); ui.Take()();
        Check(published.Wait(4000) && !exposed && live.Preview == null && live.CurrentBar is { BasisPoints: 10000, Rested: true },
            "fresh results without ever publishing a bitmap source");
        live.PropertyChanged -= OnPrivateChange;
        monitor.Report(hiddenPacket with { CaptureNs = NumericPreview.NowNs });
        live.SelectedProfile = "second"; ui.Take()();
        Check(live.CurrentBar == null && live.Preview == null && monitor.Crop() == null && !live.CanApproveBar,
            "profile switch revokes analysis-only access even with queued packet");
        live.SelectedProfile = "starter";
        // Pump each worker completion as WPF would; no sleeps or racing the busy flag.
        Review(privateDoc); live.ApproveBar();
        var watch = monitor.Crop()!;
        ulong nextId = 100;
        var priorContext = SynchronizationContext.Current;
        var pump = new Dispatcher();
        SynchronizationContext.SetSynchronizationContext(pump);
        try
        {
            void Feed(int columns)
            {
                var pixels = new byte[65 * 5 * 4];
                Array.Fill(pixels, (byte)120, 65 * 4 * 4, (1 + columns) * 4);
                var packet = hiddenPacket with { Crop = watch, Pixels = pixels, CaptureNs = NumericPreview.NowNs,
                    Identity = new CaptureIdentity(hiddenPacket.Identity!.Value.Generation, ++nextId) };
                var before = live.Overview;
                monitor.Report(packet); ui.Take()();
                while (ReferenceEquals(before, live.Overview)) pump.Take()();
            }
            Feed(16); Feed(16); Feed(0); Feed(32); Feed(32);
            Check(live.Overview.Timeline.Length == 0 && live.CurrentBar?.BasisPoints == 5000,
                "unknown breaks the XP baseline even when both plateaus are stable");
            Feed(48);
            Check(live.Overview.Timeline.Length == 0, "one high reading cannot confirm a rise");
            Feed(48); Feed(48);
            Check(live.Overview.Timeline is [{ Text: "XP bar rose: 50.00% to 75.00%",
                Rise: { Baseline.Source.FrameId: 104, Before.Source.FrameId: 105, After.Source.FrameId: 106, Confirmed.Source.FrameId: 107 } }]
                && live.Preview == null, "one typed bar rise retains all four frames without preview or repeats");
            Check(alerts.Calls.Count == 0, "disabled XP policy retains activity without sending");
            var confirmed = live.Overview.Timeline[0].Rise!.Confirmed;
            alerts.XpPolicy = new(true, true, true, 15);
            AlertDecision At(Provenance source, ulong elapsed) => XpAlertRule.Decide(source, alerts.XpPolicy,
                confirmed with { Source = confirmed.Source with { FrameId = 200 }, CaptureNs = confirmed.CaptureNs + elapsed }, confirmed);
            Check(At(Provenance.Replay, 16_000_000_000) == AlertDecision.Off && At(Provenance.Sample, 16_000_000_000) == AlertDecision.Off,
                "non-live sources never notify");
            Check(At(Provenance.Live, 14_999_999_999) == AlertDecision.Cooldown && At(Provenance.Live, 15_000_000_000) == AlertDecision.Send,
                "cooldown uses original capture time with exact boundary");
            Check(XpAlertRule.Decide(Provenance.Live, alerts.XpPolicy with { CooldownSeconds = 0 }, confirmed, confirmed) == AlertDecision.Duplicate,
                "zero cooldown cannot replay a confirmation");
            // P33.09: entered level converts the bar with the shipped reference table, labelled as an estimate.
            Check(live.Overview.Tiles.Single(t => t.Id == "xp-reference") is { Value: null, Detail: "Reference level table unavailable" },
                "no table, no estimate");
            live.LevelTable = AnalyzerII.Core.Reference.LevelExperienceTable.LoadFile(ReferenceTests.PackPath, out _);
            live.EnteredLevel = "61";
            Check(live.Overview.Tiles.Single(t => t.Id == "xp-reference").Detail.StartsWith("Level must be"), "level out of range is refused");
            live.EnteredLevel = "60";
            Check(live.Overview.Tiles.Single(t => t.Id == "xp-reference").Detail.Contains("cap"), "cap has no requirement");
            live.EnteredLevel = " 3 ";
            Check(live.Overview.Tiles.Single(t => t.Id == "xp-reference") is { Value: "about 350 XP", Source: Provenance.Reference }
                && live.Overview.Tiles[4].Id == "time-to-level", "75% of level 3 leaves about 350 XP; measured cards unchanged");
            Feed(16); Feed(16);
            Check(live.Overview.Timeline.Length == 1, "drop does not claim rollover or a second rise");
            Check(live.EnteredLevel == "3" && live.Overview.Tiles.Single(t => t.Id == "xp-reference").Value == "about 1,050 XP",
                "unconfirmed drop keeps the entered level");
            Feed(17);
            Check(live.EnteredLevel == "" && live.Overview.Tiles.Single(t => t.Id == "xp-reference").Detail.Contains("Enter the new level"),
                "confirmed restart clears the entered level instead of guessing the next one");
            Check(live.Overview.Timeline is [{ Text: "XP bar restarted: 75.00% to 25.00% (level-up or reset). Pace restarts.", Rise: null, HasEvidence: false }, { Rise: not null }]
                && live.Overview.Watch?.Rises == 1, "confirmed restart is recorded in Activity, not counted as a rise");
            Check(live.Overview.Tiles.Single(t => t.Id == "recent-pace") is { Value: null, Source: Provenance.Live, Detail: "Needs 10 s of readings in the last 60 s" },
                "recent pace stays unknown until 10 s of covered readings");
            Feed(17);
            for (int n = 18; n <= 25; n++) { Feed(n); Feed(n); }
            Feed(0);
            Check(live.CurrentBar == null && live.Overview.Timeline.Length == 8
                && live.Overview.Timeline[0].Rise?.Confirmed.Source.FrameId == 128
                && live.Overview.Timeline[^1].Rise?.Confirmed.Source.FrameId == 114,
                "unknown clears current fill but retains only eight newest confirmed rises");
            Check(live.Overview.Watch is { Fill: null, Rises: 10, Analyzed: 29, Unknown: 2 }
                && live.Overview.Timeline[0].EvidenceTitle == "Rested XP evidence", "total survives eight-row limit and unknown frames");
            Check(alerts.Calls.Count == 1 && alerts.Calls[0] == (2500, 2656, alerts.XpPolicy)
                && live.AlertStatus.Contains("Activity"), "failed delivery preserves activity, forwards sound/priority and throttles attempts");
            alerts.XpPolicy = new(true, false, false, 0);
            live.MuteAlerts = true;
            Feed(26); Feed(26); Feed(27); Feed(27);
            Check(alerts.Calls.Count == 1 && live.Overview.Timeline[0].Rise?.Confirmed.Source.FrameId == 133,
                "muting keeps new events in Activity");
            // Audit #4: 42.2%, 40.6%, 40.6%, 42.2%, 42.2% is a rebound to the credited high, not XP.
            var risesBefore = live.Overview.Watch?.Rises;
            Feed(26); Feed(26); Feed(27); Feed(27);
            Check(live.Overview.Watch?.Rises == risesBefore && live.Overview.Timeline[0].Rise?.Confirmed.Source.FrameId == 133
                && live.SessionLedger.Summary(AnalyzerII.Core.Ledger.LedgerSignal.XpBarBasisPoints).Rejected == 0,
                "a rebound adds no rise row, count or alert decision");
            live.MuteAlerts = false;
            alerts.Pending = new();
            Feed(28); Feed(28); Feed(29); Feed(29);
            Check(alerts.Calls.Count == 2 && live.Overview.Timeline[0].Rise?.Confirmed.Source.FrameId == 141,
                "busy sink never queues or delays subsequent events");
            live.HidePreview();
            Check(alerts.Stop.IsCancellationRequested, "revoking the watch cancels pending delivery");
            alerts.Pending.SetResult(AlertResult.Submitted);
            Check(live.AlertStatus == "", "late completion cannot republish alert state");
        }
        finally { SynchronizationContext.SetSynchronizationContext(priorContext); }
        live.HidePreview();
        Check(live.Overview.Timeline.Length == 0 && live.Overview.Watch == null, "watch cancellation clears private activity and summary");
        var numericDoc = new ProfileDocument("test/number.json", """
            {"schemaVersion":2,"id":"test-number","extends":"starter",
             "reference":{"width":3840,"height":2036,"uiScalePercent":100},
             "detectors":[{"id":"value.number","enabled":true}]}
            """);
        int starts = 0;
        Task<OcrPreviewClient> OpenWorker(CancellationToken stop)
        {
            Interlocked.Increment(ref starts);
            return OcrPreviewClient.StartAsync(Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe"),
                Path.GetTempPath(), stop, ["--fake-ocr", "numeric"]);
        }
        live.ReviewNumberAsync("value.number", "100", (target, _) =>
            ProfileResolver.Resolve([.. catalog, numericDoc], "test-number", target: target), OpenWorker).GetAwaiter().GetResult();
        Check(live.CanApproveBar && starts == 0 && monitor.Crop() == null && live.ReadingNote.Contains("72 x 32 px at 0, 0"),
            "numeric review includes anchor but starts neither capture nor OCR");
        var numericPump = new Dispatcher();
        SynchronizationContext.SetSynchronizationContext(numericPump);
        try
        {
            void Until(Func<bool> done)
            {
                while (!done()) numericPump.Take()();
            }
            live.ApproveBar();
            Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            var field = monitor.Crop()!;
            Check(field.AnalysisOnly && field.IdentifiedRequest == "i 3840 2036 0 0 72 32\n", "numeric grant is identified, not a strip");
            var sourceId = Guid.NewGuid();
            void NumberFrame(ulong id, bool anchor = true)
            {
                var bytes = new byte[72 * 32 * 4];
                if (!anchor) bytes[0] = 255;
                monitor.Report(new WindowStatus(true, "numeric") { Width = 3840, Height = 2036, Crop = field,
                    Pixels = bytes, Identity = new(sourceId, id), CaptureNs = NumericPreview.NowNs });
                ui.Take()();
            }
            NumberFrame(1);
            Until(() => live.CurrentNumber != null);
            Check(live.CurrentNumber is { Value: 1, Source.FrameId: 1 } && live.Preview == null && live.CurrentBar == null,
                "only numeric field sent to persistent client; no preview or bar");
            NumberFrame(1);
            Until(() => live.CurrentNumber == null);
            Check(live.Overview.Watch is { Numeric: true, Analyzed: 1, Unknown: 0 }, "duplicate cannot extend number expiry");
            NumberFrame(2, false);
            Until(() => live.Overview.Watch?.Analyzed == 2);
            Check(live.CurrentNumber == null && live.Overview.Watch?.Unknown == 1, "missing anchor counts unknown without OCR");
            Thread.Sleep(520);
            NumberFrame(3);
            Until(() => live.CurrentNumber != null);
            Check(starts == 1 && live.CurrentNumber is { Value: 2, Source.FrameId: 3 } && live.Overview.Tiles[1].Value == "2 / 3",
                "one process, two matching responses, no inference on invalid anchors");
            live.HidePreview();
            Until(() => live.OcrRetirement.IsCompleted);
            Check(live.CurrentNumber == null && live.Overview.Watch == null && monitor.Crop() == null, "hide retires numeric watch");

            var reviewCombat = live.ReviewCombatAsync("100", (t, _) => HudTests.DashboardProfile(t), stop =>
            {
                starts++;
                return OcrPreviewClient.StartAsync(Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe"),
                    Path.GetTempPath(), stop, ["--fake-ocr", "award"]);
            });
            Until(() => reviewCombat.IsCompleted);
            Check(live.CanApproveBar && starts == 1 && monitor.Crop() == null && live.ReadingNote.Contains("damage and XP"),
                $"combat review lists both fields before OCR or capture ({live.ReadingNote})");
            history.Enabled = true;
            live.CharacterLabel = "a<b";
            live.ApproveBar();
            Check(live.CanApproveBar && monitor.Crop() == null && live.ReadingNote.StartsWith("Character label"),
                "an invalid character label blocks approval and keeps the reviewed plan");
            live.CharacterLabel = " Hunter main ";
            live.ApproveBar();
            live.CharacterLabel = "Changed later";
            Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            var unit = monitor.Crop()!;
            var combatFrame = new WindowStatus(true, "combat") { Width = 3840, Height = 2036, Crop = unit,
                Pixels = HudTests.DashboardPixels(unit), Identity = new(Guid.NewGuid(), 1), CaptureNs = NumericPreview.NowNs };
            monitor.Report(combatFrame); ui.Take()();
            Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            string? HudValue(string id) => live.Overview.Tiles.Single(c => c.Id == id).Value;
            Check(unit.AnalysisOnly && unit.CombatPoll && monitor.Crop() is { AnalysisOnly: true, CombatPoll: true } floating && floating != unit
                && live.Preview == null && HudValue("health") == "90%" && HudValue("mana") == "80%" && HudValue("level") == "56"
                && HudValue("combat") == "In combat" && HudValue("target-health") == "60%" && HudValue("fight-xp") == null,
                "combat approval reads real HUD plan into live cards, no preview and no invented XP");
            Check(live.Overview.Timeline.Any(e => e.Text == "Level 56 at watch start (baseline)") && alerts.Levels.Count == 0
                && live.Overview.Tiles.Single(c => c.Id == "level").Detail == "Baseline at watch start",
                "the first badge of a combat watch is a baseline in Activity, never a level alert");
            var xpArea = monitor.Crop()!;
            var pixels = new byte[xpArea.Region.Width * xpArea.Region.Height * 4];
            var line = AwardTests.Canvas(2, (100, 80));
            for (var y = 0; y < 300; y++) Array.Copy(line, y * 600 * 4, pixels, y * xpArea.Region.Width * 4, 600 * 4);
            for (ulong i = 2; i <= 3; i++)
            {
                monitor.Report(combatFrame with { Crop = xpArea, Pixels = pixels, CaptureNs = NumericPreview.NowNs,
                    Identity = new(combatFrame.Identity!.Value.Generation, i) });
                ui.Take()();
                Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            }
            Check(HudValue("fight-xp") == "114" && live.Overview.CombatDetail != null && monitor.Crop() == unit
                && starts == 2 && live.Preview == null, "two XP reads share the HUD service and update one fight without preview");
            Check(live.SessionLedger.Summary(AnalyzerII.Core.Ledger.LedgerSignal.XpAwardPoints) is { Events: 1, Total: 114 }
                && live.Overview.CombatDetail!.Contains("XP read this watch: 114 in 1 awards"),
                "combat awards reach the shared session ledger on the dispatcher");
            var lowUnits = HudTests.DashboardPixels(unit, hp: 20);
            for (ulong i = 4; alerts.Lows.Count == 0 && i < 20; i++)
            {
                var lowCrop = monitor.Crop()!;
                monitor.Report(combatFrame with { Crop = lowCrop, CaptureNs = NumericPreview.NowNs, Identity = new(combatFrame.Identity!.Value.Generation, i),
                    Pixels = lowCrop == unit ? lowUnits : new byte[lowCrop.Region.Width * lowCrop.Region.Height * 4] });
                ui.Take()();
                Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            }
            Check(alerts.Lows is [(PlayerResource.Health, 2000)] && HudValue("health") == "20%"
                && live.Overview.Tiles.Single(c => c.Id == "health").Detail.StartsWith("LOW")
                && live.Overview.Timeline.Any(e => e.Text == "Low health: 20% (at or below 30%)") && HudValue("fight-xp") == "114",
                $"two low unit frames record and alert once; fight unchanged ({string.Join(", ", alerts.Lows)})");
            Until(() => HudValue("health") == null);
            Check(HudValue("combat") == null && HudValue("target") == null, "unit evidence expires without more frames");
            live.HidePreview();
            Until(() => live.OcrRetirement.IsCompleted);
            Check(starts == 2 && monitor.Crop() == null && live.Overview.Mode != Provenance.Live, "combat hide retires one worker and clears cards");
            var finished = live.LastCombatWatch;
            Check(finished is { Totals: { Count: 1, Partial: 1, Xp: 114 }, Fights: [{ End: FightEnd.Stopped, Xp: 114 }], XpRead: 114, Awards: 1, AwardsComplete: true }
                && live.Overview.CombatDetail == null,
                $"stopping closes the watch once: open fight stopped and partial, awards kept, nothing republished ({finished})");
            live.HidePreview();
            Check(ReferenceEquals(finished, live.LastCombatWatch), "a second stop does not close the watch again");
            Until(() => live.HistoryWrite.IsCompleted);
            Check(history.Load() is { Problem: null, LastCharacter: "Hunter main", Entries: [{ Character: "Hunter main", Identity: "unverified", Fights: 1,
                    PartialFights: 1, XpRead: 114, Awards: 1, FightList: [{ End: "Stopped", Xp: 114 }] } saved] }
                && saved.Profile == live.SelectedProfile && live.HistoryNote.Contains("\"Hunter main\" (character unverified)"),
                $"opted in: the stopped watch is saved once with the label captured at approval ({live.HistoryNote})");
            try { Directory.Delete(historyDir, true); } catch (IOException) { }

            // P13.04 fishing through the shell: review, approve, two fields, cards and Activity.
            var fishStarts = 0;
            Task<OcrPreviewClient> OpenFish(CancellationToken stop)
            {
                fishStarts++;
                return OcrPreviewClient.StartAsync(Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe"), Path.GetTempPath(), stop, ["--fake-ocr", "fishing"]);
            }
            live.ReviewFishing("125", OpenFish);
            Check(!live.CanApproveBar && live.ReadingNote.Contains("100% UI scale"), "fishing refuses another UI scale");
            live.ReviewFishing("100", OpenFish);
            Check(live.CanApproveBar && monitor.Crop() == null && fishStarts == 0 && live.ReadingNote.Contains("chat 755 x 320"),
                $"fishing review lists both fields before OCR or capture ({live.ReadingNote})");
            live.ApproveBar();
            Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            var fishGen = Guid.NewGuid();
            ulong fishId = 0;
            void FishFrame(Func<LiveCrop, byte[]> draw)
            {
                var crop = monitor.Crop()!;
                monitor.Report(new WindowStatus(true, "fish") { Width = 3840, Height = 2036, Crop = crop, Pixels = draw(crop),
                    Identity = new(fishGen, ++fishId), CaptureNs = NumericPreview.NowNs });
                ui.Take()();
                Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            }
            byte[] Draw(LiveCrop c, bool castBar, params (int, (byte, byte, byte))[] lines) => c.Region.Height == 20
                ? FishingTests.BarPixels(c.Region.Width, 20, castBar ? 120 : 0)
                : FishingTests.ChatPixels(c.Region.Width, c.Region.Height, lines);
            Check(monitor.Crop()!.Region.Height == 20, "a fishing watch requests the cast bar first");
            FishFrame(c => Draw(c, true));                                                                  // cast bar
            FishFrame(c => Draw(c, true, (260, FishingTests.LineGreen)));                                   // chat: primes
            FishFrame(c => Draw(c, true, (228, FishingTests.LineGreen), (260, FishingTests.LineGreen)));    // chat: one new catch
            FishFrame(c => Draw(c, true));                                                                  // cast bar
            FishFrame(c => Draw(c, true, (164, FishingTests.LineGreen), (196, FishingTests.LineGreen), (228, FishingTests.LineBlue), (260, FishingTests.LineGreen)));
            string? FishValue(string id) => live.Overview.Tiles.SingleOrDefault(t => t.Id == id)?.Value;
            Check(live.Overview.Mode == Provenance.Live && FishValue("fish-catches") == "2" && FishValue("fish-skill") == "2"
                && live.Overview.Tiles.Single(t => t.Id == "fish-catches").Detail == "Raw Sagefish 2" && FishValue("fish-rate") == null
                && live.Overview.Timeline.Select(e => e.Text).Take(3).SequenceEqual(["Caught Raw Sagefish", "Fishing skill 2", "Caught Raw Sagefish"])
                && fishStarts == 1 && live.Preview == null,
                $"fishing cards and Activity from two chat fields, one OCR worker, no preview ({string.Join(", ", live.Overview.Tiles.Select(t => t.Id + "=" + t.Value))})");
            live.HidePreview();
            Until(() => live.OcrRetirement.IsCompleted);
            Check(monitor.Crop() == null && live.Overview.Mode != Provenance.Live && !live.CanApproveBar, "fishing hide retires the worker and clears cards");

            // Review finding 2: 750 ms inference, 500 ms frames, 2 s lifetime must still make progress.
            var slowDoc = new ProfileDocument("test/number-slow.json", """
                {"schemaVersion":2,"id":"test-number-slow","extends":"starter",
                 "reference":{"width":3840,"height":2036,"uiScalePercent":100},
                 "detectors":[{"id":"value.number","enabled":true,"staleAfterMs":2000}]}
                """);
            Task<OcrPreviewClient> OpenSlow(CancellationToken stop) => OcrPreviewClient.StartAsync(
                Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe"), Path.GetTempPath(), stop, ["--fake-ocr", "numeric-slow"]);
            var slowReview = live.ReviewNumberAsync("value.number", "100", (target, _) =>
                ProfileResolver.Resolve([.. catalog, slowDoc], "test-number-slow", target: target), OpenSlow);
            Until(() => slowReview.IsCompleted);
            Check(live.CanApproveBar, "slow numeric review");
            live.ApproveBar();
            Until(() => monitor.Crop() != null || live.OcrRetirement.IsCompleted);
            field = monitor.Crop()!;
            sourceId = Guid.NewGuid();
            var slowSeen = new List<(ulong Frame, ulong AgeMs)>();
            var slowClock = Stopwatch.StartNew();
            ulong slowId = 1;
            long slowAt = 0;
            while (slowClock.ElapsedMilliseconds < 4500)
            {
                if (slowClock.ElapsedMilliseconds >= slowAt) { NumberFrame(slowId++); slowAt += 500; }
                numericPump.TryRun(20);
                if (live.CurrentNumber is { } n && (slowSeen.Count == 0 || slowSeen[^1].Frame != n.Source.FrameId))
                    slowSeen.Add((n.Source.FrameId, (NumericPreview.NowNs - n.CaptureNs) / 1_000_000));
            }
            Check(slowSeen.Count >= 3 && slowSeen.Zip(slowSeen.Skip(1)).All(p => p.First.Frame < p.Second.Frame)
                && slowSeen.All(p => p.AgeMs < 2000) && live.Overview.Watch?.Analyzed >= 3,
                $"slow OCR still publishes ordered fresh readings ({string.Join(", ", slowSeen.Select(p => $"#{p.Frame}@{p.AgeMs}ms"))})");
            live.HidePreview();
            Until(() => live.OcrRetirement.IsCompleted);
            Check(live.CurrentNumber == null && monitor.Crop() == null, "hide retires slow numeric watch");
        }
        finally { SynchronizationContext.SetSynchronizationContext(priorContext); }
        Review(privateDoc);
        monitor.Report(WindowStatus.Parse("v1 frame 800 600")); ui.Take()();
        Check(monitor.Crop() == null, "resize revokes strip");
        live.RevealRegion("799", "599", "2", "1");
        Check(monitor.Crop() == null && live.Preview == null, "no clipping at client edge");
        live.RevealRegion("799", "599", "1", "1");
        var crop = monitor.Crop()!;
        Check(crop.Request == "t 800 600 799 599 1 1\n", "exact crop wire coordinates");
        Check(LiveCrop.Create("0", "0", "1921", "1", 3840, 2160) == null && LiveCrop.Create("0", "0", "1", "1081", 3840, 2160) == null, "crop budget");
        Check(crop.IdentifiedRequest == "i 800 600 799 599 1 1\n", "identified crop request");
        var reader = new MonitorReader();
        WindowStatus Decode(string bytes, LiveCrop? request) => reader.ReadAsync(
            new MemoryStream(System.Text.Encoding.Latin1.GetBytes(bytes)), request, default).GetAwaiter().GetResult();
        var packet = "v2 crop 799 599 1 1 42 123456\n\0\n\r\u00ffv1 unchanged 800 600\n";
        var legacy = LiveCrop.ReadAsync(new MemoryStream(System.Text.Encoding.Latin1.GetBytes(
            packet.Replace("v2 crop 799 599 1 1 42", "v1 crop 1 1"))), crop, default).GetAwaiter().GetResult();
        Check(legacy is { CaptureNs: 123456, Identity: null }, "legacy timestamp-only diagnostic");
        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            try
            {
                reader.ReadAsync(new MemoryStream(System.Text.Encoding.Latin1.GetBytes(packet)), crop, canceled.Token)
                    .GetAwaiter().GetResult();
                Check(false, "canceled crop published");
            }
            catch (OperationCanceledException) { Check(true, "canceled crop suppressed"); }
        }
        var cropped = Decode(packet, crop);
        Check(cropped.Pixels is [0, 10, 13, 255] && cropped.Crop == crop && cropped.CaptureNs == 123456, "binary payload preserves newlines and alpha");
        var other = LiveCrop.Create("1", "2", "1", "1", 800, 600)!;
        var second = Decode(packet.Replace("799 599", "1 2"), other);
        Check(cropped.Identity is { FrameId: 42 } && cropped.Identity == second.Identity && second.Crop == other,
            "one unchanged frame may supply distinct authorized regions");
        reader = new MonitorReader();
        Check(Decode(packet, crop).Identity != cropped.Identity, "helper restart separates reused IDs");
        Check(!Decode(packet, null).Receiving, "no unsolicited pixels");
        Check(Decode("v1 frame 800 600\r\n", null).Width == 800, "status CRLF compatibility");
        foreach (var bad in new[] { "v1 frame 800 600\n", "v1 crop 1 1 123456\nabc", "v1 crop 2 1\n", packet.Replace("800", "801"), new string('x', 97),
            packet.Replace("799", "798"), packet.Replace("42 ", "0 "), packet.Replace("42 ", "41 "),
            packet.Replace("123456", "123457"), packet.Replace("42 123456", "43 123455"),
            packet.Replace("42", "18446744073709551616"), packet[..^3], packet[..(packet.IndexOf('\n') + 3)] })
        {
            try { Decode(bad, crop); Check(false, "malformed crop accepted"); }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { Check(true, "malformed crop rejected"); }
        }
        Check(Decode(packet.Replace("42", "43"), crop).Identity is { FrameId: 43 }, "equal timestamps do not collapse different IDs");
        reader = new MonitorReader();
        monitor.Report(cropped);
        Check(monitor.Crop() == null, "only one image queued for dispatcher");
        live.HidePreview(); live.RevealRegion("799", "599", "1", "1"); ui.Take()();
        Check(live.Preview == null && monitor.Crop() != crop, "same rectangle needs fresh authorization after hide");
        monitor.Report(Decode(packet, monitor.Crop())); ui.Take()();
        Check(live.Preview?.Pixels is [0, 10, 13, 255], "unchanged frame can supply new crop");
        live.SelectedProfile = "starter";
        var delayed = new TaskCompletionSource<(NumericPreview?, OcrPreviewResult?)>();
        CancellationToken token = default;
        var pendingRead = live.ReadNumberAsync("value.number", "100", (_, _, _, _, cancel) => { token = cancel; return delayed.Task; });
        live.SelectedProfile = "second";
        Check(token.IsCancellationRequested && live.ReadingNote == "", "profile change cancels OCR");
        delayed.SetResult((null, null)); pendingRead.GetAwaiter().GetResult();
        Check(live.ReadingNote == "", "late OCR cannot republish after change");
        // Review finding 6: the shell list follows editor changes.
        live.SelectedProfile = "starter";
        var reloadRead = new TaskCompletionSource<(NumericPreview?, OcrPreviewResult?)>();
        CancellationToken reloadToken = default;
        var pendingReload = live.ReadNumberAsync("value.number", "100", (_, _, _, _, cancel) => { reloadToken = cancel; return reloadRead.Task; });
        live.ReloadProfiles("second");
        Check(!reloadToken.IsCancellationRequested && live.SelectedProfile == "starter", "another profile's calibration change keeps the reading");
        liveProfiles.Ids = ["new-local", "second", "starter"];
        live.ReloadProfiles("starter");
        Check(reloadToken.IsCancellationRequested && live.SelectedProfile == "starter" && live.Profiles.SequenceEqual(["new-local", "second", "starter"])
            && live.ProfileNote.Contains("Review the field again"), "new profile listed; changed calibration of the selection requires review");
        reloadRead.SetResult((null, null)); pendingReload.GetAwaiter().GetResult();
        liveProfiles.Fail = true;
        live.ReloadProfiles();
        Check(live.Profiles.Count == 3 && live.SelectedProfile == "starter" && live.ProfileNote.Contains("could not be read"), "failed reload keeps the list and selection");
        liveProfiles.Fail = false;
        liveProfiles.Ids = ["second"];
        live.ReloadProfiles();
        Check(live.SelectedProfile == null && live.ProfileNote.Contains("no longer available"), "removed profile clears the selection");
        liveProfiles.Ids = ["starter", "second"];
        live.ReloadProfiles();
        live.SelectedProfile = "second";
        Check(live.ProfileNote == "", "reload with an unchanged valid selection clears the note");
        live.ReadNumberAsync("value.number", "100", (_, _, _, _, _) => throw new IOException("sensitive path")).GetAwaiter().GetResult();
        Check(live.ReadingNote.StartsWith("Unknown") && !live.ReadingNote.Contains("sensitive"), "generic OCR failure");
        live.SelectedSection = Navigation.Find("settings");
        Check(live.ReadingNote == "", "navigation clears numeric preview");
        Check(live.Preview == null && monitor.Crop() == null, "navigation revokes preview");
        live.SelectedSection = Navigation.Find("overview");
        live.RevealRegion("0", "0", "1", "1");
        var beforePause = monitor.Crop()!;
        var cachedShot = new WindowStatus(true, "cached") { Width = 800, Height = 600, Crop = beforePause,
            Pixels = [1, 2, 3, 4], CaptureNs = NumericPreview.NowNs, Identity = new(Guid.NewGuid(), 101) };
        monitor.Report(cachedShot);
        live.PauseSession.Execute(null); ui.Take()();
        Check(live.Phase == ReplayPhase.LivePaused && live.PauseLabel == "Resume" && !live.CanExport
            && !live.CanPreview && live.Preview == null && monitor.Crop() == null && !live.StartSession.CanExecute(null), "pause revokes live grant and ignores queued crop");
        live.RevealRegion("0", "0", "1", "1");
        Check(monitor.Crop() == null && !monitor.Stop.IsCancellationRequested, "pause keeps pin but blocks authorization");
        live.PauseSession.Execute(null);
        Check(live.Phase == ReplayPhase.Monitoring && live.CanPreview && monitor.Crop() == null, "resume starts masked");
        live.RevealRegion("0", "0", "1", "1");
        var afterPause = monitor.Crop()!;
        monitor.Report(cachedShot with { Crop = afterPause }); ui.Take()();
        Check(live.Preview == null, "cached pre-resume timestamp rejected under new grant");
        monitor.Report(cachedShot with { Crop = afterPause, CaptureNs = NumericPreview.NowNs + 1, Identity = new(cachedShot.Identity!.Value.Generation, 102) }); ui.Take()();
        Check(live.Preview?.Crop == afterPause, "fresh post-resume crop accepted");
        monitor.Report(WindowStatus.Parse("v1 frame 801 600")); ui.Take()();
        Check(live.Preview == null && monitor.Crop() == null, "resize revokes old coordinates");
        live.PauseSession.Execute(null);
        monitor.Report(WindowStatus.Parse("v1 lost")); monitor.Done.SetResult(); ui.Take()();
        Check(live.Phase == ReplayPhase.Disconnected && live.SessionDetail.Contains("closed") && live.StartMonitor.CanExecute(null), "explicit restart after loss");
        live.StartMonitor.Execute(null);
        monitor.Report(WindowStatus.Parse("v1 frame 800 600"));
        live.StopSession.Execute(null);
        var previous = monitor.Done;
        Check(monitor.Stop.IsCancellationRequested && live.Phase == ReplayPhase.Stopping && !live.StopSession.CanExecute(null), "stop drains monitor");
        live.StartMonitor.Execute(null);
        Check(previous == monitor.Done && !live.StartMonitor.CanExecute(null) && !live.CaptureRetirement.IsCompleted, "cannot overlap workers");
        previous.SetResult(); ui.Take()(); ui.Take()();
        Check(live.Phase == ReplayPhase.Idle && live.StartMonitor.CanExecute(null), "restart enabled after retirement");
        live.StartMonitor.Execute(null);
        Check(live.Phase == ReplayPhase.Connecting, "late frame and exit ignored");
        monitor.Report(WindowStatus.Parse("v1 ambiguous")); monitor.Done.SetResult(); ui.Take()();
        Check(live.SessionDetail.Contains("Multiple"), "ambiguous selection rejected");
        live.StartMonitor.Execute(null); live.Dispose();
        Check(monitor.Stop.IsCancellationRequested && !live.StartMonitor.CanExecute(null), "shutdown cancels monitor");
        monitor.Done.SetCanceled(monitor.Stop);
        Check(live.CaptureRetirement.Wait(4000), "shutdown awaits canceled worker"); ui.Take()();
        using var blocked = new ShellViewModel(windows, provider, ui, new NoShellMemory(), new Profiles(), monitor);
        blocked.TargetPid = "4321";
        blocked.StartMonitor.Execute(null); blocked.StopSession.Execute(null);
        monitor.Done.SetException(new CaptureRetirementException(new TimeoutException())); ui.Take()();
        Check(blocked.Phase == ReplayPhase.Disconnected && !blocked.StartMonitor.CanExecute(null), "unconfirmed helper exit blocks replacement");
        blocked.StopSession.Execute(null);
        Check(!blocked.StartMonitor.CanExecute(null), "idle cannot bypass unconfirmed exit");
        return count;
    }
}
