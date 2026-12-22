//! Profile v2: parse untrusted configuration before exposing any detector settings.
use crate::frame::{MAX_FRAME_DIMENSION, Region};
use serde::{Deserialize, Serialize};
use std::collections::HashSet;

mod bar;
pub use bar::{BarFill, BarPlan, FillDirection, NormalXp};
mod hud;
pub use hud::{HudPlan, HudReading, HudValue, StateColor};
mod layers;
mod layout;
pub use layers::{Document, MAX_DEPTH, Resolved, digest, resolve};
pub use layout::{Layout, PlacedAnchor, PlacedRegion, Target};

pub const VERSION: u32 = 2;
pub const MAX_BYTES: usize = 1 << 20;

/// A validation failure: `path` names the field in the (merged) profile, `source` the document
/// that last set it when known (layered resolution only).
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Error {
    pub path: String,
    pub message: String,
    pub source: Option<String>,
}
fn error(path: &str, message: &str) -> Error {
    Error {
        path: path.into(),
        message: message.into(),
        source: None,
    }
}

#[derive(Debug, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Profile {
    pub schema_version: u32,
    pub id: String,
    pub source: Source,
    pub reference: Reference,
    #[serde(default)]
    pub scaling: Scaling,
    pub poll_interval_ms: u32,
    pub anchors: Vec<Anchor>,
    pub regions: Vec<Field>,
    pub detectors: Vec<Detector>,
}
#[derive(Debug, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub enum Source {
    Replay,
    Live,
}
#[derive(Debug, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Reference {
    pub width: u32,
    pub height: u32,
    pub ui_scale_percent: u32,
}
/// How geometry follows the target client: `fixed` (default) accepts only the reference;
/// the others scale element offsets and sizes by the UI scale ratio, optionally multiplied by
/// the client height ratio or the smaller of the width and height ratios.
#[derive(Debug, Clone, Copy, Default, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub enum Scaling {
    #[default]
    Fixed,
    UiScale,
    UiScaleHeight,
    UiScaleFit,
}
/// The client-rectangle point an element keeps its scaled offset from.
#[derive(Debug, Clone, Copy, Default, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub enum Attach {
    #[default]
    TopLeft,
    Top,
    TopRight,
    Left,
    Center,
    Right,
    BottomLeft,
    Bottom,
    BottomRight,
}
#[derive(Debug, Deserialize, Serialize)]
#[serde(deny_unknown_fields)]
pub struct Anchor {
    pub id: String,
    pub x: i32,
    pub y: i32,
    #[serde(default)]
    pub attach: Attach,
    pub rgb: [u8; 3],
    pub tolerance: u8,
}
#[derive(Debug, Deserialize, Serialize)]
#[serde(deny_unknown_fields)]
pub struct Field {
    pub id: String,
    pub x: i32,
    pub y: i32,
    pub width: i32,
    pub height: i32,
    #[serde(default)]
    pub attach: Attach,
    pub anchors: Vec<String>,
}
impl Field {
    pub fn rect(&self) -> Region {
        Region {
            x: self.x,
            y: self.y,
            width: self.width,
            height: self.height,
        }
    }
}
#[derive(Debug, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub enum Kind {
    OcrNumber,
    ColorCoverage,
    IconPresence,
    /// Which of up to eight calibrated colours covers the region; the value is the state index.
    ColorState,
}
#[derive(Debug, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub enum Unit {
    Count,
    BasisPoints,
    Milliseconds,
    Boolean,
}
#[derive(Debug, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Detector {
    pub id: String,
    pub kind: Kind,
    pub region: String,
    pub unit: Unit,
    pub enabled: bool,
    pub confidence_floor_bp: u16,
    pub stale_after_ms: u32,
    pub threshold: u32,
    pub hysteresis: u32,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub fill: Option<BarFill>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub states: Option<Vec<StateColor>>,
}

