namespace AnalyzerII.Desktop;

public partial class MainWindow : System.Windows.Window
{
    public MainWindow() => InitializeComponent();

    private void OnCalibration(object sender, System.Windows.RoutedEventArgs e) =>
        new Calibration.CalibrationWindow { Owner = this }.Show();
}
