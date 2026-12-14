namespace AnalyzerII.Core.Abilities;

/// <summary>Display order for ability tiles. Sorting never changes the replay's priority order.</summary>
public enum AbilitySort { Priority, Name, State, Remaining }

/// <summary>A tile with its 1-based priority rank, so a re-sorted view still shows the priority.</summary>
public sealed record AbilityRow(int Rank, Tile Tile)
{
    public override string ToString() => AutomationText;
    public string Id => Tile.Id;
    public string State => Tile.State;
    public string Status => Tile.Status;
    public string Estimate => Tile.Estimate;
    public string Observed => Tile.Observed;
    public string RankText => $"Priority {Rank}";
    public string AutomationText => $"{Id}, priority {Rank}, {State}, {Status}, {Estimate}";
}

public static class AbilityView
{
    public static readonly IReadOnlyList<string> SortNames = ["Priority", "Name", "State", "Time remaining"];

    // Most actionable first: ready, then active, then cooling down; unknown last.
    private static int StateRank(string state) => state switch
    {
        "Ready" => 0,
        "Active" => 1,
        "Cooldown" => 2,
        "Unavailable" => 3,
        _ => 4,
    };

    /// <summary>
    /// Order tiles for display. <paramref name="priorityOrder"/> is the board's current order and is
    /// the tie-breaker for every sort. Time remaining: tiles observed ready (nothing remaining) first,
    /// then known estimates ascending (equal estimates by state, then priority), then every tile
    /// without an estimate. Unknown is never treated as zero.
    /// </summary>
    public static AbilityRow[] Sort(IReadOnlyList<Tile> priorityOrder, AbilitySort sort)
    {
        var rows = priorityOrder.Select((t, i) => new AbilityRow(i + 1, t));
        return (sort switch
        {
            AbilitySort.Name => rows.OrderBy(r => r.Id, StringComparer.Ordinal),
            AbilitySort.State => rows.OrderBy(r => StateRank(r.State)),
            AbilitySort.Remaining => rows.OrderBy(r => r.Tile.Ready ? 0 : r.Tile.EstimateMs is null ? 2 : 1)
                .ThenBy(r => r.Tile.EstimateMs ?? 0)
                .ThenBy(r => StateRank(r.State)),
            _ => rows.OrderBy(r => 0),
        }).ThenBy(r => r.Rank).ToArray();
    }
}
