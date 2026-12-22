using System.Windows;

namespace AnalyzerII.Desktop;

public partial class App : Application
{
    /// <summary>
    /// Development entry: <c>--calibrate RECORDING_DIR [--profile ID] [--frame N]</c> opens the
    /// calibration editor directly (N is 1-based). Without arguments the main window starts.
    /// <c>--ui-settings PATH</c> uses another appearance file (tests), instead of
    /// %LOCALAPPDATA%\AnalyzerII\settings\ui.json.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        string? Option(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        Appearance.Load(Option("--ui-settings"));
        if (Option("--calibrate") is string recording)
        {
            var window = new Calibration.CalibrationWindow();
            MainWindow = window;
            window.Show();
            if (Option("--profile") is string profile)
                window.ViewModel.SelectedProfileId = profile;
            var frame = int.TryParse(Option("--frame"), out var n) ? n - 1 : 0;
            window.ViewModel.LoadRecording(recording, frame);
            return;
        }
        var windowShell = new MainWindow();
        MainWindow = windowShell;
        var tools = new ToolWindows(windowShell);
        var shell = new AnalyzerII.Core.Shell.ShellViewModel(
            tools, new AnalyzerII.Core.Shell.BundledDemos(AppContext.BaseDirectory),
            new UiDispatcher(windowShell.Dispatcher), new ShellMemory(windowShell.ReportSave), new DesktopProfiles(), new WindowMonitor(), new WindowsAlerts(),
            new AnalyzerII.Core.History.CombatHistoryStore(AnalyzerII.Core.History.CombatHistoryStore.DefaultDirectory) { Enabled = Appearance.Current.CombatHistory });
        windowShell.DataContext = shell;
        tools.CalibrationChanged = shell.ReloadProfiles;
        // P33.09: shipped reference pack; a missing or invalid pack leaves the XP card explaining why.
        shell.LevelTable = AnalyzerII.Core.Reference.LevelExperienceTable.LoadFile(
            System.IO.Path.Combine(AppContext.BaseDirectory, "reference", "forever-progression-2026-12-21-v1.json"), out var levelError);
        if (levelError != null) System.Diagnostics.Trace.TraceWarning("Level table not loaded: {0}", levelError);
        var playback = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(AnalyzerII.Core.Health.HealthTrend.FrameSeconds)
        };
        playback.Tick += (_, _) => shell.AdvanceDemo();
        shell.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(shell.Phase))
                playback.IsEnabled = shell.Phase == AnalyzerII.Core.Shell.ReplayPhase.Playing;
        };
        // Keep the dispatcher alive while an owned helper closes its pipe and exits.
        var closingCapture = false;
        windowShell.Closing += async (_, args) =>
        {
            if (shell.CaptureRetirement.IsCompleted && shell.OcrRetirement.IsCompleted) return;
            args.Cancel = true;
            if (closingCapture) return;
            closingCapture = true;
            shell.Dispose();
            await Task.Yield(); // Never call Close reentrantly from Closing.
            await Task.WhenAll(shell.CaptureRetirement, shell.OcrRetirement);
            windowShell.Close();
        };
        windowShell.Closed += (_, _) => { playback.Stop(); shell.Dispose(); };
        windowShell.Show();
    }
}