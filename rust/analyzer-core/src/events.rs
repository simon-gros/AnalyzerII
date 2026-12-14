//! Event stream contract v1 (P01.02): NDJSON observation and session events.
//! See docs/EVENTS.md. Tested against the shared cases in `tests/fixtures/events/`.

use serde::de::{self, DeserializeSeed, MapAccess, SeqAccess, Visitor};
use serde_json::{Map, Value};
use std::collections::HashSet;
use std::fmt;

pub const EVENT_SCHEMA_VERSION: u64 = 1;
pub const MAX_LINE_BYTES: usize = 65_536;
pub const MAX_DEPTH: usize = 8;
pub const MAX_SAFE_INTEGER: u64 = (1 << 53) - 1;
pub const MAX_VALUE_STRING_BYTES: usize = 1024;
const MAX_ID_BYTES: usize = 128;
const MAX_TYPE_BYTES: usize = 64;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ErrorCode {
    LineTooLong,
    InvalidJson,
    NotObject,
    MissingField,
    WrongType,
    InvalidValue,
    UnsupportedVersion,
    Inconsistent,
}

impl ErrorCode {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::LineTooLong => "line_too_long",
            Self::InvalidJson => "invalid_json",
            Self::NotObject => "not_object",
            Self::MissingField => "missing_field",
            Self::WrongType => "wrong_type",
            Self::InvalidValue => "invalid_value",
            Self::UnsupportedVersion => "unsupported_version",
            Self::Inconsistent => "inconsistent",
        }
    }
}

/// Why a line was rejected: the first failing check in the documented order.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct LineError {
    pub code: ErrorCode,
    /// Field path such as `sequence` or `provenance.detector`, when applicable.
    pub field: Option<&'static str>,
}

impl fmt::Display for LineError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self.field {
            Some(field) => write!(f, "{}:{field}", self.code.as_str()),
            None => f.write_str(self.code.as_str()),
        }
    }
}

impl std::error::Error for LineError {}

fn err(code: ErrorCode, field: &'static str) -> LineError {
    LineError {
        code,
        field: Some(field),
    }
}

