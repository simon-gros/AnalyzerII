using System.Diagnostics;
using System.Globalization;
using System.IO;
using AnalyzerII.Core.Shell;

namespace AnalyzerII.Desktop;

internal sealed class WindowMonitor : IWindowMonitor
{
    /// <summary>Pause between polls. 500 ms for single-field watches; the combat HUD alternates crops
    /// and uses a shorter pause so floating numbers are seen at least twice in their life.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromMilliseconds(500);

    public Task RunAsync(uint pid, Func<LiveCrop?> getCrop, Action<WindowStatus> report, CancellationToken stop) => Task.Run(async () =>
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "analyzer-capture.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        start.ArgumentList.Add("monitor-v1");
        start.ArgumentList.Add(pid.ToString(CultureInfo.InvariantCulture));
        using var child = Process.Start(start) ?? throw new IOException();
        var reader = new MonitorReader();
        using var output = new BufferedStream(child.StandardOutput.BaseStream);
        try
        {
            while (true)
            {
                stop.ThrowIfCancellationRequested();
                var crop = getCrop();
                child.StandardInput.BaseStream.Write(System.Text.Encoding.ASCII.GetBytes(crop?.IdentifiedRequest ?? "p"));
                child.StandardInput.BaseStream.Flush();
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
                deadline.CancelAfter(TimeSpan.FromSeconds(6));
                // Redirected process pipes may block in an OS read despite token cancellation.
                // Bound the wait too; finally retires this helper rather than reusing its stream.
                var status = await reader.ReadAsync(output, crop, deadline.Token).WaitAsync(deadline.Token);
                stop.ThrowIfCancellationRequested();
                report(status);
                if (!status.Receiving) break;
                await Task.Delay(crop?.CombatPoll == true ? TimeSpan.FromMilliseconds(200) : Interval, stop);
            }
        }
        finally
        {
            try { child.StandardInput.Close(); }
            finally
            {
                try
                {
                    if (!child.WaitForExit(2500))
                    {
                        try { child.Kill(); }
                        catch (InvalidOperationException) when (child.HasExited) { }
                        if (!child.WaitForExit(2500)) throw new TimeoutException();
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    throw new CaptureRetirementException(ex);
                }
            }
        }
    }, stop);
}

internal sealed class LiveBitmap : System.Windows.Data.IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not WindowStatus { Crop: { Region: var region }, Pixels: byte[] pixels }) return null;
        var image = System.Windows.Media.Imaging.BitmapSource.Create(region.Width, region.Height, 96, 96,
            System.Windows.Media.PixelFormats.Bgra32, null, pixels, region.Width * 4);
        image.Freeze();
        return image;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
