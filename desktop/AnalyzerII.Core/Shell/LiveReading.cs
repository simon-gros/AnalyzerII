using AnalyzerII.Core.Ocr;

namespace AnalyzerII.Core.Shell;

public sealed partial class ShellViewModel
{
    private CancellationTokenSource? reading;
    private string readingNote = "";
    public string ReadingNote { get => readingNote; private set => Set(ref readingNote, value); }

    public void CancelReading()
    {
        CancelAlerts();
        combatProposal?.Reader.Dispose();
        combatProposal = null;
        var oldCombat = combat;
        combat = null;
        oldCombat?.Stop.Cancel();
        fishingProposal = null;
        var oldFishing = fishing;
        fishing = null;
        oldFishing?.Stop.Cancel();
        if (oldFishing != null) PreviewNote = "Preview hidden";
        if (oldCombat != null) PreviewNote = "Preview hidden";
        numberProposal = null;
        var oldNumbers = numbers;
        numbers = null;
        oldNumbers?.Stop.Cancel();
        CurrentNumber = null;
        proposal?.Dispose();
        proposal = null;
        Raise(nameof(CanApproveBar));
        latestBarIdentity = null;
        if (requestedCrop is { AnalysisOnly: true })
        {
            requestedCrop = null;
            PreviewNote = "Preview hidden";
        }
        if ((bar != null || oldNumbers != null || oldCombat != null || oldFishing != null) && Overview.Mode == Provenance.Live)
            Overview = Shell.Overview.Empty with { Banner = "Monitoring stopped. No live reading." };
        bar?.Dispose();
        bar = null;
        CurrentBar = null;
        expiry?.Cancel();
        var old = reading;
        reading = null;
        old?.Cancel();
        ReadingNote = "";
    }

    // Called on the WPF dispatcher. Snapshot identity is retained across async work, never across a hide or profile edit.
    public async Task ReadNumberAsync(string detector, string scale,
        Func<WindowStatus, string, string, uint, CancellationToken, Task<(NumericPreview? Plan, OcrPreviewResult? Result)>> read)
    {
        CancelReading();
        if (Preview is not { Crop: { } crop } image || SelectedProfile is not string profile || detector.Length == 0
            || !uint.TryParse(scale, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var uiScale)
            || uiScale == 0)
        {
            ReadingNote = "Unknown: show a live region and choose a profile, numeric detector ID and UI scale.";
            return;
        }
        using var job = reading = new CancellationTokenSource();
        ReadingNote = "Checking snapshot...";
        try
        {
            await OcrRetirement.WaitAsync(job.Token);
            var (plan, result) = await read(image, profile, detector, uiScale, job.Token);
            if (reading != job || requestedCrop != crop || closed) return;
            if (plan == null) { ReadingNote = "Unknown: check live calibration, enabled field, crop bounds and anchors."; return; }
            var now = NumericPreview.NowNs;
            if (!plan.Fresh(now)) { ReadingNote = "Unknown: snapshot expired."; return; }
            if (result == null || plan.Qualify(result, now) is not decimal number)
            {
                ReadingNote = "Unknown: no single high-confidence number.";
                return;
            }
            ReadingNote = $"Snapshot: {number} | Medium score {result.MinConfidence:P2} | not a live metric";
            var remaining = plan.StaleMs - (int)((now - image.CaptureNs) / 1_000_000);
            await Task.Delay(remaining, job.Token);
            if (reading == job) ReadingNote = "Unknown: snapshot expired.";
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (reading == job) ReadingNote = "Unknown: check profile, OCR service and ANALYZER_OCR_MODELS.";
        }
        finally { if (reading == job) reading = null; }
    }
}