fn whole(code: ErrorCode) -> LineError {
    LineError { code, field: None }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Quality {
    Valid,
    Estimated,
    Unknown,
    Stale,
    Occluded,
    Unavailable,
}

impl Quality {
    pub const ALL: [Quality; 6] = [
        Self::Valid,
        Self::Estimated,
        Self::Unknown,
        Self::Stale,
        Self::Occluded,
        Self::Unavailable,
    ];

    pub fn as_str(self) -> &'static str {
        match self {
            Self::Valid => "valid",
            Self::Estimated => "estimated",
            Self::Unknown => "unknown",
            Self::Stale => "stale",
            Self::Occluded => "occluded",
            Self::Unavailable => "unavailable",
        }
    }

    /// Qualities that carry no value; for these `value` must be null.
    pub fn has_no_value(self) -> bool {
        matches!(self, Self::Unknown | Self::Occluded | Self::Unavailable)
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum SessionMode {
    Live,
    Replay,
    Synthetic,
}

impl SessionMode {
    pub const ALL: [SessionMode; 3] = [Self::Live, Self::Replay, Self::Synthetic];

    pub fn as_str(self) -> &'static str {
        match self {
            Self::Live => "live",
            Self::Replay => "replay",
            Self::Synthetic => "synthetic",
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum EndReason {
    Stopped,
    EndOfStream,
    SourceLost,
    Error,
}

impl EndReason {
    pub const ALL: [EndReason; 4] = [
        Self::Stopped,
        Self::EndOfStream,
        Self::SourceLost,
        Self::Error,
    ];

    pub fn as_str(self) -> &'static str {
        match self {
            Self::Stopped => "stopped",
            Self::EndOfStream => "end_of_stream",
            Self::SourceLost => "source_lost",
            Self::Error => "error",
        }
    }
}

#[derive(Clone, Debug, PartialEq)]
pub enum ObservedValue {
    Number(f64),
    Text(String),
    Bool(bool),
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Envelope {
    pub event_type: String,
    pub sequence: u64,
    pub session_id: String,
    pub monotonic_ms: u64,
    pub correlation_id: Option<String>,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Provenance {
    pub detector: String,
    pub detector_version: u64,
    pub region: Option<String>,
}

#[derive(Clone, Debug, PartialEq)]
pub struct Observation {
    pub frame_id: Option<u64>,
    pub source: String,
    pub entity_id: String,
    pub signal_id: String,
    /// `None` means missing, never zero.
    pub value: Option<ObservedValue>,
    pub unit: Option<String>,
    pub confidence: f64,
    pub quality: Quality,
    pub observed_at_ms: u64,
    pub expires_at_ms: Option<u64>,
    pub provenance: Provenance,
}

#[derive(Clone, Debug, PartialEq)]
pub enum Body {
    SessionStarted {
        profile_id: String,
        mode: SessionMode,
    },
    SessionEnded {
        reason: EndReason,
    },
    Observation(Box<Observation>),
    /// A type this version does not know. Consumers skip it; stream rules still apply.
    Unsupported,
}

#[derive(Clone, Debug, PartialEq)]
pub struct Event {
    pub envelope: Envelope,
    pub body: Body,
}

// ---------------------------------------------------------------------------
// Strict JSON: duplicate keys and nesting depth (serde_json already rejects
// non-finite numbers and unpaired surrogates).

struct Strict {
    depth: usize,
}

impl Strict {
    fn container<E: de::Error>(&self) -> Result<Strict, E> {
        if self.depth > MAX_DEPTH {
            return Err(E::custom("nesting too deep"));
        }
        Ok(Strict {
            depth: self.depth + 1,
        })
    }
}

impl<'de> DeserializeSeed<'de> for Strict {
    type Value = ();

    fn deserialize<D: de::Deserializer<'de>>(self, deserializer: D) -> Result<(), D::Error> {
        deserializer.deserialize_any(self)
    }
}

impl<'de> Visitor<'de> for Strict {
    type Value = ();

    fn expecting(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str("a JSON value")
    }

    fn visit_bool<E>(self, _: bool) -> Result<(), E> {
        Ok(())
    }

    fn visit_i64<E>(self, _: i64) -> Result<(), E> {
        Ok(())
    }

    fn visit_u64<E>(self, _: u64) -> Result<(), E> {
        Ok(())
    }

    fn visit_f64<E: de::Error>(self, v: f64) -> Result<(), E> {
        if v.is_finite() {
            Ok(())
        } else {
            Err(E::custom("non-finite number"))
        }
    }

    fn visit_str<E>(self, _: &str) -> Result<(), E> {
        Ok(())
    }

    fn visit_unit<E>(self) -> Result<(), E> {
        Ok(())
    }

    fn visit_seq<A: SeqAccess<'de>>(self, mut seq: A) -> Result<(), A::Error> {
        let child = self.container()?;
        while seq
            .next_element_seed(Strict { depth: child.depth })?
            .is_some()
        {}
        Ok(())
    }

    fn visit_map<A: MapAccess<'de>>(self, mut map: A) -> Result<(), A::Error> {
        let child = self.container()?;
        let mut keys = HashSet::new();
        while let Some(key) = map.next_key::<String>()? {
            if !keys.insert(key) {
                return Err(de::Error::custom("duplicate key"));
            }
            map.next_value_seed(Strict { depth: child.depth })?;
        }
        Ok(())
    }
}

fn parse_strict(line: &[u8]) -> Result<Value, LineError> {
    let invalid = |_| whole(ErrorCode::InvalidJson);
    std::str::from_utf8(line).map_err(invalid_utf8)?;
    let mut deserializer = serde_json::Deserializer::from_slice(line);
    Strict { depth: 1 }
        .deserialize(&mut deserializer)
        .map_err(invalid)?;
    deserializer.end().map_err(invalid)?;
    serde_json::from_slice(line).map_err(invalid)
}

fn invalid_utf8(_: std::str::Utf8Error) -> LineError {
    whole(ErrorCode::InvalidJson)
}

// ---------------------------------------------------------------------------
// Field readers.

/// Whether `s` is a valid id (docs/EVENTS.md, "Field types").
pub fn is_id(s: &str) -> bool {
    let b = s.as_bytes();
    !b.is_empty()
        && b.len() <= MAX_ID_BYTES
        && b[0].is_ascii_alphanumeric()
        && b[1..]
            .iter()
            .all(|c| c.is_ascii_alphanumeric() || matches!(c, b'.' | b'_' | b':' | b'-'))
}

fn is_type_name(s: &str) -> bool {
    s.len() <= MAX_TYPE_BYTES
        && s.split('.').all(|part| {
            let b = part.as_bytes();
            !b.is_empty()
                && b[0].is_ascii_lowercase()
                && b[1..]
                    .iter()
                    .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || *c == b'_')
        })
}

fn required<'a>(
    obj: &'a Map<String, Value>,
    key: &str,
    path: &'static str,
) -> Result<&'a Value, LineError> {
    obj.get(key).ok_or(err(ErrorCode::MissingField, path))
}

