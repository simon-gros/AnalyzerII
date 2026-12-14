using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AnalyzerII.Core.Abilities;

public sealed record Tile(string Id, string State, uint? ObservedMs, uint? EstimateMs, string Status, bool Ready)
{
    public string Observed => ObservedMs is uint ms ? $"Last observed  {ms / 1000m:0.###} s" : "Last observed  —";
    public string Estimate => EstimateMs is uint ms ? $"Est.  {ms / 1000m:0.###} s" : "Est.  —";
}
public sealed record Tick(bool? Manual, Tile[] Tiles);
public sealed record Replay(int Version, Tick[] Ticks);
public sealed record Display(Tile[] Tiles, string? Recommendation, string? Alert, string Activity);

/// One offline replay, owned by the UI thread. Order is local to this view.
public sealed class AbilityBoard
{
    public const int TickMs = 250;
    private readonly Tick[] ticks;
    private readonly List<string> order;
    public int Position { get; private set; }
    public int Count => ticks.Length;
    public Display Current { get; private set; }

    private AbilityBoard(Tick[] frames)
    {
        ticks = frames;
        order = frames[0].Tiles.Select(t => t.Id).ToList();
        Current = Render(false);
    }

    public static AbilityBoard Load(byte[] json)
    {
        if (json.Length > 4_194_304) throw new InvalidDataException("Replay exceeds 4 MiB.");
        var replay = JsonSerializer.Deserialize<Replay>(json, new JsonSerializerOptions {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true, AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow });
        if (replay is not { Version: 1, Ticks.Length: >= 1 and <= 14400 })
            throw new InvalidDataException("Expected v1 ability replay with 1–14400 ticks.");
        HashSet<string>? ids = null;
        foreach (var frame in replay.Ticks)
        {
            if (frame is not { Tiles.Length: >= 1 and <= 32 }) throw new InvalidDataException("Invalid ability count.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tile in frame.Tiles)
            {
                if (tile is null || !Regex.IsMatch(tile.Id, @"\A[a-z][a-z0-9._-]{0,63}\z") || !seen.Add(tile.Id)
                    || tile.State is not ("Unknown" or "Ready" or "Active" or "Cooldown" or "Unavailable")
                    || tile.Status is not ("No observation" or "Stale" or "Unconfirmed" or "Shared cooldown" or "Insufficient resources" or "Casting" or "Channeling" or "Ready now" or "Context unconfirmed" or "Observed")
                    || tile.Ready != (tile.Status == "Ready now") || (tile.Ready && tile.State != "Ready")
                    || (tile.State == "Ready" && tile.ObservedMs != null)
                    || (tile.EstimateMs is uint ms && (ms == 0 || tile.State is not ("Active" or "Cooldown") || tile.ObservedMs is null || ms > tile.ObservedMs)))
                    throw new InvalidDataException("Invalid or conflicting ability tile.");
            }
            ids ??= seen;
            if (!ids.SetEquals(seen)) throw new InvalidDataException("Ability IDs changed during replay.");
        }
        return new AbilityBoard(replay.Ticks);
    }

    public void Restart() { Position = 0; Current = Render(false); }
    public bool Advance()
    {
        if (Position + 1 >= Count) return false;
        Position++;
        Current = Render(true);
        return true;
    }
    public void Promote(string id)
    {
        int index = order.IndexOf(id);
        if (index <= 0) return;
        (order[index - 1], order[index]) = (order[index], order[index - 1]);
        Current = Render(false);
    }
    private Display Render(bool advancing)
    {
        var tick = ticks[Position];
        var map = tick.Tiles.ToDictionary(t => t.Id);
        var tiles = order.Select(id => map[id]).ToArray();
        var next = tick.Manual == false ? tiles.FirstOrDefault(t => t.Ready)?.Id : null;
        // Never alert on initial load, priority edits, or resumption of an already ready tile.
        var alert = advancing && next != null && !ticks[Position-1].Tiles.First(t => t.Id == next).Ready ? next : null;
        return new Display(tiles, next, alert, tick.Manual switch {
            true => "Manual activity · suggestions paused", false => "No manual activity observed", null => "Activity unknown · suggestions paused" });
    }
}
