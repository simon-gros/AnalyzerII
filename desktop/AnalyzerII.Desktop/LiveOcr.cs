using System.IO;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Shell;

namespace AnalyzerII.Desktop;

internal static class LiveOcr
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static ProfileResolution Resolve(LayoutTarget target, string profile)
    {
        var catalog = ProfileCatalog.Load(DesktopProfiles.FindTracked() ?? throw new DirectoryNotFoundException(),
            ProfileCatalog.DefaultLocalDirectory);
        ProfileDocument? local = null;
        try
        {
            using var input = File.OpenRead(CalibrationDraft.DefaultPath(profile));
            if (input.Length > 1 << 20) throw new InvalidDataException();
            using var reader = new StreamReader(input);
            local = new("local calibration", reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        return ProfileResolver.Resolve(catalog.Documents, profile, local, target);
    }

    internal static async Task<OcrPreviewClient> StartWatch(CancellationToken stop)
    {
        await Gate.WaitAsync(stop);
        try
        {
            var folder = Environment.GetEnvironmentVariable("ANALYZER_OCR_MODELS");
            if (string.IsNullOrWhiteSpace(folder)) throw new DirectoryNotFoundException();
            return await OcrPreviewClient.StartAsync(FindService() ?? throw new FileNotFoundException(), folder, stop);
        }
        finally { Gate.Release(); }
    }

    internal static Task<(NumericPreview?, OcrPreviewResult?)> Read(WindowStatus image, string profile, string detector,
        uint scale, CancellationToken stop) => Task.Run<(NumericPreview?, OcrPreviewResult?)>(async () =>
    {
        await Gate.WaitAsync(stop);
        try
        {
            var resolved = Resolve(new((uint)image.Width, (uint)image.Height, scale), profile);
            var plan = NumericPreview.Prepare(image, resolved, detector);
            if (plan == null || !plan.Fresh(NumericPreview.NowNs)) return (plan, null);
            var folder = Environment.GetEnvironmentVariable("ANALYZER_OCR_MODELS");
            if (string.IsNullOrWhiteSpace(folder)) throw new DirectoryNotFoundException();
            stop.ThrowIfCancellationRequested();
            await using var service = await OcrPreviewClient.StartAsync(FindService() ?? throw new FileNotFoundException(), folder, stop);
            if (!plan.Fresh(NumericPreview.NowNs)) return (plan, null);
            var result = await service.ReadAsync(plan.Frame, plan.X, plan.Y, plan.Width, plan.Height, cancel: stop);
            return (plan, result);
        }
        finally { Gate.Release(); }
    }, stop);

    /// <summary>ANALYZER_OCR_SERVICE, next to the app, or (development) target/release above it.</summary>
    internal static string? FindService()
    {
        const string name = "analyzer-ocr-service.exe";
        if (Environment.GetEnvironmentVariable("ANALYZER_OCR_SERVICE") is { Length: > 0 } configured)
            return File.Exists(configured) ? configured : null;
        var local = Path.Combine(AppContext.BaseDirectory, name);
        if (File.Exists(local))
            return local;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "target", "release", name);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }
}
