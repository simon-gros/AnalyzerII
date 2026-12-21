using System.Text.Json;

namespace AnalyzerII.Core.Reference;

/// One level's published requirement and its provenance. A reference fact, never observed state.
public sealed record LevelRequirement(int Level, long XpToNext, string Confidence, int Corroborations, string SourceUrl);

/// <summary>
/// P33.09 read-only reader for a curated level-experience pack (game-data/packs/*progression*.json).
/// Reads the portable JSON source of truth with the same validation as the offline builder
/// (exact integers, levels 1-59, positive amounts, distinct corroborating sources), so a pack the
/// builder rejects is rejected here too. No network, cache or SQLite dependency.
/// </summary>
public sealed class LevelExperienceTable
{
    public const string Edition = "forever";
    public const int CapLevel = 60;
    private readonly Dictionary<int, LevelRequirement> rows;

    public string PackId { get; }
    /// Pack compatibility, e.g. reference_only_until_build_review. Anything but a verified build is an estimate basis.
    public string Compatibility { get; }
    public bool VerifiedForBuild => Compatibility == "verified";
    public int Count => rows.Count;

    private LevelExperienceTable(string packId, string compatibility, Dictionary<int, LevelRequirement> rows)
    {
        PackId = packId;
        Compatibility = compatibility;
        this.rows = rows;
    }

    /// XP from <paramref name="level"/> to the next; null when the pack has no row (including the cap).
    public LevelRequirement? XpToNext(int level) => rows.GetValueOrDefault(level);

    /// <summary>Load and validate. Returns null with <paramref name="error"/> on any defect; never a partial table.</summary>
    public static LevelExperienceTable? Load(string json, out string? error)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (Int(root, "schema_version", 1, 1) != 1 || Text(root, "edition") != Edition)
                return Fail("unsupported schema or edition", out error);
            var packId = Text(root, "pack_id");
            var compatibility = Text(root, "compatibility");
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var s in root.GetProperty("sources").EnumerateArray())
                if (!sources.TryAdd(Text(s, "id"), Text(s, "url"))) return Fail("duplicate source id", out error);
            if (!root.TryGetProperty("level_experience", out var table) || table.ValueKind != JsonValueKind.Array)
                return Fail("pack has no level_experience table", out error);
            var rows = new Dictionary<int, LevelRequirement>();
            foreach (var x in table.EnumerateArray())
            {
                var level = (int)Int(x, "level", 1, CapLevel - 1);
                var xp = Int(x, "xp_to_next", 1, long.MaxValue);
                var confidence = Text(x, "confidence");
                if (confidence is not ("candidate_reference" or "corroborated_reference"))
                    return Fail($"level {level}: unsupported confidence", out error);
                var source = Text(x, "source");
                var corroboration = x.TryGetProperty("corroboration", out var c)
                    ? c.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()! : "").ToList() : [];
                if (!sources.TryGetValue(source, out var url) || corroboration.Any(id => !sources.ContainsKey(id)))
                    return Fail($"level {level}: unknown source", out error);
                if (corroboration.Distinct(StringComparer.Ordinal).Count() != corroboration.Count || corroboration.Contains(source))
                    return Fail($"level {level}: repeated corroborating source", out error);
                if (confidence == "corroborated_reference" && corroboration.Count == 0)
                    return Fail($"level {level}: corroboration claimed without a supporting source", out error);
                if (!rows.TryAdd(level, new(level, xp, confidence, corroboration.Count, url)))
                    return Fail($"level {level}: duplicate row", out error);
            }
            if (rows.Count == 0) return Fail("empty level_experience table", out error);
            error = null;
            return new(packId, compatibility, rows);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return Fail(ex is FormatException ? ex.Message : "malformed pack", out error);
        }
    }

    public static LevelExperienceTable? LoadFile(string path, out string? error)
    {
        try { return Load(File.ReadAllText(path), out error); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "pack could not be read";
            return null;
        }
    }

    private static LevelExperienceTable? Fail(string message, out string? error)
    {
        error = message;
        return null;
    }

    private static string Text(JsonElement e, string name) =>
        e.GetProperty(name) is { ValueKind: JsonValueKind.String } v ? v.GetString()! : throw new FormatException($"{name} must be text");

    // Exact JSON integers only: 9.5, 1e3, true and "12" are rejected (matches the builder's exact-int rule).
    private static long Int(JsonElement e, string name, long low, long high)
    {
        // TryGetInt64 fails for any number with a fraction or exponent (9.5, 1400.0, 1.4e3).
        var v = e.GetProperty(name);
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out var n) || n < low || n > high)
            throw new FormatException($"{name} must be an integer in {low}..{high}");
        return n;
    }
}

/// <summary>
/// Reference conversion of a measured bar position and bar pace into XP for one level the player
/// entered. Not an observation: the bar is geometric (basis points), the requirement comes from a
/// reference pack and the level is user-entered until a qualified level reading exists.
/// </summary>
public sealed record XpEstimate(int Level, long XpToNext, long CurrentXp, long RemainingXp, double? XpPerHour, string PackId, bool VerifiedForBuild)
{
    /// Null when the bar position or requirement is unusable. Rounds to whole XP; the bar resolution
    /// is 0.01% of the level, so the result is approximate by up to XpToNext / 10000.
    public static XpEstimate? From(LevelExperienceTable table, int level, ushort? fillBp, double? bpPerHour)
    {
        if (fillBp is not ushort bp || bp > 10000 || table.XpToNext(level) is not { } req) return null;
        var current = (long)Math.Round((decimal)req.XpToNext * bp / 10000m, MidpointRounding.AwayFromZero);
        double? rate = bpPerHour is double r && double.IsFinite(r) && r >= 0 ? r * req.XpToNext / 10000.0 : null;
        return new(level, req.XpToNext, current, req.XpToNext - current, rate, table.PackId, table.VerifiedForBuild);
    }
}
