namespace AnalyzerII.Desktop;

public partial class MainWindow : System.Windows.Window
{
    public MainWindow() => InitializeComponent();

    private void OnAbilities(object sender, System.Windows.RoutedEventArgs e) =>
        new Abilities.AbilityWindow { Owner = this }.Show();

    private void OnCalibration(object sender, System.Windows.RoutedEventArgs e) =>
        new Calibration.CalibrationWindow { Owner = this }.Show();
}
