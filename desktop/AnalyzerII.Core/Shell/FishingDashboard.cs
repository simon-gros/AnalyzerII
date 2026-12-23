using System.Globalization;
using System.Threading.Channels;
using AnalyzerII.Core.Ocr;

namespace AnalyzerII.Core.Shell;

/// <summary>P13.04 Fishing in Overview: cards and Activity for one live fishing watch.</summary>
internal static class FishingOverview
{
    /// Catches per hour need at least this much watch time, so two quick catches never read as hundreds per hour.
    public const ulong RateWarmupNs = 60_000_000_000UL;

    private static OverviewTile Card(string id, string title, string? value, string detail) => new(id, title, value, detail, Provenance.Live, "P13");

    public static OverviewSnapshot Render(FishingWatch? w, IReadOnlyList<TimelineEntry> activity, ulong nowNs)
    {
        static string Minutes(ulong ns) => ns >= 3_600_000_000_000UL
            ? string.Create(CultureInfo.InvariantCulture, $"{ns / 3_600_000_000_000UL} h {ns / 60_000_000_000UL % 60:00} min")
            : string.Create(CultureInfo.InvariantCulture, $"{ns / 60_000_000_000UL}:{ns / 1_000_000_000UL % 60:00}");
        var watched = w?.FirstNs is ulong first && nowNs > first ? nowNs - first : 0;
        string? rate = w is { Catches: var n } && watched >= RateWarmupNs
            ? (n * 3600e9 / watched).ToString("N1", CultureInfo.InvariantCulture) : null;
        var byFish = w is { ByItem.Count: > 0 } ? string.Join(" | ", w.ByItem.Select(p => $"{p.Item} {p.Units}")) : "No catch yet";
        return new(Provenance.Live,
            "LIVE | Fishing | Counts new \"You receive loot\" chat lines with fishing evidence. Unread or faded lines can be missed; nothing is guessed.",
            [
                Card("fish-catches", "Catches", w?.Catches.ToString(CultureInfo.InvariantCulture), byFish),
                Card("fish-rate", "Catches per hour", rate, watched >= RateWarmupNs
                    ? $"Over {Minutes(watched)} of watch time, gaps included" : "Needs 1 minute of watch time"),
                Card("fish-last", "Since last catch", w?.LastCatchNs is ulong last && nowNs >= last ? Minutes(nowNs - last) : null,
                    w?.LastCatchNs == null ? "No catch this watch" : "Watch time"),
                Card("fish-skill", "Fishing skill", w?.SkillLevel?.ToString(CultureInfo.InvariantCulture), "Last skill-up seen this watch"),
                Card("fish-loot", "Other loot", w?.OtherLoot.ToString(CultureInfo.InvariantCulture), "Loot without fishing evidence (not counted as catches)"),
                Card("fish-unread", "Unread chat lines", w?.UnreadLines.ToString(CultureInfo.InvariantCulture), $"{w?.Frames ?? 0} frames ({w?.CastFrames ?? 0} with the cast bar)")
            ], null, [.. activity]);
    }

    public static string Describe(FishingEvent e) => e.Kind switch
    {
        FishingEventKind.Catch => $"Caught {e.Item}{(e.Quantity > 1 ? $" x{e.Quantity}" : "")}",
        FishingEventKind.Loot => $"Loot (not fishing): {e.Item}{(e.Quantity > 1 ? $" x{e.Quantity}" : "")}",
        _ => $"Fishing skill {e.Level}"
    };
}

public sealed partial class ShellViewModel
{
    private sealed record FishingPlan(FishingCalibration Calibration, Func<CancellationToken, Task<OcrPreviewClient>> Start);
    private sealed class FishingSession
    {
        public readonly CancellationTokenSource Stop = new();
        public readonly Channel<WindowStatus> Frames = Channel.CreateBounded<WindowStatus>(1);
        public readonly List<TimelineEntry> Activity = [];
        public CaptureIdentity? Last;
        public ulong Stamp;
    }
    private FishingPlan? fishingProposal;
    private FishingSession? fishing;

