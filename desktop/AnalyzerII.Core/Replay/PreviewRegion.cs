using System.Globalization;

namespace AnalyzerII.Core.Replay;

/// Visible rectangle in physical frame pixels. Everything else is opaque black.
public readonly record struct PreviewRegion(int X, int Y, int Width, int Height)
{
    public static PreviewRegion? Parse(string x, string y, string width, string height, FramePixels frame) =>
        Parse(x, y, width, height, frame.Width, frame.Height);

    public static PreviewRegion? Parse(string x, string y, string width, string height, int clientWidth, int clientHeight)
    {
        static bool Number(string s, out int n) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        if (!Number(x, out var left) || !Number(y, out var top) || !Number(width, out var w) || !Number(height, out var h))
            return null;
        var region = new PreviewRegion(left, top, w, h);
        return region.Fits(clientWidth, clientHeight) ? region : null;
    }

    private bool Fits(int width, int height) => X >= 0 && Y >= 0 && Width > 0 && Height > 0
        && Width <= width && Height <= height && X <= width - Width && Y <= height - Height;

    // Redact before scaling or handing pixels to WPF. Never overlay a mask on the original bitmap.
    public byte[] Render(FramePixels frame)
    {
        if (!Fits(frame.Width, frame.Height) || frame.Width > Recording.MaxDimension || frame.Height > Recording.MaxDimension
            || frame.Bgra.Length != frame.Stride * frame.Height) throw new InvalidDataException();
        var result = new byte[frame.Bgra.Length];
        for (var i = 3; i < result.Length; i += 4) result[i] = 255;
        for (var row = Y; row < Y + Height; row++)
        {
            var offset = row * frame.Stride + X * 4;
            frame.Bgra.AsSpan(offset, Width * 4).CopyTo(result.AsSpan(offset));
        }
        return result;
    }
}
