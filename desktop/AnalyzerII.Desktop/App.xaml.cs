using System.Windows;

namespace AnalyzerII.Desktop;

public partial class App : Application
{
    /// <summary>
    /// Development entry: <c>--calibrate RECORDING_DIR [--profile ID] [--frame N]</c> opens the
    /// calibration editor directly (N is 1-based). Without arguments the main window starts.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        if (args.Length >= 2 && args[0] == "--calibrate")
        {
            string? Option(string name)
            {
                var i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }
            var window = new Calibration.CalibrationWindow();
            MainWindow = window;
            window.Show();
            if (Option("--profile") is string profile)
                window.ViewModel.SelectedProfileId = profile;
            var frame = int.TryParse(Option("--frame"), out var n) ? n - 1 : 0;
            window.ViewModel.LoadRecording(args[1], frame);
            return;
        }
        new MainWindow().Show();
    }
}