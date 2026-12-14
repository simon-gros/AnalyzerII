using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AnalyzerII.Core.Replay;

namespace AnalyzerII.Core.Ocr;

/// <summary>One preview reading. <see cref="Number"/> is null unless exactly one number was read.</summary>
public sealed record OcrPreviewResult(
    bool Ok, string? Provider, string? Text, decimal? Number, double? MinConfidence, long Micros, string? Error);

public sealed class OcrPreviewException(string message) : Exception(message);

/// <summary>
/// Client for the out-of-process OCR preview service (docs/OCR.md, "Preview service"). The
/// service process isolates the OCR runtime and GPU from the UI; a crash or hang ends only the
/// preview. One request is in flight at a time. Recognized text is returned to the caller and
/// never written anywhere by this class.
/// <para>
/// Persistent use (SA02/SA03): one client serves many requests. Cancellation before a request is
/// sent leaves the client usable. Once a request line has started to be written, any interruption
/// (caller cancellation, timeout, I/O failure, malformed or mismatched response) retires the
/// client and stops the service, because its next output line could belong to the abandoned
/// request. A retired client refuses further reads; callers start a new one.
/// </para>
/// </summary>
public sealed class OcrPreviewClient : IAsyncDisposable
{
    public static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
    /// <summary>Largest crop sent in one request (pixels). The hex request line is 8 characters per pixel.</summary>
    public const int MaxCropPixels = 1 << 20;
    /// <summary>Longest accepted response line (characters).</summary>
    public const int MaxResponseChars = 1 << 20;

    private readonly Process _process;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ulong _nextId;
    private volatile bool _retired;

    public string Provider { get; }
    public string? Fallback { get; }
    /// <summary>Service process id (diagnostics and tests: proves one process served many reads).</summary>
    public int ServiceProcessId => _process.Id;
    /// <summary>False after an interrupted request, a protocol error or service exit.</summary>
    public bool IsUsable => !_retired && !_process.HasExited;

    private OcrPreviewClient(Process process, string provider, string? fallback)
    {
        _process = process;
        Provider = provider;
        Fallback = fallback;
    }

    /// <summary>
    /// Starts the service and waits for its ready line. Throws <see cref="OcrPreviewException"/>
    /// with the service's reason (for example missing or corrupt model files).
    /// </summary>
    public static async Task<OcrPreviewClient> StartAsync(string servicePath, string modelsDirectory, CancellationToken cancel = default,
        IReadOnlyList<string>? arguments = null)
    {
        if (!File.Exists(servicePath))
            throw new OcrPreviewException($"OCR service not found: {servicePath}");
        var info = new ProcessStartInfo(servicePath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments ?? [])
            info.ArgumentList.Add(argument);
        info.Environment["ANALYZER_OCR_MODELS"] = modelsDirectory;
        var process = Process.Start(info) ?? throw new OcrPreviewException("could not start the OCR service");
        process.ErrorDataReceived += (_, _) => { }; // drain; diagnostics stay in the service
        process.BeginErrorReadLine();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(StartupTimeout);
            var line = await process.StandardOutput.ReadLineAsync(timeout.Token)
                ?? throw new OcrPreviewException("OCR service exited during startup");
            using var ready = JsonDocument.Parse(line);
            var root = ready.RootElement;
            if (!root.GetProperty("ready").GetBoolean())
                throw new OcrPreviewException("OCR service unavailable: " + root.GetProperty("error").GetString());
            if (root.GetProperty("version").GetInt32() != 1)
                throw new OcrPreviewException("unsupported OCR service protocol");
            return new OcrPreviewClient(process,
                root.GetProperty("provider").GetString() ?? "unknown",
                root.TryGetProperty("fallback", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null);
        }
        catch (Exception e) when (e is OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Kill(process);
            throw new OcrPreviewException("OCR service did not become ready: " + e.Message);
        }
        catch
        {
            Kill(process);
            throw;
        }
    }

