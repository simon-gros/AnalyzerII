# Event stream contract (NDJSON)

Status: version 1 (P01.02). The analysis core (Rust, `rust/analyzer-core/src/events.rs`) produces events; the managed session model (C#, `desktop/AnalyzerII.Core/Events/`) consumes them. Both validate with the same rules and are tested against the shared cases in `tests/fixtures/events/`. C++ supplies frames (see [frame contract](FRAME_CONTRACT.md)) and does not read or write events.

## Framing

- One event per line, UTF-8 without a byte order mark, lines separated by `\n`. One `\r` at the end of a line is removed, so CRLF input is accepted. A final newline after the last event is optional.
- Every line must hold exactly one JSON object. Blank lines are invalid.
- A line may be at most 65536 bytes, excluding the line ending.
- Diagnostics never go to the event stream (stdout); use stderr.

## Strict JSON

On top of RFC 8259, a line is `invalid_json` when it:

- is not valid UTF-8, or contains a string or object key with an unpaired UTF-16 surrogate escape (for example `"\ud800"`);
- has a number that is not finite as an IEEE double (for example `1e400`);
- repeats an object key in the same object, compared after decoding escapes (`{"a":1,"a":2}` is a duplicate);
- nests objects or arrays deeper than 8 levels (the line's root object is level 1).

These rules exist because JSON libraries handle these cases differently, so the producer and consumer could otherwise read the same line differently.

## Field types

| Kind | Rule |
| --- | --- |
| integer | A JSON number written as plain digits without sign, fraction or exponent (`0` or `[1-9][0-9]*`), at most 9007199254740991 (2^53-1). Anything else that is a number (`-1`, `-0`, `1.0`, `1e3`, larger values) is `invalid_value`; a non-number is `wrong_type`. |
| id | String of 1-128 ASCII characters: first `A-Z a-z 0-9`, then also `. _ : -`. |
| type name | String of at most 64 ASCII characters: one or more dot-separated parts, each `[a-z][a-z0-9_]*`. |
| enum | One of the listed strings, case-sensitive. |
| nullable | The key must be present; `null` is allowed. Missing keys are `missing_field`. |
| optional | The key may be absent; absent and `null` mean the same thing. |

## Envelope (every event)

Checked in this order:

| Field | Kind | Meaning |
| --- | --- | --- |
| `schema_version` | integer | Must be `1`; other integers are `unsupported_version`. |
| `type` | type name | Event type. |
| `sequence` | integer >= 1 | Position in the session stream, starting at 1, contiguous. |
| `session_id` | id | Session this event belongs to. |
| `monotonic_ms` | integer | Emission time in milliseconds on the session's monotonic clock (frame `monotonic_ns` / 1 000 000). Not wall time. |
| `correlation_id` | optional id | Links related events, for example an observation and a later recommendation. |

After the envelope, an event whose `type` is not listed below is reported as `unsupported_type`. It is not an error: consumers skip it, but it still counts for the stream rules. Unknown fields are ignored on every event. Adding event types or optional fields is a compatible change and keeps `schema_version` 1; any other change needs a new version.

## Event types

### `session.started`

| Field | Kind | Meaning |
| --- | --- | --- |
| `profile_id` | id | Profile in use. |
| `mode` | enum `live`, `replay`, `synthetic` | Where observations come from. Replay and synthetic sessions must never be treated as live data. |

### `session.ended`

| Field | Kind | Meaning |
| --- | --- | --- |
| `reason` | enum `stopped`, `end_of_stream`, `source_lost`, `error` | Why the session ended. |

### `observation`

Checked in this order:

| Field | Kind | Meaning |
| --- | --- | --- |
| `frame_id` | nullable integer | Source frame, or `null` when not derived from a frame. |
| `source` | id | Producer, for example `ocr` or `pixel`. |
| `entity_id` | id | What was observed, for example `player`. |
| `signal_id` | id | Which signal, for example `health.current`. |
| `value` | nullable number, string or boolean | The observed value. Strings at most 1024 UTF-8 bytes. Objects and arrays are `wrong_type`. |
| `unit` | nullable id | Unit of a numeric value, for example `percent`, `ms`, `count`. |
| `confidence` | number in [0, 1] | Recognition confidence. Required, never `null`. |
| `quality` | enum `valid`, `estimated`, `unknown`, `stale`, `occluded`, `unavailable` | Observation quality. |
| `observed_at_ms` | integer | When the observed state was captured, same clock as `monotonic_ms`. |
| `expires_at_ms` | nullable integer | When the value stops being current; `null` if it does not expire. |
| `provenance` | object | `detector` (id), `detector_version` (integer >= 1), optional `region` (id). |

Then these consistency rules, reported as `inconsistent`:

1. `value`: `value` is `null` if and only if `quality` is `unknown`, `occluded` or `unavailable`. A missing value is never written as 0, and an unknown quality never carries a value.
2. `observed_at_ms`: must not be later than `monotonic_ms`.
3. `expires_at_ms`: when not `null`, must be later than `observed_at_ms`.

## Line errors

A rejected line reports one error code and, where applicable, the field (nested fields as `provenance.detector`). The first failing check in the documented order wins.

| Code | Meaning |
| --- | --- |
| `line_too_long` | Line exceeds 65536 bytes. |
| `invalid_json` | Not a single strict JSON value (see "Strict JSON"). |
| `not_object` | Valid JSON, but not an object. |
| `missing_field` | Required key absent. |
| `wrong_type` | Wrong JSON type, including `null` where not allowed. |
| `invalid_value` | Right JSON type, but outside the allowed values. |
| `unsupported_version` | `schema_version` is an integer other than 1. |
| `inconsistent` | Fields are individually valid but contradict each other. |

## Stream rules

A stream is one session. Checked per line, in order, stopping at the first problem (reported as `<code>@<line>`, lines counted from 1):

1. The line must be a valid event, or `unsupported_type` (skipped). Otherwise its line error is reported, for example `missing_field:sequence@2`.
2. `first_event_not_session_started`: the first event must be `session.started`.
3. `duplicate_session_started`: `session.started` may appear only once.
4. `session_id_changed`: every event must carry the first event's `session_id`.
5. `sequence_not_contiguous`: `sequence` must be 1 for the first event and grow by exactly 1.
6. `time_regressed`: `monotonic_ms` must never decrease.
7. `event_after_end`: nothing may follow `session.ended`.

A stream with no lines is `empty`. A valid stream that ends with `session.ended` is `ok`; one that stops without it is `unterminated` (for example, the producer crashed), and its events remain usable.

## Example

A complete session is in `tests/fixtures/events/examples.ndjson`:

```json
{"schema_version":1,"type":"session.started","sequence":1,"session_id":"s-0001","monotonic_ms":1000,"profile_id":"demo","mode":"replay"}
{"schema_version":1,"type":"observation","sequence":2,"session_id":"s-0001","monotonic_ms":1500,"correlation_id":null,"frame_id":42,"source":"ocr","entity_id":"player","signal_id":"health.current","value":1234,"unit":"hp","confidence":0.97,"quality":"valid","observed_at_ms":1490,"expires_at_ms":2490,"provenance":{"detector":"numeric_text","detector_version":1,"region":"health_bar"}}
{"schema_version":1,"type":"observation","sequence":3,"session_id":"s-0001","monotonic_ms":1500,"frame_id":42,"source":"ocr","entity_id":"target","signal_id":"health.current","value":null,"unit":"hp","confidence":0.0,"quality":"occluded","observed_at_ms":1490,"expires_at_ms":null,"provenance":{"detector":"numeric_text","detector_version":1,"region":"target_bar"}}
{"schema_version":1,"type":"session.ended","sequence":4,"session_id":"s-0001","monotonic_ms":2000,"reason":"end_of_stream"}
```