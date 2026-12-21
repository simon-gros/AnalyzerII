using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnalyzerII.Core.Profiles;

namespace AnalyzerII.Desktop.Calibration;

/// <summary>
/// View for <see cref="CalibrationViewModel"/>. The canvas is sized in client pixels and scaled
/// by a layout transform, so pointer positions relative to it are client pixels at any zoom.
/// </summary>
public partial class CalibrationWindow : Window
{
    private Point? _dragStart;

    public CalibrationWindow()
    {
        InitializeComponent();
        DataContext = ViewModel;
        ViewModel.ConfirmReplace = () => MessageBox.Show(this,
                "Save unsaved calibration changes first?\n\nYes: save   No: discard   Cancel: keep editing", Title,
                MessageBoxButton.YesNoCancel, MessageBoxImage.Warning) switch
            {
                MessageBoxResult.Yes => DraftChoice.Save,
                MessageBoxResult.No => DraftChoice.Discard,
                _ => DraftChoice.Cancel,
            };
        Closing += (_, e) =>
        {
            if (!ViewModel.MayReplaceDraft())
                e.Cancel = true;
        };
        Closed += async (_, _) => await ViewModel.DisposeAsync(); // stops the OCR preview service
    }

    public CalibrationViewModel ViewModel { get; } = new();

    private static (int X, int Y) Pixel(Point p) => ((int)Math.Floor(p.X), (int)Math.Floor(p.Y));

    private void OnCanvasDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(FrameCanvas);
        FrameCanvas.CaptureMouse();
    }

    private void OnCanvasMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(FrameCanvas);
        var (x, y) = Pixel(p);
        CursorText.Text = $"x {x}  y {y}";
        if (_dragStart is not { } start)
            return;
        var (x0, y0) = Pixel(start);
        DragRect.Visibility = Visibility.Visible;
        Canvas.SetLeft(DragRect, Math.Min(x0, x));
        Canvas.SetTop(DragRect, Math.Min(y0, y));
        DragRect.Width = Math.Abs(x - x0) + 1;
        DragRect.Height = Math.Abs(y - y0) + 1;
    }

    private void OnCanvasUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragStart is not { } start)
            return;
        _dragStart = null;
        FrameCanvas.ReleaseMouseCapture();
        DragRect.Visibility = Visibility.Collapsed;
        var (x0, y0) = Pixel(start);
        var (x1, y1) = Pixel(e.GetPosition(FrameCanvas));
        if (x0 == x1 && y0 == y1)
            ViewModel.OnClientClick(x0, y0);
        else
            ViewModel.OnClientDrag(Math.Min(x0, x1), Math.Min(y0, y1), Math.Abs(x1 - x0) + 1, Math.Abs(y1 - y0) + 1);
    }

    private void OnCanvasWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
            return;
        ViewModel.Zoom *= e.Delta > 0 ? 1.25 : 0.8;
        e.Handled = true;
    }
}