    /// <summary>Reads a client rectangle of <paramref name="frame"/>. Throws if the service is gone.</summary>
    public async Task<OcrPreviewResult> ReadAsync(FramePixels frame, int x, int y, int width, int height, int scale = 1,
        CancellationToken cancel = default)
    {
        if ((long)width * height > MaxCropPixels)
            throw new ArgumentOutOfRangeException(nameof(width), $"crop larger than {MaxCropPixels} pixels");
        var id = Interlocked.Increment(ref _nextId);
        var request = BuildRequest(id, frame, x, y, width, height, scale);
        await _gate.WaitAsync(cancel); // cancelled while queued: nothing was sent
        try
        {
            if (_retired)
                throw new OcrPreviewException("OCR service was stopped after an interrupted request; start a new one");
            if (_process.HasExited)
                throw new OcrPreviewException("OCR service has exited");
            cancel.ThrowIfCancellationRequested(); // still nothing sent: the client stays usable
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(RequestTimeout);
            try
            {
                await _process.StandardInput.WriteLineAsync(request.AsMemory(), timeout.Token);
                await _process.StandardInput.FlushAsync(timeout.Token);
                var line = await _process.StandardOutput.ReadLineAsync(timeout.Token)
                    ?? throw new OcrPreviewException("OCR service exited");
                if (line.Length > MaxResponseChars)
                    throw new OcrPreviewException("OCR service response too long");
                try
                {
                    return ParseResponse(line, id);
                }
                catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
                {
                    throw new OcrPreviewException("OCR service sent a malformed response");
                }
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                // The caller gave up mid-request. The service may still answer; that line must
                // never be paired with a later request.
                Retire();
                throw;
            }
            catch (OperationCanceledException)
            {
                Retire();
                throw new OcrPreviewException("OCR service timed out and was stopped");
            }
            catch (Exception e) when (e is OcrPreviewException or IOException or ObjectDisposedException)
            {
                Retire();
                throw e as OcrPreviewException ?? new OcrPreviewException("OCR service connection failed: " + e.Message);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Request line for a crop (protocol v1). Rejects rectangles outside the frame.</summary>
    public static string BuildRequest(ulong id, FramePixels frame, int x, int y, int width, int height, int scale)
    {
        if (width < 1 || height < 1 || x < 0 || y < 0 || x + width > frame.Width || y + height > frame.Height)
            throw new ArgumentOutOfRangeException(nameof(width), "crop must lie inside the frame");
        var hex = new StringBuilder(width * height * 8);
        for (var row = y; row < y + height; row++)
            hex.Append(Convert.ToHexString(frame.Bgra, row * frame.Stride + x * 4, width * 4));
        return string.Create(CultureInfo.InvariantCulture,
            $$"""{"id":{{id}},"width":{{width}},"height":{{height}},"hex":"{{hex}}","scale":{{scale}}}""");
    }

    public static OcrPreviewResult ParseResponse(string line, ulong expectedId)
    {
        using var doc = JsonDocument.Parse(line);
        var r = doc.RootElement;
        if (!r.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number || id.GetUInt64() != expectedId)
            throw new OcrPreviewException("OCR service answered a different request");
        if (!r.GetProperty("ok").GetBoolean())
            return new OcrPreviewResult(false, null, null, null, null, 0, r.GetProperty("error").GetString());
        decimal? number = null;
        if (r.GetProperty("number") is { ValueKind: JsonValueKind.Object } n)
            number = new decimal(n.GetProperty("coefficient").GetInt64()) / (decimal)Math.Pow(10, n.GetProperty("scale").GetInt32());
        double? confidence = r.GetProperty("minConfidence") is { ValueKind: JsonValueKind.Number } c ? c.GetDouble() : null;
        return new OcrPreviewResult(true, r.GetProperty("provider").GetString(), r.GetProperty("text").GetString(),
            number, confidence, r.GetProperty("micros").GetInt64(), null);
    }

    private void Retire()
    {
        _retired = true;
        Kill(_process);
    }

    private static void Kill(Process p)
    {
        try
        {
            if (!p.HasExited)
                p.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.StandardInput.Close(); // EOF ends the service loop
                using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await _process.WaitForExitAsync(wait.Token);
            }
        }
        catch (OperationCanceledException)
        {
            Kill(_process);
        }
        _process.Dispose();
        _gate.Dispose();
    }
}
