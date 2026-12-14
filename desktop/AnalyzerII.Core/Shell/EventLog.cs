using System.Globalization;
using AnalyzerII.Core.Events;

namespace AnalyzerII.Core.Shell;

/// <summary>
/// One displayed event (P08.05 event log). Missing values stay missing: <see cref="Value"/> is null
/// and renders as a dash. <see cref="Problem"/> marks anything an operator should look at.
/// </summary>
public sealed record EventLogRow(
    ulong Sequence,
    ulong TimeMs,
    string Type,
    string Entity,
    string Signal,
    string? Value,
    string? Unit,
    Events.Quality? Quality,
    double? Confidence,
    string Source,
    string? Correlation)
{
    public string TimeText => (TimeMs / 1000.0).ToString("0.000", CultureInfo.CurrentCulture) + " s";
    public string ValueText => Value is null ? "—" : Unit is null ? Value : $"{Value} {Unit}";
    public string QualityText => Quality?.ToString().ToLowerInvariant() ?? "";
    public string ConfidenceText => Confidence is double c ? c.ToString("0.00", CultureInfo.CurrentCulture) : "";
    /// <summary>One sentence per row for screen readers; says "missing" rather than reading a dash.</summary>
    public string AutomationText =>
        $"{(Problem ? "Check: " : "")}#{Sequence} at {TimeText}, {Type}, {Entity} {Signal}, value {(Value is null ? "missing" : ValueText)}"
        + (Quality is null ? "" : $", {QualityText}, confidence {ConfidenceText}");

    public bool Problem => Type == "observation" && (Value is null || Quality is not Events.Quality.Valid)
        || Type == "session.ended" && Entity != "end_of_stream" && Entity != "stopped"
        || Type.StartsWith("unsupported", StringComparison.Ordinal);

    public static EventLogRow From(AnalyzerEvent evt)
    {
        var env = evt.Envelope;
        return evt.Body switch
        {
            Observation o => new(env.Sequence, env.MonotonicMs, env.Type, o.EntityId, o.SignalId, Format(o.Value), o.Unit,
                o.Quality, o.Confidence, o.Source, env.CorrelationId),
            SessionStarted s => new(env.Sequence, env.MonotonicMs, env.Type, s.ProfileId, "mode", s.Mode.ToString().ToLowerInvariant(),
                null, null, null, "session", env.CorrelationId),
            SessionEnded e => new(env.Sequence, env.MonotonicMs, env.Type, Wire(e.Reason), "reason", Wire(e.Reason),
                null, null, null, "session", env.CorrelationId),
            _ => new(env.Sequence, env.MonotonicMs, "unsupported: " + env.Type, "", "", null, null, null, null, "", env.CorrelationId),
        };
    }

    private static string Wire(EndReason reason) => reason switch
    {
        EndReason.EndOfStream => "end_of_stream",
        EndReason.SourceLost => "source_lost",
        _ => reason.ToString().ToLowerInvariant(),
    };

    private static string? Format(ObservedValue? value) => value switch
    {
        null => null,
        NumberValue n => n.Value.ToString("G", CultureInfo.CurrentCulture),
        BoolValue b => b.Value ? "true" : "false",
        TextValue t => t.Value,
        _ => null,
    };
}

/// <summary>Parsed events plus how loading ended. Rows before the first invalid line are kept.</summary>
public sealed record EventLogData(string Source, IReadOnlyList<EventLogRow> Rows, long Dropped, StreamStatus Status, string? Error)
{
    public static EventLogData Empty { get; } = new("", [], 0, StreamStatus.Empty, null);

    /// <summary>
    /// Validate and keep at most <paramref name="capacity"/> newest events. Loading stops at the first
    /// line that breaks the event contract or stream rules; the error names the rule and line.
    /// </summary>
    public static EventLogData Parse(ReadOnlyMemory<byte> data, string source, int capacity = EventLogViewModel.DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        var ring = new Queue<EventLogRow>(Math.Min(capacity, 1024));
        long dropped = 0;
        var validator = new EventStreamValidator();
        string? error = null;
        foreach (var line in EventStreamValidator.SplitLines(data))
        {
            if (!validator.TryPush(line, out var evt, out var problem))
            {
                error = $"Stopped at {problem}: events after this line were not loaded.";
                break;
            }
            if (ring.Count == capacity) { ring.Dequeue(); dropped++; }
            ring.Enqueue(EventLogRow.From(evt!));
        }
        return new EventLogData(source, ring.ToArray(), dropped, validator.Status, error);
    }
}

public enum EventSort { Sequence, Time, Type, Entity, Signal, Value, Quality, Confidence }

