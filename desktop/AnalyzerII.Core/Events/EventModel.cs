namespace AnalyzerII.Core.Events;

// Event stream contract v1 (P01.02). See docs/EVENTS.md.

public enum EventErrorCode
{
    LineTooLong,
    InvalidJson,
    NotObject,
    MissingField,
    WrongType,
    InvalidValue,
    UnsupportedVersion,
    Inconsistent,
}

/// <summary>Why a line was rejected: the first failing check in the documented order.</summary>
public sealed record EventError(EventErrorCode Code, string? Field)
{
    public override string ToString() => Field is null ? WireName(Code) : $"{WireName(Code)}:{Field}";

    public static string WireName(EventErrorCode code) => code switch
    {
        EventErrorCode.LineTooLong => "line_too_long",
        EventErrorCode.InvalidJson => "invalid_json",
        EventErrorCode.NotObject => "not_object",
        EventErrorCode.MissingField => "missing_field",
        EventErrorCode.WrongType => "wrong_type",
        EventErrorCode.InvalidValue => "invalid_value",
        EventErrorCode.UnsupportedVersion => "unsupported_version",
        EventErrorCode.Inconsistent => "inconsistent",
        _ => throw new ArgumentOutOfRangeException(nameof(code)),
    };
}

public enum Quality { Valid, Estimated, Unknown, Stale, Occluded, Unavailable }

public enum SessionMode { Live, Replay, Synthetic }

public enum EndReason { Stopped, EndOfStream, SourceLost, Error }

public abstract record ObservedValue;

public sealed record NumberValue(double Value) : ObservedValue;

public sealed record TextValue(string Value) : ObservedValue;

public sealed record BoolValue(bool Value) : ObservedValue;

public sealed record EventEnvelope(string Type, ulong Sequence, string SessionId, ulong MonotonicMs, string? CorrelationId);

public sealed record Provenance(string Detector, ulong DetectorVersion, string? Region);

public abstract record EventBody;

public sealed record SessionStarted(string ProfileId, SessionMode Mode) : EventBody;

public sealed record SessionEnded(EndReason Reason) : EventBody;

/// <param name="Value">Null means missing, never zero.</param>
public sealed record Observation(
    ulong? FrameId,
    string Source,
    string EntityId,
    string SignalId,
    ObservedValue? Value,
    string? Unit,
    double Confidence,
    Quality Quality,
    ulong ObservedAtMs,
    ulong? ExpiresAtMs,
    Provenance Provenance) : EventBody;

/// <summary>A type this version does not know. Consumers skip it; stream rules still apply.</summary>
public sealed record UnsupportedEvent : EventBody;

public sealed record AnalyzerEvent(EventEnvelope Envelope, EventBody Body);