    /// <summary>Check the client and propose the chat and cast-bar fields. Requests no pixels.</summary>
    public void ReviewFishing(string scale, Func<CancellationToken, Task<OcrPreviewClient>> start)
    {
        HidePreview();
        var calibration = FishingCalibration.Measured4K;
        if (!CanPreview || SelectedSection.Id != "overview" || clientWidth != 3840 || clientHeight != 2036 || scale != "100"
            || LiveCrop.AnalysisField(calibration.Chat, clientWidth, clientHeight) is not { } chat
            || LiveCrop.AnalysisField(calibration.CastBar, clientWidth, clientHeight) is not { } cast)
        {
            ReadingNote = "Fishing needs a 3840 x 2036 client at 100% UI scale (calibrated 2026-12-23).";
            return;
        }
        static string Bounds(LiveCrop c) => $"{c.Region.Width} x {c.Region.Height} px at {c.Region.X}, {c.Region.Y}";
        fishingProposal = new(calibration, start);
        ReadingNote = $"Fishing: chat {Bounds(chat)}; cast bar {Bounds(cast)}. Local OCR reads chat lines. Not capturing yet.";
        Raise(nameof(CanApproveBar));
    }

    private void StartFishing(FishingPlan plan)
    {
        fishingProposal = null;
        Raise(nameof(CanApproveBar));
        var session = fishing = new FishingSession();
        ReadingNote = "Starting local fishing OCR...";
        Overview = FishingOverview.Render(null, [], 0);
        OcrRetirement = RunFishingAsync(session, plan, OcrRetirement);
    }

    private void OfferFishing(WindowStatus frame)
    {
        if (fishing is not { } session || frame.Identity is not { FrameId: > 0 } id || id.Generation == Guid.Empty) return;
        if (session.Last is { } last)
        {
            if (id.Generation != last.Generation) { HidePreview(); return; }
            if (id.FrameId <= last.FrameId || frame.CaptureNs <= session.Stamp) return;
        }
        if (frame.CaptureNs > NumericPreview.NowNs) return;
        session.Last = id;
        session.Stamp = frame.CaptureNs;
        requestedCrop = null; // No more pixels until this observation has been analyzed.
        session.Frames.Writer.TryWrite(frame);
    }

    private async Task RunFishingAsync(FishingSession session, FishingPlan plan, Task previous)
    {
        var stop = session.Stop.Token;
        try
        {
            await previous;
            stop.ThrowIfCancellationRequested();
            await using var watch = FishingWatch.Create(plan.Calibration, clientWidth, clientHeight, plan.Start)
                ?? throw new InvalidOperationException("fishing fields");
            approvedAfterNs = NumericPreview.NowNs;
            PreviewNote = "Watching fishing without preview.";
            ReadingNote = "Waiting for chat frames.";
            while (true)
            {
                requestedCrop = watch.NextCrop();
                var frame = await session.Frames.Reader.ReadAsync(stop);
                var events = await Task.Run(() => watch.ObserveAsync(frame, stop), stop);
                stop.ThrowIfCancellationRequested();
                if (fishing != session || closed) return;
                foreach (var e in events)
                {
                    session.Activity.Insert(0, new TimelineEntry(0, FishingOverview.Describe(e), ElapsedNs: e.AtNs >= approvedAfterNs ? e.AtNs - approvedAfterNs : 0));
                    if (session.Activity.Count > 8) session.Activity.RemoveAt(8);
                }
                Overview = FishingOverview.Render(watch, session.Activity, frame.CaptureNs);
                ReadingNote = string.Create(CultureInfo.InvariantCulture,
                    $"Fishing: {watch.Frames} frames | {watch.Catches} catches | {watch.UnreadLines} unread lines");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (fishing == session)
            {
                CancelReading();
                ReadingNote = "Fishing stopped. Check local OCR, then review again.";
            }
        }
        finally { session.Stop.Dispose(); }
    }
}