/// <summary>
/// Filter, sort and summarise a loaded event log. Pure state: file reading and threading belong to
/// the caller, which parses off the UI thread and calls <see cref="Show"/> on it.
/// </summary>
public sealed class EventLogViewModel : ObservableObject
{
    public const int DefaultCapacity = 10_000;
    public const string AllTypes = "All types";
    public const string AllQualities = "All qualities";

    private EventLogData data = EventLogData.Empty;
    private IReadOnlyList<EventLogRow> rows = [];
    private string text = "";
    private string type = AllTypes;
    private string quality = AllQualities;
    private bool problemsOnly;
    private EventSort sort = EventSort.Sequence;
    private bool descending;

    public IReadOnlyList<EventLogRow> Rows { get => rows; private set => Set(ref rows, value); }
    public IReadOnlyList<string> Types { get; private set; } = [AllTypes];
    public IReadOnlyList<string> Qualities { get; } =
        [AllQualities, .. Enum.GetValues<Events.Quality>().Select(q => q.ToString().ToLowerInvariant())];

    public string Text { get => text; set { if (Set(ref text, value ?? "")) Apply(); } }
    public string Type { get => type; set { if (Set(ref type, value ?? AllTypes)) Apply(); } }
    public string Quality { get => quality; set { if (Set(ref quality, value ?? AllQualities)) Apply(); } }
    public bool ProblemsOnly { get => problemsOnly; set { if (Set(ref problemsOnly, value)) Apply(); } }
    public EventSort Sort => sort;
    public bool Descending => descending;

    public string Summary
    {
        get
        {
            if (data.Source.Length == 0) return "No events loaded.";
            var total = data.Rows.Count;
            var parts = new List<string> { $"{Rows.Count} of {total} events shown" };
            if (data.Dropped > 0) parts.Add($"{data.Dropped} oldest dropped (limit {DefaultCapacity})");
            if (data.Status == StreamStatus.Unterminated && data.Error is null) parts.Add("stream has no session end");
            return $"{data.Source}: " + string.Join(", ", parts) + ".";
        }
    }

    public string? Error => data.Error;

    public void Show(EventLogData loaded)
    {
        data = loaded;
        Types = [AllTypes, .. loaded.Rows.Select(r => r.Type).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Raise(nameof(Types));
        if (!Types.Contains(type)) { type = AllTypes; Raise(nameof(Type)); }
        Raise(nameof(Error));
        Apply();
    }

    /// <summary>Clicking the active column flips direction; another column sorts ascending.</summary>
    public void SortBy(EventSort column)
    {
        descending = column == sort && !descending;
        sort = column;
        Raise(nameof(Sort));
        Raise(nameof(Descending));
        Apply();
    }

    private void Apply()
    {
        IEnumerable<EventLogRow> query = data.Rows;
        if (type != AllTypes) query = query.Where(r => r.Type == type);
        if (quality != AllQualities) query = query.Where(r => r.QualityText == quality);
        if (problemsOnly) query = query.Where(r => r.Problem);
        var needle = text.Trim();
        if (needle.Length > 0)
            query = query.Where(r => Contains(r.Entity, needle) || Contains(r.Signal, needle) || Contains(r.Value, needle)
                || Contains(r.Correlation, needle) || Contains(r.Source, needle) || Contains(r.Type, needle));
        // Sequence is the tie-breaker so equal keys keep stream order in both directions.
        var ordered = sort switch
        {
            EventSort.Time => Order(query, r => r.TimeMs),
            EventSort.Type => Order(query, r => r.Type, StringComparer.Ordinal),
            EventSort.Entity => Order(query, r => r.Entity, StringComparer.OrdinalIgnoreCase),
            EventSort.Signal => Order(query, r => r.Signal, StringComparer.OrdinalIgnoreCase),
            // Missing values sort after present ones ascending; numbers compare numerically.
            EventSort.Value => Order(query, r => (r.Value is null, NumericKey(r.Value), r.Value ?? ""), Comparer<(bool, double, string)>.Default),
            EventSort.Quality => Order(query, r => (r.Quality is null, (int?)r.Quality ?? 0), Comparer<(bool, int)>.Default),
            EventSort.Confidence => Order(query, r => (r.Confidence is null, r.Confidence ?? 0), Comparer<(bool, double)>.Default),
            _ => Order(query, r => r.Sequence),
        };
        Rows = ordered.ToList();
        Raise(nameof(Summary));
    }

    private IOrderedEnumerable<EventLogRow> Order<TKey>(IEnumerable<EventLogRow> rows, Func<EventLogRow, TKey> key, IComparer<TKey>? comparer = null) =>
        descending
            ? rows.OrderByDescending(key, comparer).ThenByDescending(r => r.Sequence)
            : rows.OrderBy(key, comparer).ThenBy(r => r.Sequence);

    private static double NumericKey(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) ? d : double.NaN;

    private static bool Contains(string? haystack, string needle) =>
        haystack is not null && haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);
}
