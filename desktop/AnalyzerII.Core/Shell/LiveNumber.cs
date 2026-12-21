using System.Globalization;
using System.Threading.Channels;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Profiles;

namespace AnalyzerII.Core.Shell;

public sealed record NumberObservation(string Detector, CaptureIdentity Source, ulong CaptureNs, decimal Value,
    string Unit, double Score, long InferenceMicros);

internal sealed record NumberPlan(ProfileResolution Profile, string Detector, string Unit, LiveCrop Crop, ulong IntervalNs,
    Func<CancellationToken, Task<OcrPreviewClient>> Start)
{
    public static NumberPlan? Create(ProfileResolution profile, LayoutTarget target, string detector,
        Func<CancellationToken, Task<OcrPreviewClient>> start)
    {
        if (profile is not { Ok: true, Layout: { Exact: true } layout, Profile: { } json } || layout.Target != target
            || json.GetProperty("source").GetString() != "live") return null;
        foreach (var d in json.GetProperty("detectors").EnumerateArray())
        {
            if (d.GetProperty("id").GetString() != detector || !d.GetProperty("enabled").GetBoolean()
                || d.GetProperty("kind").GetString() != "ocrNumber") continue;
            var field = layout.Regions.SingleOrDefault(r => r.Id == d.GetProperty("region").GetString());
            if (field is not { Anchors.Length: > 0 } || (long)field.Width * field.Height > OcrPreviewClient.MaxCropPixels) return null;
            int x = field.X, y = field.Y, right = x + field.Width, bottom = y + field.Height;
            foreach (var id in field.Anchors)
            {
                var a = layout.Anchors.SingleOrDefault(a => a.Id == id);
                if (a == null) return null;
                x = Math.Min(x, a.X); y = Math.Min(y, a.Y);
                right = Math.Max(right, a.X + 1); bottom = Math.Max(bottom, a.Y + 1);
            }
            var crop = LiveCrop.AnalysisField(new(x, y, right - x, bottom - y), (int)target.Width, (int)target.Height);
            return crop == null ? null : new(profile, detector, d.GetProperty("unit").GetString()!, crop,
                json.GetProperty("pollIntervalMs").GetUInt64() * 1_000_000UL, start);
        }
        return null;
    }
}

public sealed partial class ShellViewModel
{
    private NumberPlan? numberProposal;
    private NumberWatch? numbers;
    private NumberObservation? currentNumber;
    public NumberObservation? CurrentNumber { get => currentNumber; private set => Set(ref currentNumber, value); }
    public Task OcrRetirement { get; private set; } = Task.CompletedTask;

