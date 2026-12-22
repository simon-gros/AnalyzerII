using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AnalyzerII.Core.Shell;

namespace AnalyzerII.Core.History;

/// <summary>One settled fight as kept in history. Times are milliseconds from the watch start;
/// absent amounts were never read (unknown, not zero).</summary>
public sealed record HistoryFight(long StartMs, long DurationMs, string End, bool JoinedInProgress,
    string? Target, int? TargetLevel, string? Reaction, int Kills, long Dealt, int HitsDealt, int Crits,
    long Taken, int HitsTaken, int UnreadHits, int? HealthStartBp, int? HealthEndBp, int? ManaStartBp, int? ManaEndBp, long Xp);

/// <summary>
/// One finished live combat watch. <see cref="Character"/> is the label the player typed before
/// the watch, never a verified identity: <see cref="Identity"/> is always "unverified" until P34
/// can confirm the character. Not evidence for learning (P35) while unverified.
/// </summary>
public sealed record CombatHistoryEntry(string Id, DateTimeOffset EndedUtc, string? Character, string Identity,
    string? Profile, long DurationMs, int Fights, int PartialFights, long Kills, long Dealt, long Taken, long Crits,
    long UnreadHits, long XpAttributed, long XpRead, ulong Awards, long UnreadAwards, bool AwardsComplete,
    IReadOnlyList<HistoryFight> FightList)
{
    public const string Unverified = "unverified";

    /// <summary>Build from a closed watch. <paramref name="originNs"/> is the watch's approval time.</summary>
    public static CombatHistoryEntry From(CombatWatchResult w, string? character, string? profile, ulong originNs, DateTimeOffset endedUtc)
    {
        static long Ms(ulong ns, ulong origin) => ns >= origin ? (long)((ns - origin) / 1_000_000UL) : 0;
        var t = w.Totals;
        return new(Guid.NewGuid().ToString("N"), endedUtc, character, Unverified, profile,
            Ms(w.EndedNs, originNs), (int)t.Count, (int)t.Partial, t.Kills, t.Dealt, t.Taken, t.Crits, t.Unread, t.Xp,
            w.XpRead, w.Awards, w.UnreadAwards, w.AwardsComplete,
            [.. w.Fights.Select(f => new HistoryFight(Ms(f.StartNs, originNs), (long)((f.EndNs - f.StartNs) / 1_000_000UL),
                f.End.ToString(), f.JoinedInProgress, f.Target.Name, f.Target.Level, f.Target.Reaction?.ToString(), f.Kills,
                f.DamageDealt, f.HitsDealt, f.Crits, f.DamageTaken, f.HitsTaken, f.UnreadHits,
                f.HealthStartBp, f.HealthEndBp, f.ManaStartBp, f.ManaEndBp, f.Xp))]);
    }
}

/// <summary>
/// P19.04 opt-in local combat history: one versioned JSON document under AnalyzerII's own
/// application-data folder, replaced atomically on every append. Keeps the newest
/// <see cref="Retention"/> watches. A file that cannot be read is never overwritten: appends are
/// refused until the user deletes history. Nothing leaves the machine. Thread-safe.
/// </summary>
public sealed class CombatHistoryStore(string directory)
{
    public const int SchemaVersion = 1, Retention = 500, MaxLabelLength = 32;
    public const long MaxBytes = 16L << 20;
    private readonly object gate = new();

    public static string DefaultDirectory => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnalyzerII", "history");
    public string Path { get; } = System.IO.Path.Combine(directory, "combat-v1.json");
    /// <summary>The user's opt-in (Settings). Off: nothing is read or written by watches.</summary>
    public bool Enabled { get; set; }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false, NumberHandling = JsonNumberHandling.Strict, AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private sealed record Document(int SchemaVersion, string? LastCharacter, List<CombatHistoryEntry> Entries);

    /// <summary>Trimmed label of 1-32 letters, digits, spaces and - ' . _; empty is no label (null).
    /// Returns false for anything else. A label is the player's own name for a character, not proof.</summary>
    public static bool TryLabel(string? text, out string? label)
    {
        label = null;
        var trimmed = (text ?? "").Trim().Normalize(NormalizationForm.FormC);
        if (trimmed.Length == 0) return true;
        if (trimmed.Length > MaxLabelLength || trimmed.Contains("  ", StringComparison.Ordinal)) return false;
        foreach (var r in trimmed.EnumerateRunes())
            if (!(Rune.IsLetterOrDigit(r) || r.Value is ' ' or '-' or '\'' or '.' or '_')) return false;
        label = trimmed;
        return true;
    }

    public (IReadOnlyList<CombatHistoryEntry> Entries, string? LastCharacter, string? Problem) Load()
    {
        lock (gate)
        {
            var (doc, problem) = Read();
            return doc == null ? ([], null, problem) : (doc.Entries, doc.LastCharacter, null);
        }
    }

    /// <summary>Append one watch and remember its label. Returns a problem, or null when saved.</summary>
    public string? Append(CombatHistoryEntry entry)
    {
        if (entry.Identity != CombatHistoryEntry.Unverified) return "Only unverified entries can be stored before P34.";
        if (!TryLabel(entry.Character, out var label) || label != entry.Character) return "Invalid character label.";
        lock (gate)
        {
            var (doc, problem) = Read();
            if (doc == null) return problem;
            var entries = doc.Entries.Append(entry).TakeLast(Retention).ToList();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(SchemaVersion, entry.Character ?? doc.LastCharacter, entries), Json);
            while (bytes.Length > MaxBytes && entries.Count > 1)
            {
                entries.RemoveAt(0);
                bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(SchemaVersion, entry.Character ?? doc.LastCharacter, entries), Json);
            }
            return Write(bytes);
        }
    }

    /// <summary>Delete all history (the user's explicit request). Missing history is success.</summary>
    public string? Delete()
    {
        lock (gate)
        {
            try { File.Delete(Path); File.Delete(Path + ".tmp"); return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Could not delete history: {e.Message}"; }
        }
    }

    // Missing file: empty history. Unreadable, oversized, malformed or newer: refuse (never overwrite).
    private (Document? Doc, string? Problem) Read()
    {
        byte[] bytes;
        try
        {
            if (!File.Exists(Path)) return (new(SchemaVersion, null, []), null);
            using var stream = File.OpenRead(Path);
            if (stream.Length > MaxBytes) return (null, "History file is larger than expected; not changed. Delete history to start again.");
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, $"History unavailable: {e.Message}");
        }
        try
        {
            var doc = JsonSerializer.Deserialize<Document>(bytes, Json);
            if (doc is not { SchemaVersion: SchemaVersion, Entries: not null } || doc.Entries.Any(e => e is null
                || e.Identity != CombatHistoryEntry.Unverified || !TryLabel(e.Character, out var l) || l != e.Character || e.FightList is null))
                return (null, "History file has an unsupported version or damaged records; not changed. Delete history to start again.");
            return (doc, null);
        }
        catch (JsonException)
        {
            return (null, "History file is damaged; not changed. Delete history to start again.");
        }
    }

    private string? Write(byte[] bytes)
    {
        var temp = Path + ".tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, Path, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception) { /* best effort */ }
            return $"History not saved: {e.Message}";
        }
    }

    public static string Summary(int count, string? problem) => problem ?? (count == 0 ? "No combat watches saved."
        : string.Create(CultureInfo.InvariantCulture, $"{count} combat watches saved (character unverified)."));
}
