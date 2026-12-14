use super::*;

const LINES: &[u8] = include_bytes!(concat!(
    env!("CARGO_MANIFEST_DIR"),
    "/../../tests/fixtures/events/event_lines.tsv"
));
const STREAMS: &[u8] = include_bytes!(concat!(
    env!("CARGO_MANIFEST_DIR"),
    "/../../tests/fixtures/events/event_streams.txt"
));
const EXAMPLES: &[u8] = include_bytes!(concat!(
    env!("CARGO_MANIFEST_DIR"),
    "/../../tests/fixtures/events/examples.ndjson"
));

fn outcome(line: &[u8]) -> String {
    match parse_line(line) {
        Ok(Event {
            body: Body::Unsupported,
            ..
        }) => "unsupported_type".to_string(),
        Ok(_) => "ok".to_string(),
        Err(e) => e.to_string(),
    }
}

#[test]
fn matches_shared_line_cases() {
    let mut cases = 0;
    let mut failures = Vec::new();
    for line in split_lines(LINES) {
        if line.is_empty() || line.starts_with(b"#") {
            continue;
        }
        let tab = line
            .iter()
            .position(|b| *b == b'\t')
            .expect("tab separator");
        let expected = std::str::from_utf8(&line[..tab]).unwrap();
        let actual = outcome(&line[tab + 1..]);
        cases += 1;
        if actual != expected {
            failures.push(format!(
                "expected {expected}, got {actual}: {}",
                String::from_utf8_lossy(&line[tab + 1..])
            ));
        }
    }
    assert!(cases >= 100, "only {cases} line cases read");
    assert!(failures.is_empty(), "{}", failures.join("\n"));
}

#[test]
fn matches_shared_stream_cases() {
    let text = std::str::from_utf8(STREAMS).unwrap();
    let mut cases: Vec<(String, String, Vec<&str>)> = Vec::new();
    for line in text.split('\n') {
        if let Some(name) = line.strip_prefix("## stream: ") {
            cases.push((name.to_string(), String::new(), Vec::new()));
        } else if let Some(expect) = line.strip_prefix("## expect: ") {
            cases.last_mut().expect("expect after stream").1 = expect.to_string();
        } else if let Some(case) = cases.last_mut() {
            case.2.push(line);
        }
    }
    // The file ends with a newline, which adds one empty trailing element.
    if let Some(last) = cases.last_mut() {
        assert_eq!(last.2.pop(), Some(""));
    }
    assert!(cases.len() >= 20, "only {} stream cases read", cases.len());
    let mut failures = Vec::new();
    for (name, expected, lines) in &cases {
        let data: String = lines.iter().map(|l| format!("{l}\n")).collect();
        let actual = match validate_stream(data.as_bytes()) {
            Ok(status) => status.as_str().to_string(),
            Err(e) => e.to_string(),
        };
        if actual != *expected {
            failures.push(format!("{name}: expected {expected}, got {actual}"));
        }
    }
    assert!(failures.is_empty(), "{}", failures.join("\n"));
}

#[test]
fn examples_are_a_valid_session_and_round_trip() {
    assert_eq!(validate_stream(EXAMPLES), Ok(StreamStatus::Ended));
    for line in split_lines(EXAMPLES) {
        let event = parse_line(line).unwrap();
        let written = event.to_json_line().unwrap();
        assert_eq!(parse_line(written.as_bytes()).unwrap(), event, "{written}");
    }
}

#[test]
fn line_length_limit_is_exact() {
    let base = r#"{"schema_version":1,"type":"x","sequence":1,"session_id":"s","monotonic_ms":0,"pad":""}"#;
    let pad = MAX_LINE_BYTES - base.len();
    let at_limit = base.replace(r#""pad":"""#, &format!(r#""pad":"{}""#, "x".repeat(pad)));
    assert_eq!(at_limit.len(), MAX_LINE_BYTES);
    assert_eq!(outcome(at_limit.as_bytes()), "unsupported_type");
    let over = at_limit.replace(r#""pad":""#, r#""pad":"x"#);
    assert_eq!(over.len(), MAX_LINE_BYTES + 1);
    assert_eq!(outcome(over.as_bytes()), "line_too_long");
}

#[test]
fn rejects_invalid_utf8() {
    assert_eq!(
        outcome(b"{\"schema_version\":1,\"x\":\"\xff\"}"),
        "invalid_json"
    );
    assert_eq!(
        outcome(b"\xef\xbb\xbf{}"),
        "invalid_json",
        "byte order mark"
    );
}

#[test]
fn splits_crlf_and_final_newline() {
    let lines: Vec<&[u8]> = split_lines(b"a\r\nb\n\nc\r\n").collect();
    assert_eq!(lines, vec![&b"a"[..], b"b", b"", b"c"]);
    assert_eq!(split_lines(b"").count(), 0);
    assert_eq!(split_lines(b"\n").collect::<Vec<_>>(), vec![&b""[..]]);
    let crlf: Vec<u8> = EXAMPLES
        .split(|b| *b == b'\n')
        .flat_map(|l| [l, b"\r\n"].concat())
        .collect();
    assert_eq!(
        validate_stream(&crlf[..crlf.len() - 2]),
        Ok(StreamStatus::Ended)
    );
}

#[test]
fn writer_refuses_events_that_break_the_contract() {
    let mut event = parse_line(split_lines(EXAMPLES).nth(1).unwrap()).unwrap();
    let Body::Observation(o) = &mut event.body else {
        panic!("expected an observation");
    };
    o.value = Some(ObservedValue::Number(f64::NAN));
    assert_eq!(
        event.to_json_line().unwrap_err().to_string(),
        "invalid_value:value"
    );
    let Body::Observation(o) = &mut event.body else {
        unreachable!()
    };
    o.value = None;
    assert_eq!(
        event.to_json_line().unwrap_err().to_string(),
        "inconsistent:value",
        "a missing value with quality valid"
    );
}
