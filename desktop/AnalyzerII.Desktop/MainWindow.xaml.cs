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
        Motion.IsChecked = Appearance.Current.ReduceMotion;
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
    public void Open(Tool tool)
    {
        Window window = tool switch
        {
            Tool.Calibration => new Calibration.CalibrationWindow(),
            Tool.Abilities => new Abilities.AbilityWindow(),
            Tool.Health => new Health.HealthWindow(),
            Tool.Threat => new Threat.ThreatWindow(),
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };
        window.Owner = owner;
        window.Show();
    }
}

// Instantiated only by the XAML designer. No filesystem, capture or native calls.
public sealed class ShellPreview
{
    public string Status => "Designer preview - synthetic replay counts";
    public DemoCounts Counts => new(24, 17, 13);
}
