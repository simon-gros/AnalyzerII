using AnalyzerII.Core.Shell;
using System.Windows;
using System.Windows.Threading;

namespace AnalyzerII.Desktop;

public partial class MainWindow : Window
{
    private bool light;
    public MainWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.T || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            e.Handled = true;
            if (!e.IsRepeat) SwitchTheme(this, e);
        };
    }

    private void SwitchTheme(object sender, RoutedEventArgs e)
    {
        // Replace only the palette. Existing windows keep their styles and bindings.
        var name = light ? "Dark" : "Light";
        var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Design/{name}.xaml") };
        Application.Current.Resources.MergedDictionaries[0] = palette;
        light = !light;
        ThemeButton.Content = light ? "Dark theme" : "Light theme";
    }

    private void MotionChanged(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox box && Application.Current is App app)
            app.Resources["Ui.MotionAllowed"] = box.IsChecked == false && SystemParameters.ClientAreaAnimation;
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
