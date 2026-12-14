using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using AnalyzerII.Core.Health;

namespace AnalyzerII.Core.Shell;

/// Aggregate facts only. Never serialize a HealthCard or pass arbitrary strings through to CSV.
public sealed class ReplayExport
{
    private const string Origin = "synthetic-health-replay";
    private const int Version = 1;
    private sealed record Row(int Frame, int ReplayMs, int? LowestHpBp, bool BelowOneBp, string? HpSource,
        int NewCrossings, int TotalCrossings);
    private readonly ImmutableArray<Row> rows;
    public bool Complete { get; }
    public int Count => rows.Length;

    internal static HealthCard? Lowest(HealthCard[] cards) => cards
        .Where(c => c.Status is not ("Unknown" or "Stale") && (c.BelowOneBp || c.PercentBp != null))
        .MinBy(c => c.BelowOneBp ? 0.5 : c.PercentBp!.Value);

    internal ReplayExport(HealthCard[][] frames, int position)
    {
        Complete = position == frames.Length - 1;
        var played = ImmutableArray.CreateBuilder<Row>(position + 1);
        var total = 0;
        for (var i = 0; i <= position; i++)
        {
            var lowest = Lowest(frames[i]);
            var source = lowest?.Source switch
            {
                "HP ratio" => "hpRatio",
                "Displayed" => "displayed",
                "Bar estimate" => "barEstimate",
                "Approximate" => "approximate",
                _ => null
            };
            var added = frames[i].Count(c => c.Alert);
            total += added;
            played.Add(new(i + 1, (int)(i * HealthTrend.FrameSeconds * 1000),
                lowest is { BelowOneBp: false } ? lowest.PercentBp : null, lowest?.BelowOneBp == true, source, added, total));
        }
        rows = played.MoveToImmutable();
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    public string ToJson() => JsonSerializer.Serialize(new { schemaVersion = Version, provenance = Origin, Complete, rows }, Json);

    public string ToCsv()
    {
        var text = new StringBuilder("schemaVersion,provenance,complete,frame,replayMs,lowestHpBp,belowOneBp,hpSource,newCrossings,totalCrossings\r\n");
        foreach (var r in rows)
            text.Append(System.Globalization.CultureInfo.InvariantCulture,
                $"{Version},{Origin},{(Complete ? "true" : "false")},{r.Frame},{r.ReplayMs},{r.LowestHpBp},{(r.BelowOneBp ? "true" : "false")},{r.HpSource},{r.NewCrossings},{r.TotalCrossings}\r\n");
        return text.ToString();
    }

    /// Publish only a closed, complete file. Never replace a destination, even if it appeared after the picker.
    public void SaveNew(string path)
    {
        var target = Path.GetFullPath(path);
        var content = Path.GetExtension(target).ToLowerInvariant() switch
        {
            ".json" => ToJson(),
            ".csv" => ToCsv(),
            _ => throw new ArgumentException("Expected .json or .csv")
        };
        var temp = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        var owned = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
            File.Move(temp, target);
            owned = false;
        }
        finally
        {
            if (owned) File.Delete(temp);
        }
    }
}
