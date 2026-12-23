using System.Globalization;
using System.Text;
using AnalyzerII.Core.Replay;

namespace AnalyzerII.Core.Shell;

/// One authorization for one physical rectangle. Identity, not rectangle equality, gates publication.
public sealed class LiveCrop
{
    public bool CombatPoll { get; internal set; }
    public bool AnalysisOnly { get; private init; }
    public bool IsBarStrip { get; private init; }
    public PreviewRegion Region { get; }
    public int ClientWidth { get; }
    public int ClientHeight { get; }
    private LiveCrop(PreviewRegion region, int width, int height) => (Region, ClientWidth, ClientHeight) = (region, width, height);
    public static LiveCrop? Create(string x, string y, string w, string h, int width, int height) =>
        width is > 0 and <= 16384 && height is > 0 and <= 16384 &&
        PreviewRegion.Parse(x, y, w, h, width, height) is { Width: <= 1920, Height: <= 1080 } region
            ? new(region, width, height) : null;

    public static LiveCrop? CreateBarStrip(string x, string y, string w, string h, int width, int height) =>
        width is > 0 and <= 16384 && height is > 0 and <= 16384 &&
        PreviewRegion.Parse(x, y, w, h, width, height) is { Width: <= 4096, Height: <= 32 } region
            ? new(region, width, height) { IsBarStrip = true } : null;

    public static LiveCrop? AnalysisField(PreviewRegion region, int width, int height) =>
        region is { Width: > 0 and <= 1920, Height: > 0 and <= 1080, X: >= 0, Y: >= 0 }
        && width is > 0 and <= 16384 && height is > 0 and <= 16384
        && region.X <= width - region.Width && region.Y <= height - region.Height
            ? new(region, width, height) { AnalysisOnly = true } : null;

    internal static LiveCrop? AnalysisStrip(PreviewRegion region, int width, int height) =>
        region is { Width: > 0 and <= 4096, Height: > 0 and <= 32, X: >= 0, Y: >= 0 }
        && width is > 0 and <= 16384 && height is > 0 and <= 16384
        && region.X <= width - region.Width && region.Y <= height - region.Height
            ? new(region, width, height) { IsBarStrip = true, AnalysisOnly = true } : null;

    private string Command(char command) => FormattableString.Invariant(
        $"{command} {ClientWidth} {ClientHeight} {Region.X} {Region.Y} {Region.Width} {Region.Height}\n");
    public string Request => IsBarStrip ? throw new InvalidOperationException("Strips require identified capture.") : Command('t');
    public string IdentifiedRequest => Command(IsBarStrip ? 's' : 'i');

    // Legacy timestamp-only diagnostic. Never promote v1 pixels to an identified observation.
    public static Task<WindowStatus> ReadAsync(Stream stream, LiveCrop? crop, CancellationToken stop) =>
        MonitorReader.DecodeAsync(stream, crop, null, stop);
}

/// One sequential reader per helper pipe. A new helper always starts a new source generation.
public sealed class MonitorReader
{
    private readonly Guid generation = Guid.NewGuid();
    private ulong lastId, lastNs;

    private static async Task<string> Header(Stream stream, CancellationToken stop)
    {
        var bytes = new byte[96];
        for (var i = 0; i < bytes.Length; i++)
        {
            await stream.ReadExactlyAsync(bytes.AsMemory(i, 1), stop);
            if (bytes[i] == 10) return Encoding.ASCII.GetString(bytes, 0, i).TrimEnd('\r');
        }
        throw new InvalidDataException();
    }

    public Task<WindowStatus> ReadAsync(Stream stream, LiveCrop? crop, CancellationToken stop) =>
        DecodeAsync(stream, crop, this, stop);

