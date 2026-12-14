using System.Diagnostics;
using System.Globalization;
using System.IO;
using AnalyzerII.Core.Shell;

namespace AnalyzerII.Desktop;

internal sealed class WindowMonitor : IWindowMonitor
{
    public Task RunAsync(uint pid, Action<WindowStatus> report, CancellationToken stop) => Task.Run(async () =>
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "analyzer-capture.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        start.ArgumentList.Add("monitor-v1");
        start.ArgumentList.Add(pid.ToString(CultureInfo.InvariantCulture));
        using var child = Process.Start(start) ?? throw new IOException();
        try
        {
            while (true)
            {
                stop.ThrowIfCancellationRequested();
                child.StandardInput.BaseStream.WriteByte((byte)'p');
                child.StandardInput.BaseStream.Flush();
                var line = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6), stop);
                var status = WindowStatus.Parse(line);
                report(status);
                if (!status.Receiving) break;
                await Task.Delay(500, stop);
            }
        }
        finally
        {
            child.StandardInput.Close();
            if (!child.WaitForExit(2500)) child.Kill();
        }
    }, stop);
}
