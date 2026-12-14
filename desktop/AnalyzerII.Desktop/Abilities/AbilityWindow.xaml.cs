using AnalyzerII.Core.Abilities;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AnalyzerII.Desktop.Abilities;

public partial class AbilityWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(AbilityBoard.TickMs) };
    private AbilityBoard? board;
    public AbilityWindow()
    {
        InitializeComponent();
        SortBy.ItemsSource = AbilityView.SortNames;
        SortBy.SelectedIndex = 0;
        timer.Tick += (_, _) => {
            if (board == null || !board.Advance()) { Stop(); return; }
            Render(true);
            if (board.Position + 1 == board.Count) Stop();
        };
        Closed += (_, _) => Stop();
        SourceLabel.Text = "Choose an offline replay or the synthetic demo";
        Suggestion.Text = "No replay loaded";
        PlayButton.IsEnabled = false;
    }
    private void Open(object sender, RoutedEventArgs e)
    {
        Stop();
        var picker = new OpenFileDialog { Filter = "Ability replay (*.json)|*.json" };
        if (picker.ShowDialog(this) == true) LoadFile(picker.FileName, "Offline replay · " + Path.GetFileName(picker.FileName));
    }
    private void Demo(object sender, RoutedEventArgs e) => LoadFile(Path.Combine(AppContext.BaseDirectory, "ability-demo.json"), "Synthetic demo · not live readings");
    private void LoadFile(string path, string label)
    {
        Stop();
        try {
            using var stream = File.OpenRead(path);
            if (stream.Length > 4_194_304) throw new InvalidDataException();
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            board = AbilityBoard.Load(bytes);
            SourceLabel.Text = label;
            PlayButton.IsEnabled = board.Count > 1;
            Render(false);
        } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) {
            MessageBox.Show(this, "Could not load this file. Choose an ability replay v1 JSON file up to 4 MiB.", "Ability replay");
        }
    }
    private void Stop() { timer.Stop(); PlayButton.Content = "Play"; }
    private void Play(object sender, RoutedEventArgs e)
    {
        if (board == null) return;
        if (timer.IsEnabled) { Stop(); return; }
        if (board.Position + 1 == board.Count) { board.Restart(); Render(false); }
        timer.Start(); PlayButton.Content = "Pause";
    }
    private void Restart(object sender, RoutedEventArgs e) { Stop(); board?.Restart(); Render(false); }
    private void RaisePriority(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) { board?.Promote(id); Render(false); }
    }
    private void SortChanged(object sender, SelectionChangedEventArgs e) => Render(false);
    private void Render(bool advancing)
    {
        if (board == null) return;
        var display = board.Current;
        Cards.ItemsSource = AbilityView.Sort(display.Tiles, (AbilitySort)Math.Max(0, SortBy.SelectedIndex));
        Activity.Text = display.Activity;
        Timeline.Maximum = board.Count - 1;
        Timeline.Value = board.Position;
        Clock.Text = $"{board.Position * 0.25:0.00} / {(board.Count - 1) * 0.25:0.00} s";
        Suggestion.Text = display.Recommendation is string id ? $"Suggested next:  {id}" : "No recommendation";
        var edge = advancing && display.Alert != null;
        var flash = edge && Visual.IsEnabled && Visual.IsChecked == true && SystemParameters.ClientAreaAnimation;
        Banner.SetResourceReference(Border.BackgroundProperty, flash ? "Ui.Highlight" : "Ui.Raised");
        if (edge && Audio.IsChecked == true) System.Media.SystemSounds.Asterisk.Play();
    }
}
