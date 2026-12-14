using System.Buffers.Binary;
using System.Globalization;

namespace AnalyzerII.Core.Replay;

/// <summary>One manifest entry; pixels are decoded on demand with <see cref="Recording.Load"/>.</summary>
public sealed record RecordingFrame(ulong FrameId, ulong MonotonicNs, string File);

/// <summary>Decoded BGRA8 pixels, top-down, stride = width * 4. Alpha is 255 unless the file had real alpha.</summary>
public sealed record FramePixels(ulong FrameId, ulong MonotonicNs, int Width, int Height, byte[] Bgra)
{
    public int Stride => Width * 4;

    /// <summary>Returns (R, G, B) at a client pixel, or null outside the frame.</summary>
    public (byte R, byte G, byte B)? Rgb(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
            return null;
        var i = y * Stride + x * 4;
        return (Bgra[i + 2], Bgra[i + 1], Bgra[i]);
    }
}

public sealed class RecordingException(string code, string message) : Exception(message)
{
    /// <summary>One of the docs/REPLAY.md error codes (bad_header, malformed_line, decode_failed, ...).</summary>
    public string Code { get; } = code;
}

/// <summary>
/// Managed reader for analyzer replay directories (docs/REPLAY.md, manifest v1 and the documented
/// BMP subset). Used by calibration tooling; the native reader remains authoritative for live
/// analysis. Opening validates the manifest only; frames decode on demand and are never cached.
/// </summary>
public sealed class Recording
{
    public const long MaxFileBytes = 1L << 30;
    public const int MaxDimension = 16384;

    public string Directory { get; }
    public IReadOnlyList<RecordingFrame> Frames { get; }

    private Recording(string directory, List<RecordingFrame> frames)
    {
        Directory = directory;
        Frames = frames;
    }

    public static Recording Open(string directory, long maxManifestBytes = long.MaxValue)
    {
        var path = Path.Combine(directory, "replay.tsv");
        string[] lines;
        try
        {
            using var input = File.OpenRead(path);
            if (input.Length > maxManifestBytes) throw new RecordingException("file_too_large", "manifest too large");
            using var reader = new StreamReader(input);
            lines = reader.ReadToEnd().Split('\n');
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RecordingException("io_error", $"cannot read {path}: {e.Message}");
        }
        if (lines[0].TrimEnd('\r') != "# analyzer-replay v1")
            throw new RecordingException("bad_header", "line 1: expected '# analyzer-replay v1'");
        var frames = new List<RecordingFrame>();
        for (var n = 1; n < lines.Length; n++)
        {
            var line = lines[n].TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#')
                continue;
            var at = $"line {n + 1}";
            var c = line.Split('\t');
            if (c.Length != 3 || !Unsigned(c[0], out var id) || !Unsigned(c[1], out var ns))
                throw new RecordingException("malformed_line", $"{at}: expected frame_id<TAB>monotonic_ns<TAB>file");
            if (!PlainFileName(c[2]))
                throw new RecordingException("bad_file_name", $"{at}: file must be a plain name in the replay directory");
            if (frames.Count > 0 && id <= frames[^1].FrameId)
                throw new RecordingException("frame_id_not_increasing", $"{at}: frame_id must increase");
            if (frames.Count > 0 && ns < frames[^1].MonotonicNs)
                throw new RecordingException("timestamp_regressed", $"{at}: monotonic_ns went backwards");
            frames.Add(new RecordingFrame(id, ns, c[2]));
        }
        if (frames.Count == 0)
            throw new RecordingException("empty", "manifest lists no frames");
        return new Recording(directory, frames);
    }

