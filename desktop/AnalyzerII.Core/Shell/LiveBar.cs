using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;

namespace AnalyzerII.Core.Shell;

/// Measured geometric fill, never an absolute value or a confirmed gameplay event.
public sealed record BarObservation(string Detector, CaptureIdentity Source, ulong CaptureNs, ushort BasisPoints, bool? Rested = null);

/// One field, authorization and helper generation. No pixel history or queued frames.
public sealed class BarReader
{
    public string Detector { get; }
    private readonly byte[] request;
    private readonly LiveCrop crop;
    private readonly Guid generation;
    private ulong lastFrame, lastStamp;
    private readonly ulong lifetimeNs;

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_bar_sample", ExactSpelling = true)]
    private static extern int Measure(uint version, byte[] request, nuint length, ulong frameId, ulong stamp,
        byte[] pixels, nuint size, out ushort bp, out byte mode);

    private BarReader(string detector, LiveCrop crop, Guid generation, byte[] request, uint staleMs)
    {
        Detector = detector;
        this.crop = crop;
        this.generation = generation;
        this.request = request;
        lifetimeNs = staleMs * 1_000_000UL;
    }

    public static BarReader? Create(WindowStatus image, ProfileResolution resolved, string detector)
    {
        if (image is not { Receiving: true, Crop: { IsBarStrip: true } strip, Identity: { } source }
            || source.Generation == Guid.Empty || resolved is not { Ok: true, Layout: { Exact: true } layout, Profile: { } profile }
            || layout.Target.Width != strip.ClientWidth || layout.Target.Height != strip.ClientHeight
            || profile.GetProperty("source").GetString() != "live") return null;
        foreach (var d in profile.GetProperty("detectors").EnumerateArray())
        {
            if (d.GetProperty("id").GetString() != detector || !d.GetProperty("enabled").GetBoolean()
                || d.GetProperty("kind").GetString() != "colorCoverage") continue;
            var r = strip.Region;
            var request = JsonSerializer.SerializeToUtf8Bytes(new
            {
                profile = profile.GetRawText(), detector, target = layout.Target, r.X, r.Y, r.Width, r.Height
            }, JsonSerializerOptions.Web);
            return new(detector, strip, source.Generation, request, d.GetProperty("staleAfterMs").GetUInt32());
        }
        return null;
    }

    public bool Fresh(ulong stamp, ulong now) => stamp > 0 && now >= stamp && now - stamp < lifetimeNs;
    public int RemainingMs(ulong stamp, ulong now) => Fresh(stamp, now)
        ? (int)((lifetimeNs - (now - stamp) + 999_999) / 1_000_000) : 0;

    // Called sequentially. False means no new observation, never refresh the previous deadline.
    public bool TryRead(WindowStatus image, ulong now, out ushort? value) => TryRead(image, now, out value, out _);

    public bool TryRead(WindowStatus image, ulong now, out ushort? value, out bool? rested)
    {
        rested = null;
        value = null;
        if (!image.Receiving || image.Crop != crop || image.Identity is not { } id || id.Generation != generation
            || id.FrameId <= lastFrame || image.CaptureNs < lastStamp) return false;
        lastFrame = id.FrameId;
        lastStamp = image.CaptureNs;
        if (!Fresh(lastStamp, now) || image.Width != crop.ClientWidth || image.Height != crop.ClientHeight
            || image.Pixels is not { } pixels || pixels.Length != crop.Region.Width * crop.Region.Height * 4) return true;
        var status = Measure(ProfileResolver.AbiVersion, request, (nuint)request.Length, lastFrame, lastStamp,
            pixels, (nuint)pixels.Length, out var bp, out var mode);
        if (status == 0 && bp is > 0 and <= 10000 && mode <= 2)
        {
            value = bp;
            rested = mode switch { 1 => true, 2 => false, _ => null };
        }
        return true;
    }
}

public sealed partial class ShellViewModel
{
    private readonly SemaphoreSlim barSetup = new(1, 1);
    private BarObservation? currentBar;
    public BarObservation? CurrentBar { get => currentBar; private set => Set(ref currentBar, value); }
    private BarReader? bar;
    private long barAccepted, barAnalyzed;
    private bool barBusy;
    private CancellationTokenSource? expiry;

