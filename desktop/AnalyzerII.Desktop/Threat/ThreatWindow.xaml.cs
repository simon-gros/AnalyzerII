using System.IO;
using System.Windows;
using System.Windows.Threading;
using AnalyzerII.Core.Threat;
using Microsoft.Win32;

namespace AnalyzerII.Desktop.Threat;

public partial class ThreatWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private ThreatFrame[] frames = [];
    private int index;
    private ThreatReplay? loaded;

    public ThreatWindow()
    {
        InitializeComponent();
        timer.Tick += (_, _) => ShowFrame(index + 1);
        Closed += (_, _) => Pause();
    }

    private void Pause() { timer.Stop(); PlayButton.Content = "Play"; }
    private void Play(object sender, RoutedEventArgs e)
    {
        if (timer.IsEnabled) { Pause(); return; }
        if (index == frames.Length - 1) ShowFrame(0);
        timer.Start();
        PlayButton.Content = "Pause";
    }
    private void Restart(object sender, RoutedEventArgs e) { Pause(); ShowFrame(0); }
    private void Previous(object sender, RoutedEventArgs e) { Pause(); ShowFrame(index - 1); }
    private void Next(object sender, RoutedEventArgs e) { Pause(); ShowFrame(index + 1); }

    private void ShowFrame(int requested)
    {
        index = Math.Clamp(requested, 0, frames.Length - 1);
        if (index == frames.Length - 1) Pause();
        var f = frames[index];
        Clock.Text = $"{index / 2m:0.0} / {(frames.Length - 1) / 2m:0.0} s";
        ContextLabel.Text = $"Target: {f.Target ?? "unknown"}   |   Tank: {f.Tank ?? "unknown"}   |   Percent basis: {f.Basis}   |   Age: {f.AgeMs} ms";
        Status.Text = f.Status switch
        {
            "Entered" => "Low threat warning",
            "Active" => "Warning remains active",
            "Clear" => "No active warning",
            "Unknown" => "Insufficient evidence",
            _ => f.Status
        };
        Advice.Text = f.Advice ?? "No new recommendation";
        Rows.ItemsSource = f.Rows;
        if (loaded is null) return;
        var history = ThreatHistory.Build(loaded, index);
        History.Chart = history.Chart;
        HistoryNote.Text = "Individual readings, not the warning margin. Gaps indicate missing or unqualified evidence."
            + (history.Omitted > 0 ? $" {history.Omitted} more traces omitted." : "");
    }

    private async void Demo(object sender, RoutedEventArgs e) =>
        await Load(Path.Combine(AppContext.BaseDirectory, "threat-demo.json"), "Synthetic demo - not live readings");
    private async void Open(object sender, RoutedEventArgs e)
    {
        Pause();
        var picker = new OpenFileDialog { Filter = "Threat replay (*.json)|*.json" };
        if (picker.ShowDialog(this) == true) await Load(picker.FileName, Path.GetFileName(picker.FileName));
    }
    private async Task Load(string path, string label)
    {
        Pause();
        Controls.IsEnabled = false;
        Transport.IsEnabled = false;
        loaded = null;
        History.Chart = null;
        HistoryNote.Text = "";
        frames = [];
        Rows.ItemsSource = null;
        ContextLabel.Text = RuleLabel.Text = Advice.Text = Clock.Text = "";
        SourceLabel.Text = label;
        Status.Text = "Loading replay...";
        try
        {
            var replay = await Task.Run(() =>
            {
                using var stream = File.OpenRead(path);
                if (stream.Length > 4_194_304) throw new InvalidDataException();
                var bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                return ThreatReplay.Load(bytes);
            });
            loaded = replay;
            frames = replay.Frames;
            RuleLabel.Text = replay.RuleText;
            Transport.IsEnabled = frames.Length > 1;
            ShowFrame(0);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Text.Json.JsonException or DllNotFoundException or EntryPointNotFoundException)
        {
            Status.Text = "Load failed. Check the v1 replay and matching AnalyzerII native library.";
        }
        finally { Controls.IsEnabled = true; }
    }
}
