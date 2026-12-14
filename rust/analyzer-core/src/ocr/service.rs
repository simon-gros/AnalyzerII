//! OCR preview protocol v1 (docs/OCR.md, "Preview service"): one JSON request per line in, one
//! JSON response per line out. The caller sends only the pixels to read; recognized text goes
//! back to that caller and is never logged or stored here.
use super::{
    Provider,
    region::{Settings, analyze},
};
use crate::frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region};
use serde::Deserialize;
use serde_json::{Value, json};
use std::time::Instant;

pub const VERSION: u32 = 1;
/// Largest accepted crop, in pixels (for example 2048 x 2048).
pub const MAX_PIXELS: u64 = 1 << 22;
pub const MAX_SIDE: u32 = 4096;

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Request {
    id: u64,
    width: u32,
    height: u32,
    /// BGRA8 top-down rows without padding, as lowercase or uppercase hex.
    hex: String,
    #[serde(default = "one")]
    scale: u8,
    #[serde(default = "full")]
    levels: (u8, u8),
}
fn one() -> u8 {
    1
}
fn full() -> (u8, u8) {
    (0, 255)
}

fn decode_hex(hex: &str, expected: usize) -> Option<Vec<u8>> {
    if hex.len() != expected * 2 {
        return None;
    }
    let digit = |c: u8| match c {
        b'0'..=b'9' => Some(c - b'0'),
        b'a'..=b'f' => Some(c - b'a' + 10),
        b'A'..=b'F' => Some(c - b'A' + 10),
        _ => None,
    };
    hex.as_bytes()
        .chunks_exact(2)
        .map(|p| Some(digit(p[0])? << 4 | digit(p[1])?))
        .collect()
}

/// The first line a service writes after its provider opened.
pub fn ready_line(provider: &dyn Provider, fallback: Option<&str>) -> String {
    json!({
        "ready": true, "version": VERSION, "provider": provider.name(),
        "language": provider.language(), "fallback": fallback,
    })
    .to_string()
}