    private sealed class NumberWatch(NumberPlan plan)
    {
        public readonly NumberPlan Plan = plan;
        public readonly CancellationTokenSource Stop = new();
        public readonly Channel<WindowStatus> Frames = Channel.CreateBounded<WindowStatus>(new BoundedChannelOptions(1)
            { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
        public CaptureIdentity? Latest;
        /// Highest frame published. Answers publish in frame order even if a newer frame is already
        /// queued: superseding every answer would starve the watch when OCR is slower than the poll interval.
        public ulong Published;
        private ulong lastStamp;
        public long Accepted, Analyzed;

        public void Offer(WindowStatus image)
        {
            if (image.Identity is not { FrameId: > 0 } id || id.Generation == Guid.Empty || image.CaptureNs == 0) return;
            if (Latest is { } last && (last.Generation != id.Generation || id.FrameId <= last.FrameId
                || image.CaptureNs <= lastStamp || image.CaptureNs - lastStamp < Plan.IntervalNs)) return;
            Latest = id;
            lastStamp = image.CaptureNs;
            Frames.Writer.TryWrite(image);
        }
    }

    public async Task ReviewNumberAsync(string detector, string scale, Func<LayoutTarget, string, ProfileResolution> resolve,
        Func<CancellationToken, Task<OcrPreviewClient>> start)
    {
        HidePreview();
        if (!CanPreview || SelectedSection.Id != "overview" || SelectedProfile is not string profile || detector.Length == 0
            || !uint.TryParse(scale, NumberStyles.None, CultureInfo.InvariantCulture, out var uiScale) || uiScale == 0)
        {
            ReadingNote = "Choose a live profile, numeric detector ID and UI scale.";
            return;
        }
        var target = new LayoutTarget((uint)clientWidth, (uint)clientHeight, uiScale);
        using var job = reading = new CancellationTokenSource();
        ReadingNote = "Checking numeric field and anchors...";
        try
        {
            await barSetup.WaitAsync(job.Token);
            NumberPlan? plan;
            try { plan = await Task.Run(() => NumberPlan.Create(resolve(target, profile), target, detector, start), job.Token); }
            finally { barSetup.Release(); }
            if (reading != job || closed || !CanPreview) return;
            if (plan == null) { ReadingNote = "Check exact layout, enabled ocrNumber detector and 1920 x 1080 capture limit."; return; }
            var r = plan.Crop.Region;
            ReadingNote = $"{profile} / {detector}: {r.Width} x {r.Height} px at {r.X}, {r.Y}. Includes anchors. Only the field goes to local OCR. Not capturing yet.";
            numberProposal = plan;
            Raise(nameof(CanApproveBar));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (reading == job) ReadingNote = "Unknown: could not resolve numeric calibration.";
        }
        finally { if (reading == job) reading = null; }
    }

    private void StartNumber(NumberPlan plan)
    {
        numberProposal = null;
        Raise(nameof(CanApproveBar));
        var watch = numbers = new NumberWatch(plan);
        ReadingNote = "Starting local OCR...";
        Overview = Shell.Overview.LiveNumber(plan.Detector, plan.Unit, null, 0, 0, null);
        OcrRetirement = RunNumbersAsync(watch, OcrRetirement);
    }

    private async Task RunNumbersAsync(NumberWatch watch, Task previous)
    {
        var plan = watch.Plan;
        var stop = watch.Stop.Token;
        try
        {
            await previous;
            stop.ThrowIfCancellationRequested();
            await using var service = await Task.Run(() => plan.Start(stop), stop);
            stop.ThrowIfCancellationRequested();
            approvedAfterNs = NumericPreview.NowNs;
            requestedCrop = plan.Crop;
            PreviewNote = "Watching numeric field without preview.";
            ReadingNote = "Waiting for a fresh numeric field.";
            while (true)
            {
                var image = await watch.Frames.Reader.ReadAsync(stop);
                var (snapshot, result) = await Task.Run(async () =>
                {
                    var sample = NumericPreview.Prepare(image, plan.Profile, plan.Detector);
                    var answer = sample != null && sample.Fresh(NumericPreview.NowNs)
                        ? await service.ReadAsync(sample.Frame, sample.X, sample.Y, sample.Width, sample.Height, cancel: stop) : null;
                    return (sample, answer);
                }, stop);
                stop.ThrowIfCancellationRequested();
                if (numbers != watch || closed || requestedCrop != plan.Crop) return;
                if (image.Identity is not { } shown || watch.Latest is not { } latest
                    || shown.Generation != latest.Generation || shown.FrameId <= watch.Published) continue;
                watch.Published = shown.FrameId;
                expiry?.Cancel();
                var now = NumericPreview.NowNs;
                watch.Analyzed++;
                CurrentNumber = null;
                if (result != null && snapshot?.Qualify(result, now) is decimal value)
                {
                    watch.Accepted++;
                    CurrentNumber = new(plan.Detector, image.Identity!.Value, image.CaptureNs, value, plan.Unit,
                        result.MinConfidence!.Value, result.Micros);
                    ReadingNote = $"Medium score {result.MinConfidence:P2} | OCR {result.Micros / 1000.0:0.0} ms";
                    _ = ExpireNumberAsync(watch, image.CaptureNs, snapshot.StaleMs);
                }
                else ReadingNote = "Unknown: check anchors, freshness and numeric confidence.";
                Overview = Shell.Overview.LiveNumber(plan.Detector, plan.Unit, CurrentNumber?.Value, watch.Accepted,
                    watch.Analyzed, now >= image.CaptureNs ? (now - image.CaptureNs) / 1_000_000 : null);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (numbers == watch)
            {
                CancelReading();
                ReadingNote = "OCR stopped. Check local service and ANALYZER_OCR_MODELS, then review again.";
            }
        }
        finally { watch.Stop.Dispose(); }
    }

    private async Task ExpireNumberAsync(NumberWatch watch, ulong stamp, int staleMs)
    {
        using var timer = expiry = new CancellationTokenSource();
        var deadline = stamp + (ulong)staleMs * 1_000_000;
        try
        {
            while (NumericPreview.NowNs is var now && now < deadline)
                await Task.Delay((int)((deadline - now + 999_999) / 1_000_000), timer.Token);
            if (numbers != watch || expiry != timer) return;
            CurrentNumber = null;
            ReadingNote = "Unknown: numeric frame expired.";
            Overview = Shell.Overview.LiveNumber(watch.Plan.Detector, watch.Plan.Unit, null, watch.Accepted, watch.Analyzed, null);
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
        finally { if (expiry == timer) expiry = null; }
    }
}