fn as_integer(v: &Value, path: &'static str) -> Result<u64, LineError> {
    match v {
        // Only plain digit tokens become u64 in serde_json; -0, 1.0, 1e3 and
        // values beyond u64 are floats or negative and therefore invalid.
        Value::Number(n) => match n.as_u64() {
            Some(x) if x <= MAX_SAFE_INTEGER => Ok(x),
            _ => Err(err(ErrorCode::InvalidValue, path)),
        },
        _ => Err(err(ErrorCode::WrongType, path)),
    }
}

fn as_id(v: &Value, path: &'static str) -> Result<String, LineError> {
    match v {
        Value::String(s) if is_id(s) => Ok(s.clone()),
        Value::String(_) => Err(err(ErrorCode::InvalidValue, path)),
        _ => Err(err(ErrorCode::WrongType, path)),
    }
}

fn as_enum<T: Copy>(
    v: &Value,
    path: &'static str,
    all: &[T],
    name: fn(T) -> &'static str,
) -> Result<T, LineError> {
    match v {
        Value::String(s) => all
            .iter()
            .copied()
            .find(|x| name(*x) == s)
            .ok_or(err(ErrorCode::InvalidValue, path)),
        _ => Err(err(ErrorCode::WrongType, path)),
    }
}

fn nullable<T>(
    v: &Value,
    read: impl FnOnce(&Value) -> Result<T, LineError>,
) -> Result<Option<T>, LineError> {
    match v {
        Value::Null => Ok(None),
        other => read(other).map(Some),
    }
}

fn optional<T>(
    obj: &Map<String, Value>,
    key: &str,
    read: impl FnOnce(&Value) -> Result<T, LineError>,
) -> Result<Option<T>, LineError> {
    match obj.get(key) {
        None | Some(Value::Null) => Ok(None),
        Some(other) => read(other).map(Some),
    }
}

// ---------------------------------------------------------------------------
// Parsing.

