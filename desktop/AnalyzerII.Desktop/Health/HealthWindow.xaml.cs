using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using AnalyzerII.Core.Health;
using Microsoft.Win32;

namespace AnalyzerII.Desktop.Health;

public partial class HealthWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private HealthCard[][] frames = [];
    private byte[]? loaded;
    private int index;
    public HealthWindow()
    {
        InitializeComponent();
        timer.Tick += (_, _) => { if (index + 1 < frames.Length) { index++; Render(); } if (index + 1 >= frames.Length) Stop(); };
        Closed += (_, _) => Stop();
    }
    private void Stop() { timer.Stop(); PlayButton.Content = "Play"; }
    private void Play(object sender, RoutedEventArgs e)
    {
        if (timer.IsEnabled) { Stop(); return; }
        if (index + 1 >= frames.Length) Restart(sender,e);
        timer.Start(); PlayButton.Content = "Pause";
    }
    private void Restart(object sender, RoutedEventArgs e) { Stop(); index = 0; Render(); }
    private void Render()
    {
        if (frames.Length == 0) return;
        Clock.Text = $"{index / 2m:0.0} / {(frames.Length - 1) / 2m:0.0} s";
        Cards.ItemsSource = frames[index];
        var alerts = frames[index].Where(c => c.Alert).Select(c => c.Id).ToArray();
        var trend = HealthTrend.Build(frames, index);
        Trend.Chart = trend.Chart;
        TrendNote.Text = "One shared 0-100% scale. Gaps are frames where an entity was absent, stale or had no readable percentage."
            + (trend.OmittedEntities > 0 ? $" {trend.OmittedEntities} more entities are not charted (limit {HealthTrend.MaxEntities})." : "");
        Notice.Text = alerts.Length > 0 ? "Low health: " + string.Join(", ", alerts) : frames[index].Length == 0 ? "No visible entities" : "No new threshold crossing";
    }
    private async void Demo(object sender, RoutedEventArgs e) => await Load(Path.Combine(AppContext.BaseDirectory,"health-demo.json"), "Synthetic demo · not live readings");
    private async void Open(object sender, RoutedEventArgs e)
    {
        Stop(); var picker = new OpenFileDialog { Filter = "Health replay (*.json)|*.json" };
        if (picker.ShowDialog(this) == true) await Load(picker.FileName, "Offline replay · " + Path.GetFileName(picker.FileName));
    }
    private async void Apply(object sender, RoutedEventArgs e)
    {
        if (loaded != null) await Load(null, SourceLabel.Text);
        else Notice.Text = "Choose a replay to apply these settings.";
    }
    private async Task Load(string? path, string label)
    {
        Stop();
        var percent = Unit.SelectedIndex == 0;
        static bool Parse(string text, out int n) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        if (!Parse(Low.Text,out var low) || !Parse(Gap.Text,out var gap) || gap == 0 || (percent && (long)low + gap > 100)
            || !Parse(Samples.Text,out var samples) || samples is < 1 or > 60 || !Parse(Stale.Text,out var stale) || stale is < 500 or > 60000)
        {
            Notice.Text = "Use whole numbers: positive reset gap, threshold + gap ≤ 100 for %, 1–60 samples, stale 500–60000 ms.";
            return;
        }
        var scale = percent ? 100UL : 1UL;
        var rule = new HealthRule(percent, (ulong)low*scale, (ulong)gap*scale, samples, stale,
            Heal.IsChecked == true, ControlEnemy.IsChecked == true, Simulate.IsChecked == true);
        Controls.IsEnabled = Settings.IsEnabled = AdviceSettings.IsEnabled = false;
        try {
            var bytes = loaded;
            if (path != null) {
                using var stream = File.OpenRead(path);
                if (stream.Length > 4_194_304) throw new InvalidDataException();
                bytes = new byte[stream.Length]; await stream.ReadExactlyAsync(bytes);
            }
            frames = await Task.Run(() => HealthReplay.Load(bytes!,rule));
            loaded = bytes; SourceLabel.Text = label; index = 0; PlayButton.IsEnabled = frames.Length > 1;
            var unit = percent ? "%" : " HP";
            RuleLabel.Text = $"Active: ≤ {low}{unit} for {samples} samples · reset at {(long)low+gap}{unit} · stale after {stale} ms" +
                (rule.HealAllies ? " \u00b7 Heal allies" : "") + (rule.ControlEnemies ? " \u00b7 Control enemies" : "") +
                (rule.Simulate ? " \u00b7 Simulator on" : "");
            Render();
        } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or DllNotFoundException or EntryPointNotFoundException) {
            Notice.Text = "Load failed. Check the v1 replay and matching AnalyzerII native library.";
        } finally { Controls.IsEnabled = Settings.IsEnabled = AdviceSettings.IsEnabled = true; }
    }
}