/// Handles one request line and returns one response line (no newline). Never panics on input.
pub fn handle_line(provider: &mut dyn Provider, line: &str) -> String {
    let id = serde_json::from_str::<Value>(line)
        .ok()
        .and_then(|v| v.get("id").and_then(Value::as_u64));
    let fail = |message: &str| json!({ "id": id, "ok": false, "error": message }).to_string();
    let req: Request = match serde_json::from_str(line) {
        Ok(r) => r,
        Err(e) => return fail(&format!("bad request: {e}")),
    };
    if req.width == 0
        || req.height == 0
        || req.width > MAX_SIDE
        || req.height > MAX_SIDE
        || u64::from(req.width) * u64::from(req.height) > MAX_PIXELS
    {
        return fail("crop size out of range");
    }
    let pixels_len = req.width as usize * req.height as usize * 4;
    let Some(pixels) = decode_hex(&req.hex, pixels_len) else {
        return fail("hex must hold exactly width*height*4 bytes");
    };
    let frame = FrameDescriptor {
        frame_id: req.id.max(1),
        monotonic_ns: 0,
        width: req.width,
        height: req.height,
        stride_bytes: req.width * 4,
        format: PIXEL_FORMAT_BGRA8,
    };
    let region = Region {
        x: 0,
        y: 0,
        width: req.width as i32,
        height: req.height as i32,
    };
    let settings = Settings {
        keep_text: true,
        scale: req.scale,
        levels: req.levels,
        ..Default::default()
    };
    let start = Instant::now();
    let analysis = match analyze(provider, &frame, &pixels, region, settings) {
        Ok(a) => a,
        Err(e) => return fail(&format!("recognition failed: {e:?}")),
    };
    let micros = start.elapsed().as_micros() as u64;
    let number = analysis.single_number();
    let mut confidence: Option<f32> = None;
    let mut texts = Vec::new();
    let mut fragments = Vec::new();
    for row in &analysis.rows {
        for f in row {
            if let Some(c) = f.confidence {
                confidence = Some(confidence.map_or(c, |m| m.min(c)));
            }
            if let Some(t) = &f.text {
                texts.push(t.clone());
            }
            fragments.push(json!({
                "text": f.text,
                "confidence": f.confidence,
                "bounds": f.bounds.map(|b| json!({"left": b.left, "top": b.top, "width": b.width, "height": b.height})),
            }));
        }
    }
    json!({
        "id": req.id,
        "ok": true,
        "provider": analysis.provider,
        "language": analysis.language,
        "text": texts.join(" "),
        "rows": analysis.rows.len(),
        "number": number.map(|n| json!({"coefficient": n.coefficient, "scale": n.scale})),
        "minConfidence": confidence,
        "fragments": fragments,
        "micros": micros,
    })
    .to_string()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::ocr::{Bounds, Image, Line, OcrError};

    struct Fake(
        Vec<Result<Vec<(&'static str, f32)>, OcrError>>,
        Vec<(u32, u32)>,
    );
    impl Provider for Fake {
        fn name(&self) -> &'static str {
            "fake"
        }
        fn language(&self) -> &str {
            "en-US"
        }
        fn recognize(&mut self, image: &Image<'_>) -> Result<Vec<Line>, OcrError> {
            self.1.push((image.width(), image.height()));
            let (w, h) = (image.width() as f32, image.height() as f32);
            self.0.remove(0).map(|lines| {
                lines
                    .into_iter()
                    .map(|(text, c)| Line {
                        text: text.into(),
                        confidence: Some(c),
                        bounds: Some(Bounds {
                            left: 0.0,
                            top: 0.0,
                            width: w,
                            height: h,
                        }),
                    })
                    .collect()
            })
        }
    }
    fn request(id: u64, w: u32, h: u32, extra: &str) -> String {
        format!(
            r#"{{"id":{id},"width":{w},"height":{h},"hex":"{}"{extra}}}"#,
            "7f".repeat((w * h * 4) as usize)
        )
    }
    fn parse(s: &str) -> Value {
        serde_json::from_str(s).unwrap()
    }

    #[test]
    fn reads_text_number_and_confidence() {
        let mut fake = Fake(vec![Ok(vec![("1234", 0.97)])], vec![]);
        let v = parse(&handle_line(&mut fake, &request(7, 8, 4, "")));
        assert_eq!(v["id"], 7);
        assert_eq!(v["ok"], true);
        assert_eq!(v["provider"], "fake");
        assert_eq!(v["text"], "1234");
        assert_eq!(v["number"], json!({"coefficient": 1234, "scale": 0}));
        assert!((v["minConfidence"].as_f64().unwrap() - 0.97).abs() < 1e-6);
        assert_eq!(fake.1, [(8, 4)]);
    }

    #[test]
    fn scale_is_applied_and_blank_is_not_zero() {
        let mut fake = Fake(vec![Ok(vec![])], vec![]);
        let v = parse(&handle_line(&mut fake, &request(1, 8, 4, r#","scale":3"#)));
        assert_eq!(
            (v["ok"].clone(), v["text"].clone(), v["number"].clone()),
            (json!(true), json!(""), Value::Null)
        );
        assert_eq!(fake.1, [(24, 12)]);
    }

    #[test]
    fn provider_failure_and_bad_requests_are_errors_with_id() {
        let mut fake = Fake(vec![Err(OcrError::Unavailable)], vec![]);
        let v = parse(&handle_line(&mut fake, &request(3, 2, 2, "")));
        assert_eq!((v["id"].clone(), v["ok"].clone()), (json!(3), json!(false)));
        for (line, id) in [
            ("not json".to_owned(), Value::Null),
            (
                r#"{"id":4,"width":1,"height":1,"hex":"00"}"#.to_owned(),
                json!(4),
            ),
            (
                r#"{"id":5,"width":1,"height":1,"hex":"zz000000"}"#.to_owned(),
                json!(5),
            ),
            (
                r#"{"id":6,"width":0,"height":1,"hex":""}"#.to_owned(),
                json!(6),
            ),
            (
                r#"{"id":8,"width":5000,"height":1,"hex":""}"#.to_owned(),
                json!(8),
            ),
            (request(9, 1, 1, r#","action":"click""#), json!(9)),
            (request(10, 1, 1, r#","scale":9"#), json!(10)),
        ] {
            let v = parse(&handle_line(&mut fake, &line));
            assert_eq!(
                (v["id"].clone(), v["ok"].clone()),
                (id, json!(false)),
                "{line:.60}"
            );
        }
        assert!(
            fake.0.is_empty(),
            "only the valid request reached the provider"
        );
    }

    #[test]
    fn ready_line_names_the_engine() {
        let fake = Fake(vec![], vec![]);
        let v = parse(&ready_line(&fake, Some("startup failed")));
        assert_eq!(
            (
                v["ready"].clone(),
                v["version"].clone(),
                v["provider"].clone()
            ),
            (json!(true), json!(1), json!("fake"))
        );
    }
}