/// Validates one line (without its line ending) and returns the event.
pub fn parse_line(line: &[u8]) -> Result<Event, LineError> {
    if line.len() > MAX_LINE_BYTES {
        return Err(whole(ErrorCode::LineTooLong));
    }
    let root = parse_strict(line)?;
    let obj = root.as_object().ok_or(whole(ErrorCode::NotObject))?;

    let version = as_integer(
        required(obj, "schema_version", "schema_version")?,
        "schema_version",
    )?;
    if version != EVENT_SCHEMA_VERSION {
        return Err(err(ErrorCode::UnsupportedVersion, "schema_version"));
    }
    let event_type = match required(obj, "type", "type")? {
        Value::String(s) if is_type_name(s) => s.clone(),
        Value::String(_) => return Err(err(ErrorCode::InvalidValue, "type")),
        _ => return Err(err(ErrorCode::WrongType, "type")),
    };
    let sequence = as_integer(required(obj, "sequence", "sequence")?, "sequence")?;
    if sequence == 0 {
        return Err(err(ErrorCode::InvalidValue, "sequence"));
    }
    let envelope = Envelope {
        event_type,
        sequence,
        session_id: as_id(required(obj, "session_id", "session_id")?, "session_id")?,
        monotonic_ms: as_integer(
            required(obj, "monotonic_ms", "monotonic_ms")?,
            "monotonic_ms",
        )?,
        correlation_id: optional(obj, "correlation_id", |v| as_id(v, "correlation_id"))?,
    };

    let body = match envelope.event_type.as_str() {
        "session.started" => Body::SessionStarted {
            profile_id: as_id(required(obj, "profile_id", "profile_id")?, "profile_id")?,
            mode: as_enum(
                required(obj, "mode", "mode")?,
                "mode",
                &SessionMode::ALL,
                SessionMode::as_str,
            )?,
        },
        "session.ended" => Body::SessionEnded {
            reason: as_enum(
                required(obj, "reason", "reason")?,
                "reason",
                &EndReason::ALL,
                EndReason::as_str,
            )?,
        },
        "observation" => {
            Body::Observation(Box::new(parse_observation(obj, envelope.monotonic_ms)?))
        }
        _ => Body::Unsupported,
    };
    Ok(Event { envelope, body })
}

fn parse_observation(
    obj: &Map<String, Value>,
    monotonic_ms: u64,
) -> Result<Observation, LineError> {
    let frame_id = nullable(required(obj, "frame_id", "frame_id")?, |v| {
        as_integer(v, "frame_id")
    })?;
    let source = as_id(required(obj, "source", "source")?, "source")?;
    let entity_id = as_id(required(obj, "entity_id", "entity_id")?, "entity_id")?;
    let signal_id = as_id(required(obj, "signal_id", "signal_id")?, "signal_id")?;
    let value = match required(obj, "value", "value")? {
        Value::Null => None,
        Value::Bool(b) => Some(ObservedValue::Bool(*b)),
        Value::Number(n) => Some(ObservedValue::Number(
            n.as_f64().ok_or(err(ErrorCode::InvalidValue, "value"))?,
        )),
        Value::String(s) if s.len() <= MAX_VALUE_STRING_BYTES => {
            Some(ObservedValue::Text(s.clone()))
        }
        Value::String(_) => return Err(err(ErrorCode::InvalidValue, "value")),
        _ => return Err(err(ErrorCode::WrongType, "value")),
    };
    let unit = nullable(required(obj, "unit", "unit")?, |v| as_id(v, "unit"))?;
    let confidence = match required(obj, "confidence", "confidence")? {
        Value::Number(n) => match n.as_f64() {
            Some(c) if (0.0..=1.0).contains(&c) => c,
            _ => return Err(err(ErrorCode::InvalidValue, "confidence")),
        },
        _ => return Err(err(ErrorCode::WrongType, "confidence")),
    };
    let quality = as_enum(
        required(obj, "quality", "quality")?,
        "quality",
        &Quality::ALL,
        Quality::as_str,
    )?;
    let observed_at_ms = as_integer(
        required(obj, "observed_at_ms", "observed_at_ms")?,
        "observed_at_ms",
    )?;
    let expires_at_ms = nullable(required(obj, "expires_at_ms", "expires_at_ms")?, |v| {
        as_integer(v, "expires_at_ms")
    })?;
    let provenance = match required(obj, "provenance", "provenance")? {
        Value::Object(p) => {
            let detector = as_id(
                required(p, "detector", "provenance.detector")?,
                "provenance.detector",
            )?;
            let detector_version = as_integer(
                required(p, "detector_version", "provenance.detector_version")?,
                "provenance.detector_version",
            )?;
            if detector_version == 0 {
                return Err(err(ErrorCode::InvalidValue, "provenance.detector_version"));
            }
            let region = optional(p, "region", |v| as_id(v, "provenance.region"))?;
            Provenance {
                detector,
                detector_version,
                region,
            }
        }
        _ => return Err(err(ErrorCode::WrongType, "provenance")),
    };

    if value.is_none() != quality.has_no_value() {
        return Err(err(ErrorCode::Inconsistent, "value"));
    }
    if observed_at_ms > monotonic_ms {
        return Err(err(ErrorCode::Inconsistent, "observed_at_ms"));
    }
    if expires_at_ms.is_some_and(|e| e <= observed_at_ms) {
        return Err(err(ErrorCode::Inconsistent, "expires_at_ms"));
    }

    Ok(Observation {
        frame_id,
        source,
        entity_id,
        signal_id,
        value,
        unit,
        confidence,
        quality,
        observed_at_ms,
        expires_at_ms,
        provenance,
    })
}

