using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace AnalyzerII.Core.Events;

/// <summary>Validates and parses one NDJSON event line (docs/EVENTS.md).</summary>
public static class EventParser
{
    public const ulong SchemaVersion = 1;
    public const int MaxLineBytes = 65536;
    public const int MaxDepth = 8;
    public const ulong MaxSafeInteger = (1UL << 53) - 1;
    public const int MaxValueStringBytes = 1024;
    private const int MaxIdBytes = 128;
    private const int MaxTypeBytes = 64;

    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 64,
    };

    private sealed class LineException(EventError error) : Exception(error.ToString())
    {
        public EventError Error { get; } = error;
    }

    private static LineException Fail(EventErrorCode code, string? field = null) => new(new EventError(code, field));

    /// <summary>Parses a line without its line ending.</summary>
    public static bool TryParse(ReadOnlyMemory<byte> line, [NotNullWhen(true)] out AnalyzerEvent? evt,
        [NotNullWhen(false)] out EventError? error)
    {
        try
        {
            evt = Parse(line);
            error = null;
            return true;
        }
        catch (LineException e)
        {
            evt = null;
            error = e.Error;
            return false;
        }
    }

    private static AnalyzerEvent Parse(ReadOnlyMemory<byte> line)
    {
        if (line.Length > MaxLineBytes)
            throw Fail(EventErrorCode.LineTooLong);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line, Options);
        }
        catch (JsonException)
        {
            throw Fail(EventErrorCode.InvalidJson);
        }
        using (document)
        {
            var root = document.RootElement;
            if (!IsStrict(root, 1))
                throw Fail(EventErrorCode.InvalidJson);
            if (root.ValueKind != JsonValueKind.Object)
                throw Fail(EventErrorCode.NotObject);

            var version = Integer(Required(root, "schema_version", "schema_version"), "schema_version");
            if (version != SchemaVersion)
                throw Fail(EventErrorCode.UnsupportedVersion, "schema_version");
            var typeElement = Required(root, "type", "type");
            if (typeElement.ValueKind != JsonValueKind.String)
                throw Fail(EventErrorCode.WrongType, "type");
            var type = typeElement.GetString()!;
            if (!IsTypeName(type))
                throw Fail(EventErrorCode.InvalidValue, "type");
            var sequence = Integer(Required(root, "sequence", "sequence"), "sequence");
            if (sequence == 0)
                throw Fail(EventErrorCode.InvalidValue, "sequence");
            var envelope = new EventEnvelope(
                type,
                sequence,
                Id(Required(root, "session_id", "session_id"), "session_id"),
                Integer(Required(root, "monotonic_ms", "monotonic_ms"), "monotonic_ms"),
                Optional(root, "correlation_id", e => Id(e, "correlation_id")));

            EventBody body = type switch
            {
                "session.started" => new SessionStarted(
                    Id(Required(root, "profile_id", "profile_id"), "profile_id"),
                    Enum(Required(root, "mode", "mode"), "mode", SessionModes)),
                "session.ended" => new SessionEnded(Enum(Required(root, "reason", "reason"), "reason", EndReasons)),
                "observation" => ParseObservation(root, envelope.MonotonicMs),
                _ => new UnsupportedEvent(),
            };
            return new AnalyzerEvent(envelope, body);
        }
    }

    private static Observation ParseObservation(JsonElement root, ulong monotonicMs)
    {
        var frameId = Nullable(Required(root, "frame_id", "frame_id"), e => Integer(e, "frame_id"));
        var source = Id(Required(root, "source", "source"), "source");
        var entityId = Id(Required(root, "entity_id", "entity_id"), "entity_id");
        var signalId = Id(Required(root, "signal_id", "signal_id"), "signal_id");
        var valueElement = Required(root, "value", "value");
        ObservedValue? value = valueElement.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.True => new BoolValue(true),
            JsonValueKind.False => new BoolValue(false),
            JsonValueKind.Number => new NumberValue(valueElement.GetDouble()),
            JsonValueKind.String => Encoding.UTF8.GetByteCount(valueElement.GetString()!) <= MaxValueStringBytes
                ? new TextValue(valueElement.GetString()!)
                : throw Fail(EventErrorCode.InvalidValue, "value"),
            _ => throw Fail(EventErrorCode.WrongType, "value"),
        };
        var unit = Nullable(Required(root, "unit", "unit"), e => Id(e, "unit"));
        var confidenceElement = Required(root, "confidence", "confidence");
        if (confidenceElement.ValueKind != JsonValueKind.Number)
            throw Fail(EventErrorCode.WrongType, "confidence");
        var confidence = confidenceElement.GetDouble();
        if (!(confidence >= 0.0 && confidence <= 1.0))
            throw Fail(EventErrorCode.InvalidValue, "confidence");
        var quality = Enum(Required(root, "quality", "quality"), "quality", Qualities);
        var observedAt = Integer(Required(root, "observed_at_ms", "observed_at_ms"), "observed_at_ms");
        var expiresAt = Nullable(Required(root, "expires_at_ms", "expires_at_ms"), e => Integer(e, "expires_at_ms"));
        var p = Required(root, "provenance", "provenance");
        if (p.ValueKind != JsonValueKind.Object)
            throw Fail(EventErrorCode.WrongType, "provenance");
        var detector = Id(Required(p, "detector", "provenance.detector"), "provenance.detector");
        var detectorVersion = Integer(Required(p, "detector_version", "provenance.detector_version"),
            "provenance.detector_version");
        if (detectorVersion == 0)
            throw Fail(EventErrorCode.InvalidValue, "provenance.detector_version");
        var region = Optional(p, "region", e => Id(e, "provenance.region"));

        var noValueQuality = quality is Quality.Unknown or Quality.Occluded or Quality.Unavailable;
        if (value is null != noValueQuality)
            throw Fail(EventErrorCode.Inconsistent, "value");
        if (observedAt > monotonicMs)
            throw Fail(EventErrorCode.Inconsistent, "observed_at_ms");
        if (expiresAt is { } expires && expires <= observedAt)
            throw Fail(EventErrorCode.Inconsistent, "expires_at_ms");

        return new Observation(frameId, source, entityId, signalId, value, unit, confidence, quality, observedAt,
            expiresAt, new Provenance(detector, detectorVersion, region));
    }

    // Strict JSON rules that System.Text.Json does not enforce by itself: duplicate keys,
    // nesting depth, non-finite numbers and unpaired surrogates (docs/EVENTS.md, "Strict JSON").
    private static bool IsStrict(JsonElement element, int depth)
    {
        try
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    if (depth > MaxDepth)
                        return false;
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var property in element.EnumerateObject())
                    {
                        if (!keys.Add(property.Name) || !IsStrict(property.Value, depth + 1))
                            return false;
                    }
                    return true;
                case JsonValueKind.Array:
                    if (depth > MaxDepth)
                        return false;
                    foreach (var item in element.EnumerateArray())
                    {
                        if (!IsStrict(item, depth + 1))
                            return false;
                    }
                    return true;
                case JsonValueKind.String:
                    _ = element.GetString();
                    return true;
                case JsonValueKind.Number:
                    return element.TryGetDouble(out var number) && double.IsFinite(number);
                default:
                    return true;
            }
        }
        catch (InvalidOperationException)
        {
            // Unpaired surrogate in a string or property name.
            return false;
        }
    }

    private static JsonElement Required(JsonElement obj, string key, string path) =>
        obj.TryGetProperty(key, out var value) ? value : throw Fail(EventErrorCode.MissingField, path);

    private static T? Optional<T>(JsonElement obj, string key, Func<JsonElement, T> read) where T : class =>
        obj.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null ? read(value) : null;

    private static T? Nullable<T>(JsonElement value, Func<JsonElement, T> read) where T : class =>
        value.ValueKind == JsonValueKind.Null ? null : read(value);

    private static ulong? Nullable(JsonElement value, Func<JsonElement, ulong> read) =>
        value.ValueKind == JsonValueKind.Null ? null : read(value);

    /// <summary>Plain digit token (no sign, fraction or exponent) up to 2^53-1.</summary>
    private static ulong Integer(JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.Number)
            throw Fail(EventErrorCode.WrongType, path);
        var raw = value.GetRawText();
        var plain = raw.Length > 0 && raw.All(char.IsAsciiDigit) && (raw.Length == 1 || raw[0] != '0');
        if (!plain || !ulong.TryParse(raw, out var result) || result > MaxSafeInteger)
            throw Fail(EventErrorCode.InvalidValue, path);
        return result;
    }

    private static string Id(JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.String)
            throw Fail(EventErrorCode.WrongType, path);
        var s = value.GetString()!;
        return IsId(s) ? s : throw Fail(EventErrorCode.InvalidValue, path);
    }

    private static T Enum<T>(JsonElement value, string path, IReadOnlyDictionary<string, T> names)
    {
        if (value.ValueKind != JsonValueKind.String)
            throw Fail(EventErrorCode.WrongType, path);
        return names.TryGetValue(value.GetString()!, out var result) ? result : throw Fail(EventErrorCode.InvalidValue, path);
    }

    public static bool IsId(string s) =>
        s.Length is > 0 and <= MaxIdBytes
        && char.IsAsciiLetterOrDigit(s[0])
        && s.Skip(1).All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-');

    public static bool IsTypeName(string s) =>
        s.Length <= MaxTypeBytes
        && s.Split('.').All(part =>
            part.Length > 0
            && char.IsAsciiLetterLower(part[0])
            && part.Skip(1).All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'));

    public static readonly IReadOnlyDictionary<string, Quality> Qualities = new Dictionary<string, Quality>(StringComparer.Ordinal)
    {
        ["valid"] = Quality.Valid,
        ["estimated"] = Quality.Estimated,
        ["unknown"] = Quality.Unknown,
        ["stale"] = Quality.Stale,
        ["occluded"] = Quality.Occluded,
        ["unavailable"] = Quality.Unavailable,
    };

    public static readonly IReadOnlyDictionary<string, SessionMode> SessionModes = new Dictionary<string, SessionMode>(StringComparer.Ordinal)
    {
        ["live"] = SessionMode.Live,
        ["replay"] = SessionMode.Replay,
        ["synthetic"] = SessionMode.Synthetic,
    };

    public static readonly IReadOnlyDictionary<string, EndReason> EndReasons = new Dictionary<string, EndReason>(StringComparer.Ordinal)
    {
        ["stopped"] = EndReason.Stopped,
        ["end_of_stream"] = EndReason.EndOfStream,
        ["source_lost"] = EndReason.SourceLost,
        ["error"] = EndReason.Error,
    };
}