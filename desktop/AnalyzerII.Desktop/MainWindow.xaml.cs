using AnalyzerII.Core.Shell;
using System.Windows;
using System.Windows.Threading;

namespace AnalyzerII.Desktop;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();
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
