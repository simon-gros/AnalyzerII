namespace AnalyzerII.Core.Events;

public enum StreamRule
{
    FirstEventNotSessionStarted,
    DuplicateSessionStarted,
    SessionIdChanged,
    SequenceNotContiguous,
    TimeRegressed,
    EventAfterEnd,
}

public enum StreamStatus { Empty, Unterminated, Ended }

/// <summary>A stream problem at a 1-based line: either a line error or a broken stream rule.</summary>
public sealed record StreamError(EventError? LineError, StreamRule? Rule, ulong Line)
{
    public override string ToString() => (LineError?.ToString() ?? WireName(Rule!.Value)) + "@" + Line;

    public static string WireName(StreamRule rule) => rule switch
    {
        StreamRule.FirstEventNotSessionStarted => "first_event_not_session_started",
        StreamRule.DuplicateSessionStarted => "duplicate_session_started",
        StreamRule.SessionIdChanged => "session_id_changed",
        StreamRule.SequenceNotContiguous => "sequence_not_contiguous",
        StreamRule.TimeRegressed => "time_regressed",
        StreamRule.EventAfterEnd => "event_after_end",
        _ => throw new ArgumentOutOfRangeException(nameof(rule)),
    };
}

/// <summary>Applies the stream rules (docs/EVENTS.md) to one session's lines in order.</summary>
public sealed class EventStreamValidator
{
    private ulong _lines;
    private string? _sessionId;
    private ulong _lastSequence;
    private ulong _lastMs;
    private bool _ended;

    public StreamStatus Status => _lines == 0 ? StreamStatus.Empty : _ended ? StreamStatus.Ended : StreamStatus.Unterminated;

    /// <summary>Validates the next line. After an error the stream must not be used further.</summary>
    public bool TryPush(ReadOnlyMemory<byte> line, out AnalyzerEvent? evt, out StreamError? error)
    {
        var at = ++_lines;
        evt = null;
        if (!EventParser.TryParse(line, out var parsed, out var lineError))
        {
            error = new StreamError(lineError, null, at);
            return false;
        }
        var env = parsed.Envelope;
        var isStart = parsed.Body is SessionStarted;
        StreamRule? broken = null;
        if (_sessionId is null && !isStart)
            broken = StreamRule.FirstEventNotSessionStarted;
        else if (_sessionId is not null && isStart)
            broken = StreamRule.DuplicateSessionStarted;
        else if (_sessionId is not null && _sessionId != env.SessionId)
            broken = StreamRule.SessionIdChanged;
        else if (env.Sequence != _lastSequence + 1)
            broken = StreamRule.SequenceNotContiguous;
        else if (env.MonotonicMs < _lastMs)
            broken = StreamRule.TimeRegressed;
        else if (_ended)
            broken = StreamRule.EventAfterEnd;
        if (broken is { } rule)
        {
            error = new StreamError(null, rule, at);
            return false;
        }
        _sessionId ??= env.SessionId;
        _lastSequence = env.Sequence;
        _lastMs = env.MonotonicMs;
        _ended = parsed.Body is SessionEnded;
        evt = parsed;
        error = null;
        return true;
    }

    /// <summary>
    /// Splits NDJSON input into lines: <c>\n</c> separated, one trailing <c>\r</c> removed from each
    /// line, and no empty line produced for a final newline.
    /// </summary>
    public static IEnumerable<ReadOnlyMemory<byte>> SplitLines(ReadOnlyMemory<byte> data)
    {
        if (data.IsEmpty)
            yield break;
        var body = data.Span[^1] == (byte)'\n' ? data[..^1] : data;
        while (true)
        {
            var newline = body.Span.IndexOf((byte)'\n');
            var line = newline < 0 ? body : body[..newline];
            if (!line.IsEmpty && line.Span[^1] == (byte)'\r')
                line = line[..^1];
            yield return line;
            if (newline < 0)
                yield break;
            body = body[(newline + 1)..];
        }
    }

    /// <summary>Validates a whole stream; returns the status, or the first error.</summary>
    public static bool TryValidate(ReadOnlyMemory<byte> data, out StreamStatus status, out StreamError? error)
    {
        var validator = new EventStreamValidator();
        foreach (var line in SplitLines(data))
        {
            if (!validator.TryPush(line, out _, out error))
            {
                status = validator.Status;
                return false;
            }
        }
        status = validator.Status;
        error = null;
        return true;
    }
}