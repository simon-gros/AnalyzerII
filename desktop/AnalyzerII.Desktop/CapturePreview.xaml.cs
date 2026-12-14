using AnalyzerII.Core.Replay;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnalyzerII.Desktop;

public partial class CapturePreview : UserControl
{
    private Recording? recording;
    private FramePixels? frame;
    private int index;
    private long revision;
    private bool busy;

    public CapturePreview() => InitializeComponent();

    private void Cover()
    {
        revision++;
        Picture.Source = null;
        Notice.Text = frame == null ? "" : "Frame hidden";
    }

    private void Reset()
    {
        recording = null;
        frame = null;
        Cover();
        Editor.Visibility = Visibility.Collapsed;
        Back.IsEnabled = Forward.IsEnabled = false;
        Details.Text = "No recording open";
        LeftPixel.Text = TopPixel.Text = "0";
        RegionWidth.Clear();
        RegionHeight.Clear();
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible && Picture != null) Reset();
    }

    private void Edit(object sender, TextChangedEventArgs e) { if (Picture != null) Cover(); }
    private void HidePixels(object sender, RoutedEventArgs e) => Cover();
    private void ClosePreview(object sender, RoutedEventArgs e) => Reset();
    private async void Previous(object sender, RoutedEventArgs e) => await Load(null, index - 1);
    private async void Next(object sender, RoutedEventArgs e) => await Load(null, index + 1);

    private async void Open(object sender, RoutedEventArgs e)
    {
        Reset();
        var dialog = new OpenFileDialog { Filter = "Analyzer recording|replay.tsv", AddToRecent = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true || !IsVisible) return;
        if (!string.Equals(Path.GetFileName(dialog.FileName), "replay.tsv", StringComparison.OrdinalIgnoreCase))
        {
            Notice.Text = "Choose replay.tsv.";
            return;
        }
        await Load(Path.GetDirectoryName(dialog.FileName), 0);
    }

    private void Enable(bool ready)
    {
        busy = !ready;
        OpenButton.IsEnabled = ready;
        Back.IsEnabled = ready && recording != null && index > 0;
        Forward.IsEnabled = ready && recording != null && index + 1 < recording.Frames.Count;
    }

    private async Task Load(string? directory, int position)
    {
        if (busy) return;
        Enable(false);
        frame = null;
        Cover();
        Editor.Visibility = Visibility.Collapsed;
        Details.Text = "Loading frame...";
        var request = revision;
        var current = recording;
        try
        {
            var (source, pixels) = await Task.Run(() =>
            {
                var replay = current ?? Recording.Open(directory!, 4 << 20);
                return (replay, replay.Load(replay.Frames[position], 64 << 20));
            });
            if (request != revision || !IsVisible) return;
            recording = source;
            frame = pixels;
            index = position;
            Details.Text = $"Frame {index + 1} of {source.Frames.Count}  |  ID {pixels.FrameId}  |  {pixels.Width} x {pixels.Height} px";
            Notice.Text = "Frame hidden";
            Editor.Visibility = Visibility.Visible;
        }
        catch (Exception ex) when (ex is RecordingException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (request != revision) return;
            Reset();
            Notice.Text = "Cannot open recording. Check replay.tsv (up to 4 MiB) and BMP frames (up to 64 MiB each).";
        }
        finally { Enable(true); }
    }

    private async void Reveal(object sender, RoutedEventArgs e) => await Display(false);
    private async void RevealFull(object sender, RoutedEventArgs e) => await Display(true);
    private async Task Display(bool full)
    {
        if (busy || frame is not FramePixels pixels) return;
        Cover();
        var all = new PreviewRegion(0, 0, pixels.Width, pixels.Height);
        var selection = full ? all : PreviewRegion.Parse(LeftPixel.Text, TopPixel.Text, RegionWidth.Text, RegionHeight.Text, pixels);
        if (selection is not PreviewRegion region)
        {
            Notice.Text = "Frame hidden. Enter a positive size and whole coordinates inside the frame.";
            return;
        }
        var request = revision;
        Enable(false);
        try
        {
            var bitmap = await Task.Run(() =>
            {
                var image = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Bgra32, null,
                    region.Render(pixels), pixels.Stride);
                image.Freeze();
                return image;
            });
            if (revision != request || !IsVisible) return;
            Picture.Source = bitmap;
            Notice.Text = region == all ? "Full frame visible - no mask" : $"Masked preview: {region.Width} x {region.Height} px at {region.X}, {region.Y}";
        }
        finally { Enable(true); }
    }
}