    public FramePixels Load(RecordingFrame frame, long maxBytes = MaxFileBytes)
    {
        var path = Path.Combine(Directory, frame.File);
        byte[] bytes;
        try
        {
            using var input = File.OpenRead(path);
            if (input.Length > Math.Min(maxBytes, MaxFileBytes))
                throw new RecordingException("file_too_large", "frame exceeds byte limit");
            bytes = new byte[input.Length];
            input.ReadExactly(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RecordingException("io_error", $"cannot read {frame.File}: {e.Message}");
        }
        var (w, h, bgra) = DecodeBmp(bytes) ?? throw new RecordingException("decode_failed", $"{frame.File} is not a supported BMP");
        return new FramePixels(frame.FrameId, frame.MonotonicNs, w, h, bgra);
    }

    /// <summary>64-bit FNV-1a over BGRA8 top-down pixels, as printed by analyzer-replay.</summary>
    public static ulong Fnv1a64(ReadOnlySpan<byte> data)
    {
        var h = 0xcbf29ce484222325UL;
        foreach (var b in data)
            h = (h ^ b) * 0x100000001b3UL;
        return h;
    }

    private static bool Unsigned(string s, out ulong value) =>
        ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && s.Length > 0;

    private static bool PlainFileName(string name)
    {
        if (name.Length == 0 || name is "." or ".." || name[^1] is '.' or ' ')
            return false;
        foreach (var ch in name)
            if (ch < 0x20 || ch == 0x7f || "/\\:*?\"<>|".Contains(ch))
                return false;
        return true;
    }

    /// <summary>Strict decoder for the subset in docs/REPLAY.md; returns null on any violation.</summary>
    public static (int Width, int Height, byte[] Bgra)? DecodeBmp(ReadOnlySpan<byte> b)
    {
        if (b.Length < 54 || b[0] != 'B' || b[1] != 'M')
            return null;
        uint U32(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt32LittleEndian(s[o..]);
        var offset = (long)U32(b, 10);
        var header = U32(b, 14);
        if (header is not (40 or 108 or 124) || 14 + header > b.Length)
            return null;
        var width = BinaryPrimitives.ReadInt32LittleEndian(b[18..]);
        var height = BinaryPrimitives.ReadInt32LittleEndian(b[22..]);
        var planes = BinaryPrimitives.ReadUInt16LittleEndian(b[26..]);
        var bpp = BinaryPrimitives.ReadUInt16LittleEndian(b[28..]);
        var compression = U32(b, 30);
        if (planes != 1 || width <= 0 || height == 0 || height == int.MinValue)
            return null;
        var rows = Math.Abs(height);
        if (width > MaxDimension || rows > MaxDimension)
            return null;
        var realAlpha = false;
        if (compression == 3)
        {
            // A 40-byte header is followed by three masks (no alpha); V4/V5 carry four inside.
            if (bpp != 32 || b.Length < 14 + 40 + 16)
                return null;
            uint r = U32(b, 54), g = U32(b, 58), bl = U32(b, 62);
            var a = header == 40 ? 0u : U32(b, 66);
            if (r != 0x00ff0000 || g != 0x0000ff00 || bl != 0x000000ff || a is not (0 or 0xff000000))
                return null;
            realAlpha = a == 0xff000000;
        }
        else if (compression != 0 || bpp is not (24 or 32))
        {
            return null;
        }
        var stride = ((long)width * bpp / 8 + 3) / 4 * 4;
        var minOffset = 14L + header + (compression == 3 && header == 40 ? 12 : 0);
        if (offset < minOffset || offset + stride * rows > b.Length)
            return null;
        var outStride = width * 4;
        var bgra = new byte[(long)outStride * rows];
        for (var y = 0; y < rows; y++)
        {
            var src = b.Slice((int)(offset + stride * (height > 0 ? rows - 1 - y : y)), (int)stride);
            var dst = bgra.AsSpan(y * outStride, outStride);
            for (var x = 0; x < width; x++)
            {
                var s = x * bpp / 8;
                dst[x * 4] = src[s];
                dst[x * 4 + 1] = src[s + 1];
                dst[x * 4 + 2] = src[s + 2];
                dst[x * 4 + 3] = bpp == 32 && realAlpha ? src[s + 3] : (byte)255;
            }
        }
        return (width, rows, bgra);
    }
}