fn check(ok: bool, path: &str, msg: &str) -> Result<(), Error> {
    if ok { Ok(()) } else { Err(error(path, msg)) }
}
pub(crate) fn identifier(id: &str, path: &str) -> Result<(), Error> {
    check(
        (1..=64).contains(&id.len())
            && id.as_bytes()[0].is_ascii_lowercase()
            && id
                .bytes()
                .all(|b| b.is_ascii_lowercase() || b.is_ascii_digit() || b"._-".contains(&b)),
        path,
        "expected [a-z][a-z0-9._-]{0,63}",
    )
}
fn ids<'a>(
    name: &str,
    items: impl ExactSizeIterator<Item = &'a str>,
) -> Result<HashSet<&'a str>, Error> {
    check(
        (1..=256).contains(&items.len()),
        name,
        "expected 1..256 entries",
    )?;
    let mut seen = HashSet::new();
    for (i, id) in items.enumerate() {
        let path = format!("{name}[{i}].id");
        identifier(id, &path)?;
        check(seen.insert(id), &path, "duplicate id")?;
    }
    Ok(seen)
}
impl Profile {
    pub fn parse(bytes: &[u8]) -> Result<Self, Error> {
        check(bytes.len() <= MAX_BYTES, "$", "profile exceeds 1 MiB")?;
        // Serde also accepts positional arrays for structs. Require named objects here.
        // Decode the original bytes again below so duplicate keys cannot be collapsed.
        let root: serde_json::Value =
            serde_json::from_slice(bytes).map_err(|e| error("$", &e.to_string()))?;
        check(root.is_object(), "$", "expected object")?;
        for key in ["extends", "overrides"] {
            check(
                root.get(key).is_none(),
                key,
                "layered document; resolve it with profile::resolve",
            )?;
        }
        check(
            root["schemaVersion"] == VERSION,
            "schemaVersion",
            "expected profile version 2",
        )?;
        check(
            root["reference"].is_object(),
            "reference",
            "expected object",
        )?;
        for key in ["anchors", "regions", "detectors"] {
            let entries = root[key]
                .as_array()
                .ok_or_else(|| error(key, "expected array"))?;
            check(
                (1..=256).contains(&entries.len()),
                key,
                "expected 1..256 entries",
            )?;
            for (i, item) in entries.iter().enumerate() {
                check(item.is_object(), &format!("{key}[{i}]"), "expected object")?;
            }
        }
        for (i, detector) in root["detectors"].as_array().unwrap().iter().enumerate() {
            if let Some(fill) = detector.get("fill") {
                if let Some(normal) = fill.get("normalXp") {
                    check(
                        normal.is_object(),
                        &format!("detectors[{i}].fill.normalXp"),
                        "expected object",
                    )?;
                }
                check(
                    fill.is_object(),
                    &format!("detectors[{i}].fill"),
                    "expected object",
                )?;
            }
        }
        drop(root);
        let mut de = serde_json::Deserializer::from_slice(bytes);
        let p: Self = serde_path_to_error::deserialize(&mut de)
            .map_err(|e| error(&e.path().to_string(), &e.inner().to_string()))?;
        de.end().map_err(|e| error("$", &e.to_string()))?;
        p.validate()?;
        Ok(p)
    }
    pub fn validate(&self) -> Result<(), Error> {
        check(
            self.schema_version == VERSION,
            "schemaVersion",
            "expected profile version 2",
        )?;
        identifier(&self.id, "id")?;
        let r = &self.reference;
        check(
            (1..=MAX_FRAME_DIMENSION).contains(&r.width),
            "reference.width",
            "invalid frame width",
        )?;
        check(
            (1..=MAX_FRAME_DIMENSION).contains(&r.height),
            "reference.height",
            "invalid frame height",
        )?;
        check(
            (25..=400).contains(&r.ui_scale_percent),
            "reference.uiScalePercent",
            "expected 25..400",
        )?;
        check(
            (1..=60000).contains(&self.poll_interval_ms),
            "pollIntervalMs",
            "expected 1..60000 ms",
        )?;
        let anchors = ids("anchors", self.anchors.iter().map(|a| a.id.as_str()))?;
        let fields = ids("regions", self.regions.iter().map(|a| a.id.as_str()))?;
        ids("detectors", self.detectors.iter().map(|a| a.id.as_str()))?;
        let position = |x: i32, y: i32, path: &str| {
            check(
                (0..r.width as i32).contains(&x),
                &format!("{path}.x"),
                "outside reference",
            )?;
            check(
                (0..r.height as i32).contains(&y),
                &format!("{path}.y"),
                "outside reference",
            )
        };
        for (i, a) in self.anchors.iter().enumerate() {
            position(a.x, a.y, &format!("anchors[{i}]"))?;
            check(
                a.rgb.iter().any(|&v| v.max(255 - v) > a.tolerance),
                &format!("anchors[{i}].tolerance"),
                "anchor would match every color",
            )?;
        }
        for (i, f) in self.regions.iter().enumerate() {
            let path = format!("regions[{i}]");
            position(f.x, f.y, &path)?;
            check(
                (1..=r.width as i32 - f.x).contains(&f.width),
                &format!("{path}.width"),
                "outside reference",
            )?;
            check(
                (1..=r.height as i32 - f.y).contains(&f.height),
                &format!("{path}.height"),
                "outside reference",
            )?;
            check(
                (1..=256).contains(&f.anchors.len()),
                &format!("{path}.anchors"),
                "expected 1..256 anchors",
            )?;
            let mut seen = HashSet::new();
            for (j, id) in f.anchors.iter().enumerate() {
                check(
                    anchors.contains(id.as_str()) && seen.insert(id),
                    &format!("{path}.anchors[{j}]"),
                    "unknown or repeated anchor",
                )?;
            }
        }
        for (i, d) in self.detectors.iter().enumerate() {
            let test =
                |ok, field: &str, msg: &str| check(ok, &format!("detectors[{i}].{field}"), msg);
            test(
                fields.contains(d.region.as_str()),
                "region",
                "unknown region",
            )?;
            test(
                matches!(
                    (&d.kind, &d.unit),
                    (
                        Kind::OcrNumber,
                        Unit::Count | Unit::Milliseconds | Unit::BasisPoints
                    ) | (Kind::ColorCoverage, Unit::BasisPoints)
                        | (Kind::IconPresence, Unit::Boolean)
                        | (Kind::ColorState, Unit::Count)
                ),
                "unit",
                "incompatible detector unit",
            )?;
            if let Some(fill) = &d.fill {
                test(
                    d.kind == Kind::ColorCoverage,
                    "fill",
                    "only colorCoverage accepts fill",
                )?;
                let field = self.regions.iter().find(|f| f.id == d.region).unwrap();
                fill.validate(field, r.height, &format!("detectors[{i}].fill"))?;
            } else {
                test(
                    !d.enabled || d.kind != Kind::ColorCoverage,
                    "fill",
                    "enabled colorCoverage needs calibration",
                )?;
            }
            if let Some(states) = &d.states {
                test(
                    d.kind == Kind::ColorState,
                    "states",
                    "only colorState accepts states",
                )?;
                hud::validate_states(states, &format!("detectors[{i}].states"))?;
            } else {
                test(
                    !d.enabled || d.kind != Kind::ColorState,
                    "states",
                    "enabled colorState needs calibrated states",
                )?;
            }
            test(
                d.confidence_floor_bp <= 10000,
                "confidenceFloorBp",
                "expected 0..10000",
            )?;
            test(
                (self.poll_interval_ms..=86400000).contains(&d.stale_after_ms),
                "staleAfterMs",
                "expected poll interval through one day",
            )?;
            let max = match d.unit {
                Unit::Boolean => 1,
                Unit::BasisPoints => 10000,
                _ => u32::MAX,
            };
            test(
                (1..=max).contains(&d.threshold),
                "threshold",
                "outside unit range",
            )?;
            test(
                (1..=d.threshold).contains(&d.hysteresis),
                "hysteresis",
                "expected 1 through threshold",
            )?;
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::{Value, json};
    const DEMO: &str = include_str!("../../../profiles/demo/base.json");
    fn demo() -> Value {
        serde_json::from_str(DEMO).unwrap()
    }
    fn parse(v: &Value) -> Result<Profile, Error> {
        Profile::parse(v.to_string().as_bytes())
    }
    fn reject(ptr: &str, value: Value, path: &str) {
        let mut v = demo();
        *v.pointer_mut(ptr).unwrap() = value;
        assert_eq!(parse(&v).unwrap_err().path, path);
    }
    #[test]
    fn demo_is_replay_only_and_disabled() {
        let p = Profile::parse(DEMO.as_bytes()).unwrap();
        assert_eq!(p.source, Source::Replay);
        assert!(p.detectors.iter().all(|d| !d.enabled));
        assert_eq!(p.regions[0].rect().width, 320);
    }
    #[test]
    fn fail_closed_on_version_shape_and_unknown_keys() {
        reject("/schemaVersion", json!(1), "schemaVersion");
        for (pointer, key, value, path) in [
            ("", "scaling", json!("stretch"), "scaling"),
            ("/regions/0", "attach", json!("middle"), "regions[0].attach"),
            ("", "extends", json!("demo"), "extends"),
        ] {
            let mut v = demo();
            v.pointer_mut(pointer).unwrap()[key] = value;
            assert_eq!(parse(&v).unwrap_err().path, path);
        }
        reject("/reference", json!([1920, 1080, 100]), "reference");
        reject("/anchors/0/rgb/2", json!(256), "anchors[0].rgb[2]");
        let mut v = demo();
        v["detectors"][0]["action"] = json!(true);
        assert!(parse(&v).unwrap_err().message.contains("action"));
        let duplicate = DEMO.replacen('{', "{\"id\":\"other\",", 1);
        assert!(
            Profile::parse(duplicate.as_bytes())
                .unwrap_err()
                .message
                .contains("duplicate")
        );
        assert!(Profile::parse(format!("{DEMO} {{}}").as_bytes()).is_err());
        assert!(Profile::parse(&vec![b' '; MAX_BYTES + 1]).is_err());
    }
    #[test]
    fn coordinates_and_guards_must_be_meaningful() {
        reject("/regions/0/width", json!(i32::MAX), "regions[0].width");
        reject("/regions/0/y", json!(-1), "regions[0].y");
        reject("/anchors/0/x", json!(1920), "anchors[0].x");
        reject("/anchors/0/tolerance", json!(227), "anchors[0].tolerance");
        reject("/regions/0/anchors", json!([]), "regions[0].anchors");
        let mut v = demo();
        v["regions"][0]["width"] = json!(1836);
        parse(&v).unwrap();
    }
    #[test]
    fn ids_and_references_are_unambiguous() {
        reject("/id", json!("../local"), "id");
        reject(
            "/regions/0/anchors/0",
            json!("missing"),
            "regions[0].anchors[0]",
        );
        reject(
            "/regions/0/anchors",
            json!(["panel.corner", "panel.corner"]),
            "regions[0].anchors[1]",
        );
        reject(
            "/detectors/0/region",
            json!("unknown"),
            "detectors[0].region",
        );
        for key in ["anchors", "regions", "detectors"] {
            let mut v = demo();
            let row = v[key][0].clone();
            v[key].as_array_mut().unwrap().push(row);
            assert_eq!(parse(&v).unwrap_err().path, format!("{key}[1].id"));
        }
    }
    #[test]
    fn invalid_quality_and_threshold_settings_are_not_clamped() {
        for (key, n) in [
            ("confidenceFloorBp", 10001),
            ("staleAfterMs", 499),
            ("threshold", 0),
            ("hysteresis", 101),
            ("hysteresis", 0),
        ] {
            reject(
                &format!("/detectors/0/{key}"),
                json!(n),
                &format!("detectors[0].{key}"),
            );
        }
        reject(
            "/detectors/0/enabled",
            json!("false"),
            "detectors[0].enabled",
        );
    }
    #[test]
    fn unit_contracts_are_checked_even_when_disabled() {
        for (kind, unit, max) in [
            ("colorCoverage", "basisPoints", 10000),
            ("iconPresence", "boolean", 1),
        ] {
            let mut v = demo();
            v["detectors"][0]["kind"] = json!(kind);
            assert_eq!(parse(&v).unwrap_err().path, "detectors[0].unit");
            v["detectors"][0]["unit"] = json!(unit);
            v["detectors"][0]["threshold"] = json!(max);
            v["detectors"][0]["hysteresis"] = json!(1);
            parse(&v).unwrap();
            v["detectors"][0]["threshold"] = json!(max + 1);
            assert_eq!(parse(&v).unwrap_err().path, "detectors[0].threshold");
        }
    }
}