    internal static async Task<WindowStatus> DecodeAsync(Stream stream, LiveCrop? crop, MonitorReader? reader, CancellationToken stop)
    {
        if (reader == null && crop is { IsBarStrip: true }) throw new InvalidDataException();
        var header = await Header(stream, stop);
        if (crop == null) return WindowStatus.Parse(header);
        if (!header.StartsWith(reader == null ? "v1 crop " : "v2 crop ", StringComparison.Ordinal))
        {
            var error = WindowStatus.Parse(header);
            if (error.Receiving || header.StartsWith("v1 crop ", StringComparison.Ordinal) || header.StartsWith("v2 crop ", StringComparison.Ordinal)) throw new InvalidDataException();
            return error;
        }
        var r = crop.Region;
        static bool Parse(string text, out ulong value) => ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        ulong stamp, id = 0;
        if (reader == null)
        {
            var prefix = FormattableString.Invariant($"v1 crop {r.Width} {r.Height} ");
            if (!header.StartsWith(prefix, StringComparison.Ordinal) || !Parse(header[prefix.Length..], out stamp))
                throw new InvalidDataException();
        }
        else
        {
            var prefix = FormattableString.Invariant($"v2 crop {r.X} {r.Y} {r.Width} {r.Height} ");
            if (!header.StartsWith(prefix, StringComparison.Ordinal)
                || header[prefix.Length..].Split(' ') is not [var frameText, var stampText]
                || !Parse(frameText, out id) || !Parse(stampText, out stamp)
                || id == 0 || stamp == 0 || id < reader.lastId || stamp < reader.lastNs
                || (id == reader.lastId && stamp != reader.lastNs))
                throw new InvalidDataException();
        }
        var pixels = new byte[r.Width * r.Height * 4];
        await stream.ReadExactlyAsync(pixels, stop);
        var status = WindowStatus.Parse(await Header(stream, stop));
        if (!status.Receiving || status.Width != crop.ClientWidth || status.Height != crop.ClientHeight)
            throw new InvalidDataException();
        stop.ThrowIfCancellationRequested();
        if (reader != null) (reader.lastId, reader.lastNs) = (id, stamp);
        return status with { Crop = crop, Pixels = pixels, CaptureNs = stamp, Identity = reader == null ? null : new(reader.generation, id) };
    }
}

public sealed partial class ShellViewModel
{
    private int clientWidth, clientHeight;
    private volatile LiveCrop? requestedCrop;
    private WindowStatus? preview;
    private string previewNote = "Preview hidden";
    public WindowStatus? Preview { get => preview; private set => Set(ref preview, value); }
    public string PreviewNote { get => previewNote; private set => Set(ref previewNote, value); }
    public bool CanPreview => Phase == ReplayPhase.Monitoring;

    public void HidePreview()
    {
        CancelReading();
        requestedCrop = null;
        Preview = null;
        PreviewNote = "Preview hidden";
    }

    public void RevealRegion(string x, string y, string width, string height)
    {
        HidePreview();
        if (!CanPreview || SelectedSection.Id != "overview") return;
        requestedCrop = LiveCrop.Create(x, y, width, height, clientWidth, clientHeight);
        PreviewNote = requestedCrop == null ? "Hidden: enter a region inside the client, up to 1920 x 1080." : "Waiting for region...";
    }

    public void RevealBarStrip(string x, string y, string width, string height)
    {
        HidePreview();
        if (!CanPreview || SelectedSection.Id != "overview") return;
        requestedCrop = LiveCrop.CreateBarStrip(x, y, width, height, clientWidth, clientHeight);
        PreviewNote = requestedCrop == null ? "Hidden: enter a bar strip inside the client, up to 4096 x 32." : "Waiting for bar strip...";
    }

    private void AcceptPreview(WindowStatus status)
    {
        if (clientWidth != status.Width || clientHeight != status.Height) HidePreview();
        clientWidth = status.Width;
        clientHeight = status.Height;
        if (status.Crop is not LiveCrop crop || crop != requestedCrop || status.Pixels?.Length != crop.Region.Width * crop.Region.Height * 4) return;
        if (resumeAfterNs != 0 && status.CaptureNs <= resumeAfterNs) return;
        if (crop.IsBarStrip && status.Identity == null) return;
        if (crop.AnalysisOnly)
        {
            if (status.CaptureNs <= approvedAfterNs) return;
            if (combat != null) { OfferCombat(status); return; }
            if (fishing != null) { OfferFishing(status); return; }
            if (!crop.IsBarStrip) { numbers?.Offer(status); return; }
            if (bar == null) return;
            latestBarIdentity = status.Identity;
            _ = ObserveBarAsync(status);
            return; // Never publish the packet or create a preview bitmap.
        }
        Preview = status;
        latestBarIdentity = status.Identity;
        if (crop.IsBarStrip) _ = ObserveBarAsync(status);
        var label = crop.IsBarStrip ? "Live bar strip" : "Live region";
        PreviewNote = $"{label}: {crop.Region.Width} x {crop.Region.Height} px at {crop.Region.X}, {crop.Region.Y}";
    }
}