    // Bind once. Subsequent identified strips drive analysis, not a second capture loop.
    public async Task WatchBarAsync(string detector, string scale, Func<WindowStatus, string, uint, ProfileResolution> resolve)
    {
        CancelReading();
        if (Preview is not { Crop: { IsBarStrip: true } strip } image || SelectedProfile is not string profile
            || !uint.TryParse(scale, NumberStyles.None, CultureInfo.InvariantCulture, out var uiScale) || detector.Length == 0)
        {
            ReadingNote = "Unknown: show a bar strip and choose a profile, detector ID and UI scale.";
            return;
        }
        using var job = reading = new CancellationTokenSource();
        ReadingNote = "Checking bar calibration...";
        try
        {
            await barSetup.WaitAsync(job.Token);
            BarReader? reader;
            try { reader = await Task.Run(() => BarReader.Create(image, resolve(image, profile, uiScale), detector), job.Token); }
            finally { barSetup.Release(); }
            if (reading != job || closed || requestedCrop != strip) return;
            if (reader == null) { ReadingNote = "Unknown: check exact layout and enabled colorCoverage detector."; return; }
            bar = reader;
            barAccepted = barAnalyzed = 0;
            Overview = Shell.Overview.LiveBar(reader.Detector, null, 0, 0, null);
            ReadingNote = "Bar: unknown - waiting for a fresh strip.";
            if (Preview is { } current) await ObserveBarAsync(current);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (reading == job) ReadingNote = "Unknown: could not load bar calibration.";
        }
        finally { if (reading == job) reading = null; }
    }

    private async Task ObserveBarAsync(WindowStatus image)
    {
        if (bar is not { } reader || barBusy) return;
        barBusy = true;
        try
        {
            var result = await Task.Run(() => (Changed: reader.TryRead(image, NumericPreview.NowNs, out var bp, out var rested), Value: bp, Rested: rested));
            if (bar != reader || closed || requestedCrop != image.Crop || !result.Changed) return;
            if (Preview?.Identity != image.Identity) return;
            expiry?.Cancel();
            var now = NumericPreview.NowNs;
            ulong? ageMs = image.CaptureNs > 0 && image.CaptureNs <= now ? (now - image.CaptureNs) / 1_000_000 : null;
            barAnalyzed++;
            if (result.Value is not ushort value || !reader.Fresh(image.CaptureNs, now))
            {
                CurrentBar = null;
                Overview = Shell.Overview.LiveBar(reader.Detector, null, barAccepted, barAnalyzed, ageMs);
                ReadingNote = "Bar: unknown - check freshness, track and anchors.";
                return;
            }
            CurrentBar = new(reader.Detector, image.Identity!.Value, image.CaptureNs, value, result.Rested);
            barAccepted++;
            Overview = Shell.Overview.LiveBar(reader.Detector, value, barAccepted, barAnalyzed, ageMs, rested: result.Rested);
            var mode = result.Rested switch { true => "Rested XP", false => "Normal XP", _ => "geometric fill only" };
            ReadingNote = FormattableString.Invariant($"Live bar: {value / 100m:0.00}% | {mode}");
            _ = ExpireBarAsync(reader, image.CaptureNs);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (bar == reader) { CancelReading(); ReadingNote = "Unknown: bar reader unavailable."; }
        }
        finally { barBusy = false; }
    }

    private async Task ExpireBarAsync(BarReader reader, ulong stamp)
    {
        using var timer = expiry = new CancellationTokenSource();
        try
        {
            while (reader.RemainingMs(stamp, NumericPreview.NowNs) is > 0 and var ms)
                await Task.Delay(ms, timer.Token);
            if (bar == reader && expiry == timer)
            {
                CurrentBar = null;
                Overview = Shell.Overview.LiveBar(reader.Detector, null, barAccepted, barAnalyzed, null, expired: true);
                ReadingNote = "Bar: unknown - frame expired.";
            }
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
        finally { if (expiry == timer) expiry = null; }
    }
}
