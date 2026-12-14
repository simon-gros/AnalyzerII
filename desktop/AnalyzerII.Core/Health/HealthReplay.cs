using System.Runtime.InteropServices;
using System.Text.Json;

namespace AnalyzerII.Core.Health;

public sealed record HealthRule(bool Percent, ulong Low, ulong Gap, int Samples, int StaleMs,
    bool HealAllies = false, bool ControlEnemies = false, bool Simulate = false);
public sealed record HealthCard(string Id, string Role, uint AgeMs, int? ConfidenceBp, ulong? Current,
    ulong? Maximum, int? PercentBp, bool BelowOneBp, string Source, string Trend, string Status, bool Alert,
    string? Recommendation, string? Simulation)
{
    public string Guidance => (Recommendation, Simulation) switch
    {
        (string action, "Queued") => $"{action} \u00b7 queued in simulator",
        (string action, _) => $"Suggested: {action}",
        (_, "Simulated") => "Simulated request confirmed",
        (_, "Cancelled") => "Simulated request cancelled",
        _ => ""
    };
    public string Title => $"{Role}  /  {Id}";
    public string Amount => $"{Current?.ToString("N0") ?? "—"} / {Maximum?.ToString("N0") ?? "—"} HP";
    public string Ratio => BelowOneBp ? $"<0.01% \u00b7 {Source}" : PercentBp is int bp ? $"{bp / 100m:0.##}% · {Source}" : "Percentage unknown";
    public string Quality => $"{AgeMs} ms old  ·  Score {(ConfidenceBp is int bp ? $"{bp / 100m:0.##}%" : "—")}";
}

public static class HealthReplay
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    [DllImport("analyzer_ffi", EntryPoint = "analyzer_health_replay", ExactSpelling = true)]
    private static extern int Evaluate(uint version, byte[] input, nuint length, byte[]? output, nuint capacity, out nuint needed);

    public static HealthCard[][] Load(byte[] bytes, HealthRule rule)
    {
        if (bytes.Length > 4_194_304) throw new InvalidDataException();
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var input = JsonSerializer.SerializeToUtf8Bytes(new { rule, replay = doc.RootElement }, Json);
        var status = Evaluate(1, input, (nuint)input.Length, null, 0, out var size);
        if (status != -6 || size > 16_777_216) throw new InvalidDataException();
        var output = new byte[checked((int)size)];
        if (Evaluate(1, input, (nuint)input.Length, output, size, out var written) != 0 || written != size)
            throw new InvalidDataException();
        return JsonSerializer.Deserialize<HealthCard[][]>(output, Json) ?? throw new InvalidDataException();
    }
}
