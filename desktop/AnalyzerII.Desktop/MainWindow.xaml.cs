using System.Collections.Immutable;
using AnalyzerII.Core.Shell;
using System.Windows;
using System.Windows.Threading;

namespace AnalyzerII.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Reflect the loaded preferences; the handlers below see no change and do not save.
        AlertRows.ItemsSource = AlertDraft.From(Appearance.Current);
        Motion.IsChecked = Appearance.Current.ReduceMotion;
        HistoryOptIn.IsChecked = Appearance.Current.CombatHistory;
        ShowTheme();
        Report(Appearance.LastProblem, "Appearance settings ignored: ");
        Loaded += (_, _) => { if (Sidebar.SelectedItem is not null) Sidebar.ScrollIntoView(Sidebar.SelectedItem); };
        // Window-wide shortcuts run in the preview phase: the sidebar list would otherwise
        // consume Ctrl+PageDown/PageUp as its own paging keys.
        PreviewKeyDown += (_, e) =>
        {
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            var shell = DataContext as ShellViewModel;
            switch (e.Key)
            {
                case System.Windows.Input.Key.T:
                    e.Handled = true;
                    if (!e.IsRepeat) SwitchTheme(this, e);
                    break;
                case System.Windows.Input.Key.PageDown or System.Windows.Input.Key.PageUp when shell is not null:
                    e.Handled = true;
                    (e.Key == System.Windows.Input.Key.PageDown ? shell.NextSection : shell.PreviousSection).Execute(null);
                    Sidebar.ScrollIntoView(Sidebar.SelectedItem);
                    break;
            }
        };
    }

    private void RegisterAlerts(object sender, RoutedEventArgs e) => AlertNotice.Text = WindowsAlerts.Register();

    private async void TestAlert(object sender, RoutedEventArgs e)
    {
        var button = (FrameworkElement)sender;
        button.IsEnabled = false;
        try { AlertNotice.Text = await WindowsAlerts.TestAsync(); }
        finally { button.IsEnabled = true; }
    }

    private void ResetAlerts(object sender, RoutedEventArgs e)
    {
        AlertRows.ItemsSource = AlertDraft.From(UiPreferences.Default);
        AlertNotice.Text = "Defaults loaded. Choose Save alerts to keep them.";
    }

    private void PreviewAlert(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AlertDraft draft }) draft.ShowPreview();
    }

    private void SaveAlerts(object sender, RoutedEventArgs e)
    {
        var rules = ImmutableDictionary.CreateBuilder<string, AlertPolicy>();
        foreach (AlertDraft row in AlertRows.ItemsSource)
        {
            if (row.Read() is not AlertPolicy policy)
            {
                AlertNotice.Text = row.Preview();
                return;
            }
            rules.Add(row.Id, policy);
        }
        var problem = Appearance.Change(Appearance.Current with { Alerts = rules.ToImmutable() });
        AlertNotice.Text = problem is null ? "Alert preferences saved locally." : "Not saved to disk: " + problem;
    }

    private AnalyzerII.Core.History.CombatHistoryStore? History => (DataContext as ShellViewModel)?.History;

    private void HistoryChanged(object sender, RoutedEventArgs e)
    {
        // Raised during InitializeComponent before preferences are reflected; ignore that pass.
        if (HistoryNotice is null || HistoryOptIn.IsChecked is not bool keep) return;
        if (History is { } store)
        {
            store.Enabled = keep;
            var (entries, _, problem) = store.Load();
            HistoryNotice.Text = keep ? AnalyzerII.Core.History.CombatHistoryStore.Summary(entries.Count, problem)
                : "Off. Existing history is kept until you delete it.";
        }
        if (keep != Appearance.Current.CombatHistory) Report(Appearance.Change(Appearance.Current with { CombatHistory = keep }));
    }

    private void OpenHistory(object sender, RoutedEventArgs e)
    {
        if (History is not { } store) return;
        var folder = System.IO.Path.GetDirectoryName(store.Path)!;
        if (!System.IO.Directory.Exists(folder)) { HistoryNotice.Text = "No history folder yet."; return; }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
    }

    private void DeleteHistory(object sender, RoutedEventArgs e)
    {
        if (History is not { } store) return;
        if (MessageBox.Show(this, "Delete all saved combat history on this PC? This cannot be undone.", "Delete combat history",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        HistoryNotice.Text = store.Delete() ?? "Combat history deleted.";
    }

    private void SwitchTheme(object sender, RoutedEventArgs e)
    {
        var current = Appearance.Current;
        Report(Appearance.Change(current with { Theme = current.Theme == UiTheme.Light ? UiTheme.Dark : UiTheme.Light }));
        ShowTheme();
    }

    private void MotionChanged(object sender, RoutedEventArgs e)
    {
        // Raised during InitializeComponent too, before preferences are reflected; ignore that pass.
        if (ThemeButton is null || Motion.IsChecked is not bool reduce) return;
        Report(Appearance.Change(Appearance.Current with { ReduceMotion = reduce }));
    }

    private void ShowTheme()
    {
        var light = Appearance.Current.Theme == UiTheme.Light;
        ThemeButton.Content = light ? "Dark theme" : "Light theme";
        System.Windows.Automation.AutomationProperties.SetName(ThemeButton, light ? "Switch to dark theme" : "Switch to light theme");
    }

    internal void ReportSave(string? problem) => Report(problem);

    private void ResetReading(object sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.CancelReading();
    private async void ReviewStrip(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
            await shell.WatchBarAsync(DetectorId.Text, OcrScale.Text, LiveOcr.Resolve, prepareOnly: true);
    }
    private void ApproveStrip(object sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.ApproveBar();
    private async void WatchBar(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
            await shell.WatchBarAsync(DetectorId.Text, OcrScale.Text, LiveOcr.Resolve);
    }

    private async void ReviewCombat(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
            await shell.ReviewCombatAsync(OcrScale.Text, LiveOcr.Resolve, LiveOcr.StartWatch);
    }

    private void ReviewFishing(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell) shell.ReviewFishing(OcrScale.Text, LiveOcr.StartWatch);
    }

    private async void ReviewNumber(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
            await shell.ReviewNumberAsync(DetectorId.Text, OcrScale.Text, LiveOcr.Resolve, LiveOcr.StartWatch);
    }

    private async void ReadNumber(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
            await shell.ReadNumberAsync(DetectorId.Text, OcrScale.Text, LiveOcr.Read);
    }

    private void CoverLive(object sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.HidePreview();
    private void ShowBarStrip(object sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.RevealBarStrip(
        LiveX.Text, LiveY.Text, LiveWidth.Text, LiveHeight.Text);
    private void ShowLive(object sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.RevealRegion(
        LiveX.Text, LiveY.Text, LiveWidth.Text, LiveHeight.Text);

    private async void ExportMetrics(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel shell || shell.Snapshot() is not ReplayExport snapshot) return;
        ExportNotice.Text = "";
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save replay metrics to a new file",
            FileName = "health-replay", Filter = "JSON (*.json)|*.json|CSV (*.csv)|*.csv",
            AddExtension = true, AddToRecent = false, OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true) return;
        var path = dialog.FileName;
        ExportButton.SetCurrentValue(IsEnabledProperty, false);
        try
        {
            await Task.Run(() => snapshot.SaveNew(path));
            ExportNotice.Text = $"Saved {snapshot.Count} synthetic replay frames. No names or images included.";
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ExportNotice.Text = "Not saved. Choose a new .json or .csv filename in a writable folder.";
        }
        finally { ExportButton.GetBindingExpression(IsEnabledProperty)?.UpdateTarget(); }
    }

    // ---- Event log (P08.05) ----

    private const long MaxEventFileBytes = 64L * 1024 * 1024;
    private int eventLoad;

    private void OpenEvents(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open analyzer events",
            Filter = "Analyzer events (*.ndjson)|*.ndjson|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true) LoadEvents(dialog.FileName, System.IO.Path.GetFileName(dialog.FileName));
    }

    private void ExampleEvents(object sender, RoutedEventArgs e) =>
        LoadEvents(System.IO.Path.Combine(AppContext.BaseDirectory, "event-demo.ndjson"), "Example events (bundled)");

    /// <summary>Read and validate off the UI thread; only the newest request is shown.</summary>
    private async void LoadEvents(string path, string name)
    {
        if (DataContext is not ShellViewModel shell) return;
        var ticket = ++eventLoad;
        EventLogData data;
        try
        {
            data = await Task.Run(() =>
            {
                var info = new System.IO.FileInfo(path);
                if (info.Length > MaxEventFileBytes)
                    return new EventLogData(name, [], 0, AnalyzerII.Core.Events.StreamStatus.Empty,
                        $"File is larger than {MaxEventFileBytes / (1024 * 1024)} MiB; not loaded.");
                return EventLogData.Parse(System.IO.File.ReadAllBytes(path), name);
            });
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            data = new EventLogData(name, [], 0, AnalyzerII.Core.Events.StreamStatus.Empty, "The file could not be read: " + ex.Message);
        }
        if (ticket == eventLoad) shell.EventLog.Show(data);
    }

    private void SortEvents(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not System.Windows.Controls.GridViewColumnHeader { Column: { } column } || DataContext is not ShellViewModel shell) return;
        var name = (column.Header as string)?.TrimEnd(' ', '▲', '▼');
        if (name is null || !SortColumns.TryGetValue(name, out var sort)) return;
        shell.EventLog.SortBy(sort);
        var view = (System.Windows.Controls.GridView)EventRows.View;
        foreach (var c in view.Columns)
        {
            var plain = (c.Header as string)?.TrimEnd(' ', '▲', '▼');
            c.Header = plain == name ? plain + (shell.EventLog.Descending ? " ▼" : " ▲") : plain;
        }
    }

    private static readonly Dictionary<string, EventSort> SortColumns = new()
    {
        ["Seq"] = EventSort.Sequence, ["Time"] = EventSort.Time, ["Type"] = EventSort.Type, ["Entity"] = EventSort.Entity,
        ["Signal"] = EventSort.Signal, ["Value"] = EventSort.Value, ["Quality"] = EventSort.Quality, ["Confidence"] = EventSort.Confidence,
    };

    private void Report(string? problem, string prefix = "Appearance not saved: ")
    {
        // A change is applied either way; only persistence failed.
        PreferenceNotice.Text = problem is null ? "" : prefix + problem;
        PreferenceNotice.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }
}

internal sealed class UiDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public void Post(Action publish)
    {
        if (!dispatcher.HasShutdownStarted) dispatcher.InvokeAsync(publish);
    }
}

internal sealed class ToolWindows(Window owner) : IToolWindows
{
    /// Profile list or calibration changed in an editor: saved profile id, or null for a list refresh.
    public Action<string?>? CalibrationChanged { get; set; }

    public void Open(Tool tool)
    {
        Window window = tool switch
        {
            Tool.Calibration => OpenCalibration(),
            Tool.Abilities => new Abilities.AbilityWindow(),
            Tool.Health => new Health.HealthWindow(),
            Tool.Threat => new Threat.ThreatWindow(),
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };
        window.Owner = owner;
        window.Show();
    }

    private Calibration.CalibrationWindow OpenCalibration()
    {
        var editor = new Calibration.CalibrationWindow();
        editor.ViewModel.CatalogChanged += id => CalibrationChanged?.Invoke(id);
        editor.Closed += (_, _) => CalibrationChanged?.Invoke(null);
        return editor;
    }
}

// Instantiated only by the XAML designer. No filesystem, capture or native calls.
public sealed class ShellPreview
{
    public string Status => "Designer preview - synthetic replay counts";
    public DemoCounts Counts => new(24, 17, 13);
}
