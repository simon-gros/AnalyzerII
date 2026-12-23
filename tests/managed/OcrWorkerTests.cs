using System.Diagnostics;
using System.Text.Json;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Replay;

/// <summary>
/// Fake OCR service speaking protocol v1, run as `AnalyzerII.Smoke.exe --fake-ocr MODE`.
/// echo: answers every request at once; slow: waits 2 s before answering;
/// numeric-slow: numeric answers after 750 ms (inference slower than a 500 ms poll);
/// wrongid: answers with a different id; garbage: answers with a non-JSON line;
/// award: answers with the crop width, so one floating text reads the same value every frame.
/// fishing: answers from the crop's colours: blue ink reads as a Fishing skill-up, green as a catch.
/// </summary>
internal static class FakeOcrService
{
    public static void Run(string mode)
    {
        var output = Console.Out;
        output.WriteLine("{\"ready\":true,\"version\":1,\"provider\":\"fake\"}");
        output.Flush();
        string? line;
        while ((line = Console.In.ReadLine()) is not null)
        {
            using var request = JsonDocument.Parse(line);
            var id = request.RootElement.GetProperty("id").GetUInt64();
            if (mode == "slow") Thread.Sleep(2000);
            if (mode == "numeric-slow") Thread.Sleep(750);
            if (mode == "garbage") { output.WriteLine("not json"); output.Flush(); continue; }
            var provider = mode is "numeric" or "numeric-slow" && request.RootElement.GetProperty("width").GetInt32() == 64
                && request.RootElement.GetProperty("height").GetInt32() == 24 ? "pp-ocrv6-medium-cpu" : "fake";
            var answer = mode == "wrongid" ? id + 1000 : id;
            if (mode == "fishing")
            {
                var hex = request.RootElement.GetProperty("hex").GetString()!;
                bool blue = false, green = false;
                for (var i = 0; i + 8 <= hex.Length; i += 8)
                {
                    int b = Convert.ToInt32(hex.Substring(i, 2), 16), g = Convert.ToInt32(hex.Substring(i + 2, 2), 16), r = Convert.ToInt32(hex.Substring(i + 4, 2), 16);
                    blue |= b > 200 && r < 130 && g < 130;
                    green |= g > 150 && r < 90 && b < 90;
                }
                var text = blue ? "Your skill in Fishing has increased to 2." : green ? "You receive loot: [Raw Sagefish]" : "";
                output.WriteLine($"{{\"id\":{id},\"ok\":true,\"provider\":\"fake\",\"text\":\"{text}\",\"number\":null,\"minConfidence\":0.99,\"micros\":10}}");
                output.Flush();
                continue;
            }
            if (mode == "award")
            {
                var width = request.RootElement.GetProperty("width").GetInt32();
                output.WriteLine($"{{\"id\":{id},\"ok\":true,\"provider\":\"fake\",\"text\":\"{width}\",\"number\":{{\"coefficient\":{width},\"scale\":0}},\"minConfidence\":0.99,\"micros\":10}}");
                output.Flush();
                continue;
            }
            output.WriteLine($"{{\"id\":{answer},\"ok\":true,\"provider\":\"{provider}\",\"text\":\"{id}\",\"number\":{{\"coefficient\":{id},\"scale\":0}},\"minConfidence\":0.99,\"micros\":10}}");
            output.Flush();
        }
    }
}

/// <summary>SA02/SA03: one persistent client, and no stale answer ever paired with a later request.</summary>
internal static class OcrWorkerTests
{
    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("OCR worker: " + description); }
        var exe = Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe");
        var frame = new FramePixels(1, 0, 8, 4, new byte[8 * 4 * 4]);
        Task<OcrPreviewClient> Start(string mode) => OcrPreviewClient.StartAsync(exe, Path.GetTempPath(), default, ["--fake-ocr", mode]);
        bool Exited(int pid)
        {
            try { using var p = Process.GetProcessById(pid); return p.WaitForExit(5000); }
            catch (ArgumentException) { return true; }
        }

        Run().GetAwaiter().GetResult();
        return count;

        async Task Run()
        {
            // One service process answers many reads, each with its own id.
            await using (var client = await Start("echo"))
            {
                var pid = client.ServiceProcessId;
                var ok = true;
                decimal? last = null;
                for (var i = 0; i < 25; i++)
                {
                    var r = await client.ReadAsync(frame, 0, 0, 4, 2);
                    ok &= r.Ok && r.Number is decimal n && n > (last ?? 0);
                    last = r.Number;
                }
                Check(ok && client.ServiceProcessId == pid && client.IsUsable, "25 reads on one persistent service, ids increase");

                // Cancelled before sending: nothing written, client keeps working.
                using (var already = new CancellationTokenSource())
                {
                    already.Cancel();
                    var cancelled = false;
                    try { await client.ReadAsync(frame, 0, 0, 4, 2, cancel: already.Token); }
                    catch (OperationCanceledException) { cancelled = true; }
                    var next = await client.ReadAsync(frame, 0, 0, 4, 2);
                    Check(cancelled && client.IsUsable && next.Number == last + 2, "cancel before send keeps the client and the id sequence (the skipped id is never answered)");
                }

                var tooBig = false;
                try { await client.ReadAsync(new FramePixels(1, 0, 1100, 1000, new byte[1100 * 1000 * 4]), 0, 0, 1100, 1000); }
                catch (ArgumentOutOfRangeException) { tooBig = true; }
                Check(tooBig && client.IsUsable, "oversized crop rejected before sending");
            }

            // Caller cancels while the service is still working: the client retires instead of
            // pairing the late answer with the next request.
            await using (var slow = await Start("slow"))
            {
                var pid = slow.ServiceProcessId;
                using var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
                var watch = Stopwatch.StartNew();
                var cancelled = false;
                try { await slow.ReadAsync(frame, 0, 0, 4, 2, cancel: soon.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled && watch.ElapsedMilliseconds < 1500, $"mid-request cancel returns promptly ({watch.ElapsedMilliseconds} ms)");
                Check(!slow.IsUsable && Exited(pid), "interrupted client retired and its service stopped");
                var refused = false;
                try { await slow.ReadAsync(frame, 0, 0, 4, 2); }
                catch (OcrPreviewException e) { refused = e.Message.Contains("start a new one"); }
                Check(refused, "retired client refuses further reads");
            }

            // Protocol errors retire the client and surface as OcrPreviewException.
            foreach (var mode in new[] { "wrongid", "garbage" })
            {
                await using var bad = await Start(mode);
                var pid = bad.ServiceProcessId;
                var error = "";
                try { await bad.ReadAsync(frame, 0, 0, 4, 2); }
                catch (OcrPreviewException e) { error = e.Message; }
                Check(error.Length > 0 && !bad.IsUsable && Exited(pid), $"{mode}: rejected, retired and stopped ({error})");
            }

            // A fresh client after retirement works (the caller's recovery path).
            await using (var fresh = await Start("echo"))
                Check((await fresh.ReadAsync(frame, 0, 0, 4, 2)) is { Ok: true, Number: 1 }, "replacement client starts clean at id 1");

            // Disposal is bounded and leaves no process.
            var disposed = await Start("echo");
            var disposedPid = disposed.ServiceProcessId;
            var stopwatch = Stopwatch.StartNew();
            await disposed.DisposeAsync();
            Check(Exited(disposedPid) && stopwatch.ElapsedMilliseconds < 4000, "dispose ends the service within the bound");
        }
    }
}
