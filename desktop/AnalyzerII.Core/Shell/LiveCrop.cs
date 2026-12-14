using System.Text;
using AnalyzerII.Core.Replay;

namespace AnalyzerII.Core.Shell;

/// One authorization for one physical rectangle. Identity, not rectangle equality, gates publication.
public sealed class LiveCrop
{
    public PreviewRegion Region { get; }
    public int ClientWidth { get; }
    public int ClientHeight { get; }
    private LiveCrop(PreviewRegion region, int width, int height) => (Region, ClientWidth, ClientHeight) = (region, width, height);
    public static LiveCrop? Create(string x, string y, string w, string h, int width, int height) =>
        width is > 0 and <= 16384 && height is > 0 and <= 16384 &&
        PreviewRegion.Parse(x, y, w, h, width, height) is { Width: <= 1920, Height: <= 1080 } region
            ? new(region, width, height) : null;

    public string Request => FormattableString.Invariant(
        $"t {ClientWidth} {ClientHeight} {Region.X} {Region.Y} {Region.Width} {Region.Height}\n");

    private static async Task<string> Header(Stream stream, CancellationToken stop)
    {
        var bytes = new byte[64];
        for (var i = 0; i < bytes.Length; i++)
        {
            await stream.ReadExactlyAsync(bytes.AsMemory(i, 1), stop);
            if (bytes[i] == 10) return Encoding.ASCII.GetString(bytes, 0, i).TrimEnd('\r');
        }
        throw new InvalidDataException();
    }

    public static async Task<WindowStatus> ReadAsync(Stream stream, LiveCrop? crop, CancellationToken stop)
    {
        var header = await Header(stream, stop);
        if (crop == null) return WindowStatus.Parse(header);
        if (!header.StartsWith("v1 crop ", StringComparison.Ordinal))
        {
            var error = WindowStatus.Parse(header);
            if (error.Receiving) throw new InvalidDataException();
            return error;
        }
        var r = crop.Region;
        var prefix = FormattableString.Invariant($"v1 crop {r.Width} {r.Height} ");
        if (!header.StartsWith(prefix, StringComparison.Ordinal) || !ulong.TryParse(header.AsSpan(prefix.Length),
            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var stamp))
            throw new InvalidDataException();
        var pixels = new byte[r.Width * r.Height * 4];
        await stream.ReadExactlyAsync(pixels, stop);
        var status = WindowStatus.Parse(await Header(stream, stop));
        if (!status.Receiving || status.Width != crop.ClientWidth || status.Height != crop.ClientHeight)
            throw new InvalidDataException();
        return status with { Crop = crop, Pixels = pixels, CaptureNs = stamp };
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

    private void AcceptPreview(WindowStatus status)
    {
        if (clientWidth != status.Width || clientHeight != status.Height) HidePreview();
        clientWidth = status.Width;
        clientHeight = status.Height;
        if (status.Crop is not LiveCrop crop || crop != requestedCrop || status.Pixels?.Length != crop.Region.Width * crop.Region.Height * 4) return;
        Preview = status;
        PreviewNote = $"Live region: {crop.Region.Width} x {crop.Region.Height} px at {crop.Region.X}, {crop.Region.Y}";
    }
}