// ---------------------------------------------------------------------------
// Writing.

impl Event {
    /// Serializes the event as one NDJSON line (without a line ending). The result is
    /// validated before it is returned, so an event that breaks the contract (for example
    /// a non-finite value or a value that contradicts its quality) is never written.
    pub fn to_json_line(&self) -> Result<String, LineError> {
        let e = &self.envelope;
        let mut m = Map::new();
        m.insert("schema_version".into(), EVENT_SCHEMA_VERSION.into());
        m.insert("type".into(), e.event_type.clone().into());
        m.insert("sequence".into(), e.sequence.into());
        m.insert("session_id".into(), e.session_id.clone().into());
        m.insert("monotonic_ms".into(), e.monotonic_ms.into());
        if let Some(c) = &e.correlation_id {
            m.insert("correlation_id".into(), c.clone().into());
        }
        match &self.body {
            Body::SessionStarted { profile_id, mode } => {
                m.insert("profile_id".into(), profile_id.clone().into());
                m.insert("mode".into(), mode.as_str().into());
            }
            Body::SessionEnded { reason } => {
                m.insert("reason".into(), reason.as_str().into());
            }
            Body::Observation(o) => {
                m.insert("frame_id".into(), o.frame_id.into());
                m.insert("source".into(), o.source.clone().into());
                m.insert("entity_id".into(), o.entity_id.clone().into());
                m.insert("signal_id".into(), o.signal_id.clone().into());
                let value = match &o.value {
                    None => Value::Null,
                    Some(ObservedValue::Bool(b)) => (*b).into(),
                    Some(ObservedValue::Text(s)) => s.clone().into(),
                    Some(ObservedValue::Number(x)) => serde_json::Number::from_f64(*x)
                        .map(Value::Number)
                        .ok_or(err(ErrorCode::InvalidValue, "value"))?,
                };
                m.insert("value".into(), value);
                m.insert("unit".into(), o.unit.clone().into());
                let confidence = serde_json::Number::from_f64(o.confidence)
                    .ok_or(err(ErrorCode::InvalidValue, "confidence"))?;
                m.insert("confidence".into(), Value::Number(confidence));
                m.insert("quality".into(), o.quality.as_str().into());
                m.insert("observed_at_ms".into(), o.observed_at_ms.into());
                m.insert("expires_at_ms".into(), o.expires_at_ms.into());
                let mut p = Map::new();
                p.insert("detector".into(), o.provenance.detector.clone().into());
                p.insert(
                    "detector_version".into(),
                    o.provenance.detector_version.into(),
                );
                p.insert("region".into(), o.provenance.region.clone().into());
                m.insert("provenance".into(), Value::Object(p));
            }
            Body::Unsupported => return Err(err(ErrorCode::InvalidValue, "type")),
        }
        let line = Value::Object(m).to_string();
        parse_line(line.as_bytes())?;
        Ok(line)
    }
}

// ---------------------------------------------------------------------------
// Streams.

