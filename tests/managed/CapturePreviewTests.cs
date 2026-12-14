using AnalyzerII.Core.Replay;

internal static class CapturePreviewTests
{
    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Capture preview: " + description); }
        var path = Path.Combine(AppContext.BaseDirectory, "replay");
        var recording = Recording.Open(path, 4 << 20);
        var f = recording.Load(recording.Frames[0], 64 << 20);
        Check(f.Width == 5 && f.Height == 3, "fixture dimensions");
        foreach (var bad in new[] { "-1", "0.5", " 1", "", "2147483647", "2147483648" })
            Check(PreviewRegion.Parse(bad, "0", "1", "1", f) == null, "invalid X " + bad);
        Check(PreviewRegion.Parse("0", "0", "0", "1", f) == null, "empty width");
        Check(PreviewRegion.Parse("0", "1", "5", "3", f) == null, "outside bottom");
        Check(PreviewRegion.Parse("1", "0", "5", "3", f) == null, "outside right");
        Check(PreviewRegion.Parse("4", "2", "1", "1", f) != null, "bottom right pixel");
        foreach (var entry in recording.Frames)
        {
            var pixels = recording.Load(entry);
            var before = pixels.Bgra.ToArray();
            var full = new PreviewRegion(0, 0, pixels.Width, pixels.Height).Render(pixels);
            Check(full.SequenceEqual(before) && !ReferenceEquals(full, pixels.Bgra), "independent full preview");
            var result = new PreviewRegion(1, 1, 3, 1).Render(pixels);
            var expected = new byte[before.Length];
            for (var i = 3; i < expected.Length; i += 4) expected[i] = 255;
            Array.Copy(before, pixels.Stride + 4, expected, pixels.Stride + 4, 12);
            Check(expected.SequenceEqual(result), "opaque mask and exact visible pixels for " + entry.FrameId);
            Check(before.SequenceEqual(pixels.Bgra), "source unchanged");
        }
        try { new PreviewRegion(0, 0, 5, 3).Render(recording.Load(recording.Frames[^1])); Check(false, "resize"); }
        catch (InvalidDataException) { Check(true, "resize rejected"); }
        try { Recording.Open(path, 1); Check(false, "manifest bound"); }
        catch (RecordingException e) { Check(e.Code == "file_too_large", "manifest bound"); }
        try { recording.Load(recording.Frames[0], 1); Check(false, "frame bound"); }
        catch (RecordingException e) { Check(e.Code == "file_too_large", "frame bound"); }
        return count;
    }
}
