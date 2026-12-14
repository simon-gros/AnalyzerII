using System.Runtime.InteropServices;
using System.Text.Json;

namespace AnalyzerII.Core.Threat;

public sealed record ThreatRow(int Position, uint? Rank, string? Id, string? Role, string? Relationship,
    int? ScoreBp, int? MetricBp, string? Raw, string? Percent, string? Trend, string? ChartValue = null)
{
    public string PercentText => Percent is null ? "-" : Percent + "%";
    public string Association => Score(ScoreBp);
    public string Quality => Score(MetricBp);
    private static string Score(int? bp) => bp is null ? "-" : $"{bp / 100m:0.##}%";
}

public sealed record ThreatFrame(string? Target, uint AgeMs, string Basis, string Status, string? Tank,
    string? Advice, ThreatRow[] Rows);

public sealed record ThreatReplay(string Metric, string Watch, string Low, string Reset, int MinScoreBp, ThreatFrame[] Frames)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    [DllImport("analyzer_ffi", EntryPoint = "analyzer_threat_replay", ExactSpelling = true)]
    private static extern int Evaluate(uint version, byte[] input, nuint length, byte[]? output, nuint capacity, out nuint needed);

    public static ThreatReplay Load(byte[] input)
    {
        if (input.Length is 0 or > 4_194_304) throw new InvalidDataException();
        var status = Evaluate(1, input, (nuint)input.Length, null, 0, out var size);
        if (status != -6 || size > 16_777_216) throw new InvalidDataException();
        var output = new byte[checked((int)size)];
        if (Evaluate(1, input, (nuint)input.Length, output, size, out var written) != 0 || written != size)
            throw new InvalidDataException();
        return JsonSerializer.Deserialize<ThreatReplay>(output, Json) ?? throw new InvalidDataException();
    }

    public string RuleText
    {
        get
        {
            var units = Metric switch { "Raw" => "raw threat", "LeaderPercent" => "leader %", _ => "threshold %" };
            var mode = Watch == "TankMargin" ? "Tank minus highest teammate" : "Tank value";
            return $"{mode} ({units})   |   Low at or below {Low}   |   Reset at {Reset}   |   Score floor {MinScoreBp / 100m:0.##}%";
        }
    }
}
