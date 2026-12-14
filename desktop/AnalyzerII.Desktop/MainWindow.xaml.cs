namespace AnalyzerII.Desktop;

public partial class MainWindow : System.Windows.Window
{
    public MainWindow() => InitializeComponent();

    private void OnThreat(object sender, System.Windows.RoutedEventArgs e) =>
        new Threat.ThreatWindow { Owner = this }.Show();

    private void OnHealth(object sender, System.Windows.RoutedEventArgs e) =>
        new Health.HealthWindow { Owner = this }.Show();

    private void OnAbilities(object sender, System.Windows.RoutedEventArgs e) =>
        new Abilities.AbilityWindow { Owner = this }.Show();

    private void OnCalibration(object sender, System.Windows.RoutedEventArgs e) =>
        new Calibration.CalibrationWindow { Owner = this }.Show();
}
