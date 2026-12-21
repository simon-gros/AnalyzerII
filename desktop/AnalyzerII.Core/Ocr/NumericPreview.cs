using System.Diagnostics;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Replay;
using AnalyzerII.Core.Shell;

namespace AnalyzerII.Core.Ocr;

/// One diagnostic snapshot, never a detector event. All coordinates below are relative to the authorized crop.
public sealed record NumericPreview(FramePixels Frame, int X, int Y, int Width, int Height, int FloorBp, int StaleMs)
{
    public CaptureIdentity? Identity { get; init; }
    public static ulong NowNs => (ulong)((decimal)Stopwatch.GetTimestamp() * 1_000_000_000 / Stopwatch.Frequency);
    public bool Fresh(ulong now) => Frame.MonotonicNs > 0 && now >= Frame.MonotonicNs
        && now - Frame.MonotonicNs < (ulong)StaleMs * 1_000_000;

    public static NumericPreview? Prepare(WindowStatus image, ProfileResolution resolved, string detector)
    {
        if (!image.Receiving || image.Crop is not LiveCrop crop || image.Pixels is not byte[] pixels
            || resolved is not { Ok: true, Layout: { } layout, Profile: { } profile }
            || profile.GetProperty("source").GetString() != "live" || layout.Target.Width != crop.ClientWidth
            || layout.Target.Height != crop.ClientHeight || image.Width != crop.ClientWidth || image.Height != crop.ClientHeight)
            return null;
        var area = crop.Region;
        if (pixels.Length != area.Width * area.Height * 4) return null;
        var frame = new FramePixels(image.Identity?.FrameId ?? 0, image.CaptureNs, area.Width, area.Height, pixels);
        foreach (var d in profile.GetProperty("detectors").EnumerateArray())
        {
            if (d.GetProperty("id").GetString() != detector || !d.GetProperty("enabled").GetBoolean()
                || d.GetProperty("kind").GetString() != "ocrNumber") continue;
            var region = layout.Regions.SingleOrDefault(r => r.Id == d.GetProperty("region").GetString());
            if (region == null || region.Anchors.Length == 0) return null;
            int x = region.X - area.X, y = region.Y - area.Y;
            if (x < 0 || y < 0 || x > area.Width - region.Width || y > area.Height - region.Height) return null;
            foreach (var id in region.Anchors)
            {
                var a = layout.Anchors.SingleOrDefault(a => a.Id == id);
                if (a == null || frame.Rgb(a.X - area.X, a.Y - area.Y) is not { } rgb
                    || Math.Abs(rgb.R - a.Rgb[0]) > a.Tolerance || Math.Abs(rgb.G - a.Rgb[1]) > a.Tolerance
                    || Math.Abs(rgb.B - a.Rgb[2]) > a.Tolerance) return null;
            }
            return new(frame, x, y, region.Width, region.Height, Math.Max(9500, d.GetProperty("confidenceFloorBp").GetInt32()),
                d.GetProperty("staleAfterMs").GetInt32()) { Identity = image.Identity };
        }
        return null;
    }

    public decimal? Qualify(OcrPreviewResult result, ulong now) => Fresh(now) && result is
        { Ok: true, Provider: "pp-ocrv6-medium" or "pp-ocrv6-medium-cpu", MinConfidence: double score and <= 1 }
        && score >= FloorBp / 10000.0 ? result.Number : null;
}
