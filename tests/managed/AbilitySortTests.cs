using AnalyzerII.Core.Abilities;

internal static class AbilitySortTests
{
    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Ability sort: " + description); }

        // Priority order as the board holds it.
        Tile[] tiles =
        [
            new("strike", "Cooldown", 9000, 4000, "Observed", false),
            new("arcane.bolt", "Ready", null, null, "Ready now", true),
            new("zeal", "Unknown", null, null, "No observation", false),
            new("block", "Cooldown", 5000, 1500, "Observed", false),
            new("dash", "Active", 3000, 1500, "Observed", false),
            new("mend", "Unavailable", null, null, "Insufficient resources", false),
        ];
        string Ids(AbilityRow[] rows) => string.Join(",", rows.Select(r => r.Id));

        var priority = AbilityView.Sort(tiles, AbilitySort.Priority);
        Check(Ids(priority) == "strike,arcane.bolt,zeal,block,dash,mend" && priority.Select(r => r.Rank).SequenceEqual([1, 2, 3, 4, 5, 6]), "priority keeps board order and ranks");
        Check(Ids(AbilityView.Sort(tiles, AbilitySort.Name)) == "arcane.bolt,block,dash,mend,strike,zeal", "name is ordinal");
        Check(Ids(AbilityView.Sort(tiles, AbilitySort.State)) == "arcane.bolt,dash,strike,block,mend,zeal", "state: ready, active, cooldown (priority ties), unavailable, unknown");
        var remaining = AbilityView.Sort(tiles, AbilitySort.Remaining);
        Check(Ids(remaining) == "arcane.bolt,dash,block,strike,mend,zeal", "remaining: ready first, then estimates ascending (state breaks ties), unknown last and never as zero");
        Check(remaining.First(r => r.Id == "dash").Rank == 5 && remaining[0].RankText == "Priority 2", "rank survives re-sorting");
        Check(remaining.First(r => r.Id == "zeal").AutomationText.StartsWith("zeal, priority 3, Unknown"), "screen-reader text includes priority");
        Check(tiles[0].Id == "strike", "input order untouched");
        Check(AbilityView.SortNames.Count == Enum.GetValues<AbilitySort>().Length, "a label for every sort");

        // Sorting the real demo never drops or duplicates tiles.
        var board = AbilityBoard.Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ability-demo.json")));
        foreach (var sort in Enum.GetValues<AbilitySort>())
        {
            var rows = AbilityView.Sort(board.Current.Tiles, sort);
            Check(rows.Select(r => r.Id).Order().SequenceEqual(board.Current.Tiles.Select(t => t.Id).Order())
                  && rows.Select(r => r.Rank).Order().SequenceEqual(Enumerable.Range(1, rows.Length)), $"demo {sort} is a permutation");
        }
        return count;
    }
}