/// Splits NDJSON input into lines: `\n` separated, one trailing `\r` removed from each
/// line, and no empty line produced for a final newline.
pub fn split_lines(data: &[u8]) -> impl Iterator<Item = &[u8]> {
    let body = data.strip_suffix(b"\n").unwrap_or(data);
    body.split(|b| *b == b'\n')
        .take(if data.is_empty() { 0 } else { usize::MAX })
        .map(|line| line.strip_suffix(b"\r").unwrap_or(line))
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StreamRule {
    FirstEventNotSessionStarted,
    DuplicateSessionStarted,
    SessionIdChanged,
    SequenceNotContiguous,
    TimeRegressed,
    EventAfterEnd,
}

impl StreamRule {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::FirstEventNotSessionStarted => "first_event_not_session_started",
            Self::DuplicateSessionStarted => "duplicate_session_started",
            Self::SessionIdChanged => "session_id_changed",
            Self::SequenceNotContiguous => "sequence_not_contiguous",
            Self::TimeRegressed => "time_regressed",
            Self::EventAfterEnd => "event_after_end",
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StreamErrorKind {
    Line(LineError),
    Rule(StreamRule),
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct StreamError {
    pub kind: StreamErrorKind,
    /// 1-based line number.
    pub line: u64,
}

impl fmt::Display for StreamError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self.kind {
            StreamErrorKind::Line(e) => write!(f, "{e}@{}", self.line),
            StreamErrorKind::Rule(r) => write!(f, "{}@{}", r.as_str(), self.line),
        }
    }
}

impl std::error::Error for StreamError {}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StreamStatus {
    Empty,
    Unterminated,
    Ended,
}

impl StreamStatus {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::Empty => "empty",
            Self::Unterminated => "unterminated",
            Self::Ended => "ok",
        }
    }
}

/// Applies the stream rules to one session's lines in order.
#[derive(Debug, Default)]
pub struct StreamValidator {
    lines: u64,
    session_id: Option<String>,
    last_sequence: u64,
    last_ms: u64,
    ended: bool,
}

impl StreamValidator {
    pub fn new() -> Self {
        Self::default()
    }

    /// Validates the next line. After an error the stream must not be used further.
    pub fn push(&mut self, line: &[u8]) -> Result<Event, StreamError> {
        self.lines += 1;
        let at = self.lines;
        let rule = |r| StreamError {
            kind: StreamErrorKind::Rule(r),
            line: at,
        };
        let event = parse_line(line).map_err(|e| StreamError {
            kind: StreamErrorKind::Line(e),
            line: at,
        })?;
        let env = &event.envelope;
        let is_start = matches!(event.body, Body::SessionStarted { .. });
        match &self.session_id {
            None if !is_start => return Err(rule(StreamRule::FirstEventNotSessionStarted)),
            Some(_) if is_start => return Err(rule(StreamRule::DuplicateSessionStarted)),
            Some(id) if *id != env.session_id => return Err(rule(StreamRule::SessionIdChanged)),
            _ => {}
        }
        if env.sequence != self.last_sequence + 1 {
            return Err(rule(StreamRule::SequenceNotContiguous));
        }
        if env.monotonic_ms < self.last_ms {
            return Err(rule(StreamRule::TimeRegressed));
        }
        if self.ended {
            return Err(rule(StreamRule::EventAfterEnd));
        }
        if self.session_id.is_none() {
            self.session_id = Some(env.session_id.clone());
        }
        self.last_sequence = env.sequence;
        self.last_ms = env.monotonic_ms;
        self.ended = matches!(event.body, Body::SessionEnded { .. });
        Ok(event)
    }

    pub fn status(&self) -> StreamStatus {
        if self.lines == 0 {
            StreamStatus::Empty
        } else if self.ended {
            StreamStatus::Ended
        } else {
            StreamStatus::Unterminated
        }
    }
}

/// Validates a whole stream and returns its status, or the first error.
pub fn validate_stream(data: &[u8]) -> Result<StreamStatus, StreamError> {
    let mut validator = StreamValidator::new();
    for line in split_lines(data) {
        validator.push(line)?;
    }
    Ok(validator.status())
}

#[cfg(test)]
mod tests;
