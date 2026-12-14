//! Map a validated profile from its calibrated reference onto a target client size and UI scale.
//!
//! Pure integer arithmetic: each element keeps its offset from one of nine attachment points of
//! the client rectangle, scaled by an exact ratio. Every edge is rounded once (half up), so equal
//! inputs give equal outputs and the reference target maps onto itself exactly.
use super::{Attach, Error, Profile, Scaling, check};
use crate::frame::{MAX_FRAME_DIMENSION, Region};
use serde::{Deserialize, Serialize};

/// Physical client size and the user's UI scale setting the layout is resolved for.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Target {
    pub width: u32,
    pub height: u32,
    pub ui_scale_percent: u32,
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct PlacedAnchor {
    pub id: String,
    pub x: i32,
    pub y: i32,
    pub rgb: [u8; 3],
    pub tolerance: u8,
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct PlacedRegion {
    pub id: String,
    pub rect: Region,
    /// Indices into `Layout::anchors`, in profile order.
    pub anchors: Vec<usize>,
}

/// Client-pixel geometry for one target. `scale_num / scale_den` is the exact element scale;
/// `exact` is true only when the target equals the calibrated reference.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Layout {
    pub target: Target,
    pub exact: bool,
    pub scale_num: u64,
    pub scale_den: u64,
    pub anchors: Vec<PlacedAnchor>,
    pub regions: Vec<PlacedRegion>,
}

#[derive(Clone, Copy)]
enum Edge {
    Start,
    Center,
    End,
}
fn edges(a: Attach) -> (Edge, Edge) {
    use Edge::{Center as Mid, End, Start};
    match a {
        Attach::TopLeft => (Start, Start),
        Attach::Top => (Mid, Start),
        Attach::TopRight => (End, Start),
        Attach::Left => (Start, Mid),
        Attach::Center => (Mid, Mid),
        Attach::Right => (End, Mid),
        Attach::BottomLeft => (Start, End),
        Attach::Bottom => (Mid, End),
        Attach::BottomRight => (End, End),
    }
}

/// One axis: reference size, target size and the exact scale.
struct Axis {
    reference: i64,
    target: i64,
    num: i64,
    den: i64,
}
impl Axis {
    fn point2(size: i64, e: Edge) -> i64 {
        match e {
            Edge::Start => 0,
            Edge::Center => size,
            Edge::End => 2 * size,
        }
    }
    /// Maps a coordinate given in half pixels; returns the target position times 2*den.
    fn numerator(&self, half_units: i64, e: Edge) -> i64 {
        Self::point2(self.target, e) * self.den
            + (half_units - Self::point2(self.reference, e)) * self.num
    }
    /// A pixel edge, rounded half up.
    fn edge(&self, value: i64, e: Edge) -> i64 {
        (self.numerator(2 * value, e) + self.den).div_euclid(2 * self.den)
    }
    /// The target pixel containing the mapped centre of a reference pixel.
    fn pixel(&self, value: i64, e: Edge) -> i64 {
        self.numerator(2 * value + 1, e).div_euclid(2 * self.den)
    }
}

impl Profile {
    /// Resolves geometry for `target`. Fails closed: a fixed profile only accepts its reference,
    /// and any element that would leave the client or collapse to zero size is an error rather
    /// than being clipped. Anchor colours and tolerances are unchanged; verify them after scaling.
    pub fn layout(&self, target: Target) -> Result<Layout, Error> {
        let r = &self.reference;
        let t = &target;
        check(
            (1..=MAX_FRAME_DIMENSION).contains(&t.width),
            "target.width",
            "invalid frame width",
        )?;
        check(
            (1..=MAX_FRAME_DIMENSION).contains(&t.height),
            "target.height",
            "invalid frame height",
        )?;
        check(
            (25..=400).contains(&t.ui_scale_percent),
            "target.uiScalePercent",
            "expected 25..400",
        )?;
        let exact =
            t.width == r.width && t.height == r.height && t.ui_scale_percent == r.ui_scale_percent;
        let (bt, br) = match self.scaling {
            Scaling::Fixed => {
                check(
                    exact,
                    "scaling",
                    "profile is fixed to its reference; calibrate this client size and UI scale",
                )?;
                (1, 1)
            }
            Scaling::UiScale => (1, 1),
            Scaling::UiScaleHeight => (t.height, r.height),
            Scaling::UiScaleFit => {
                if u64::from(t.width) * u64::from(r.height)
                    < u64::from(t.height) * u64::from(r.width)
                {
                    (t.width, r.width)
                } else {
                    (t.height, r.height)
                }
            }
        };
        let mut num = i64::from(t.ui_scale_percent) * i64::from(bt);
        let mut den = i64::from(r.ui_scale_percent) * i64::from(br);
        let g = gcd(num, den);
        num /= g;
        den /= g;
        let x = Axis {
            reference: r.width.into(),
            target: t.width.into(),
            num,
            den,
        };
        let y = Axis {
            reference: r.height.into(),
            target: t.height.into(),
            num,
            den,
        };
        let (w, h) = (i64::from(t.width), i64::from(t.height));

        let mut anchors = Vec::with_capacity(self.anchors.len());
        for (i, a) in self.anchors.iter().enumerate() {
            let (ex, ey) = edges(a.attach);
            let (px, py) = (x.pixel(a.x.into(), ex), y.pixel(a.y.into(), ey));
            check(
                (0..w).contains(&px),
                &format!("anchors[{i}].x"),
                "outside client at target",
            )?;
            check(
                (0..h).contains(&py),
                &format!("anchors[{i}].y"),
                "outside client at target",
            )?;
            anchors.push(PlacedAnchor {
                id: a.id.clone(),
                x: px as i32,
                y: py as i32,
                rgb: a.rgb,
                tolerance: a.tolerance,
            });
        }

        let mut regions = Vec::with_capacity(self.regions.len());
        for (i, f) in self.regions.iter().enumerate() {
            let path = format!("regions[{i}]");
            let (ex, ey) = edges(f.attach);
            let left = x.edge(f.x.into(), ex);
            let right = x.edge(i64::from(f.x) + i64::from(f.width), ex);
            let top = y.edge(f.y.into(), ey);
            let bottom = y.edge(i64::from(f.y) + i64::from(f.height), ey);
            check(left < right, &format!("{path}.width"), "empty at target")?;
            check(top < bottom, &format!("{path}.height"), "empty at target")?;
            check(
                left >= 0 && right <= w,
                &format!("{path}.x"),
                "outside client at target",
            )?;
            check(
                top >= 0 && bottom <= h,
                &format!("{path}.y"),
                "outside client at target",
            )?;
            let refs = f
                .anchors
                .iter()
                .map(|id| self.anchors.iter().position(|a| &a.id == id))
                .collect::<Option<Vec<_>>>();
            let refs = refs.ok_or_else(|| {
                super::error(&format!("{path}.anchors"), "unknown anchor; validate first")
            })?;
            regions.push(PlacedRegion {
                id: f.id.clone(),
                rect: Region {
                    x: left as i32,
                    y: top as i32,
                    width: (right - left) as i32,
                    height: (bottom - top) as i32,
                },
                anchors: refs,
            });
        }
        Ok(Layout {
            target,
            exact,
            scale_num: num as u64,
            scale_den: den as u64,
            anchors,
            regions,
        })
    }
}

fn gcd(mut a: i64, mut b: i64) -> i64 {
    while b != 0 {
        (a, b) = (b, a % b);
    }
    a.max(1)
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    const FIXTURE: &str = include_str!(concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../tests/fixtures/profile_layout.tsv"
    ));

    fn profile(scaling: &str, attach: &str, reference: [u32; 3], element: &[&str]) -> Profile {
        let n = |s: &str| s.parse::<i64>().unwrap();
        let (anchor, region) = if element[0] == "anchor" {
            (
                json!({"id": "a", "x": n(element[1]), "y": n(element[2]), "attach": attach,
                       "rgb": [0, 0, 0], "tolerance": 4}),
                json!({"id": "r", "x": 0, "y": 0, "width": 4, "height": 4, "anchors": ["a"]}),
            )
        } else {
            (
                json!({"id": "a", "x": 0, "y": 0, "rgb": [0, 0, 0], "tolerance": 4}),
                json!({"id": "r", "x": n(element[1]), "y": n(element[2]), "width": n(element[3]),
                       "height": n(element[4]), "attach": attach, "anchors": ["a"]}),
            )
        };
        let doc = json!({
            "schemaVersion": 2, "id": "fixture", "source": "replay", "scaling": scaling,
            "reference": {"width": reference[0], "height": reference[1], "uiScalePercent": reference[2]},
            "pollIntervalMs": 500, "anchors": [anchor], "regions": [region],
            "detectors": [{"id": "d", "kind": "ocrNumber", "region": "r", "unit": "count",
                           "enabled": false, "confidenceFloorBp": 0, "staleAfterMs": 500,
                           "threshold": 1, "hysteresis": 1}]
        });
        Profile::parse(doc.to_string().as_bytes()).unwrap()
    }

    #[test]
    fn matches_shared_fixture() {
        let mut cases = 0;
        for line in FIXTURE.lines() {
            if line.starts_with('#') || line.trim().is_empty() {
                continue;
            }
            let c: Vec<&str> = line.split('\t').collect();
            assert_eq!(c.len(), 7, "{line}");
            let nums = |s: &str| -> Vec<u32> {
                s.split_whitespace().map(|v| v.parse().unwrap()).collect()
            };
            let reference = nums(c[3]);
            let element: Vec<&str> = c[4].split_whitespace().collect();
            let t = nums(c[5]);
            let p = profile(
                c[1],
                c[2],
                [reference[0], reference[1], reference[2]],
                &element,
            );
            let target = Target {
                width: t[0],
                height: t[1],
                ui_scale_percent: t[2],
            };
            let got = p.layout(target);
            let got = match (&got, element[0]) {
                (Err(e), _) => format!("error {}", e.path),
                (Ok(l), "anchor") => format!("{} {}", l.anchors[0].x, l.anchors[0].y),
                (Ok(l), _) => {
                    let r = l.regions[0].rect;
                    format!("{} {} {} {}", r.x, r.y, r.width, r.height)
                }
            };
            assert_eq!(got, c[6], "case {}", c[0]);
            if let Ok(l) = p.layout(target) {
                assert_eq!(Ok(l), p.layout(target), "deterministic {}", c[0]);
            }
            cases += 1;
        }
        assert!(cases >= 20, "fixture has {cases} cases");
    }

    #[test]
    fn reference_maps_onto_itself_for_every_mode_and_attachment() {
        for scaling in ["fixed", "uiScale", "uiScaleHeight", "uiScaleFit"] {
            for attach in [
                "topLeft",
                "top",
                "topRight",
                "left",
                "center",
                "right",
                "bottomLeft",
                "bottom",
                "bottomRight",
            ] {
                for element in [
                    vec!["region", "0", "0", "1919", "1079"],
                    vec!["region", "1", "1079", "1919", "1"],
                    vec!["anchor", "1919", "0"],
                    vec!["anchor", "0", "1079"],
                ] {
                    let p = profile(scaling, attach, [1920, 1080, 100], &element);
                    let l = p
                        .layout(Target {
                            width: 1920,
                            height: 1080,
                            ui_scale_percent: 100,
                        })
                        .unwrap();
                    assert!(l.exact && l.scale_num == 1 && l.scale_den == 1);
                    assert_eq!(l.regions[0].rect, p.regions[0].rect());
                    assert_eq!(
                        (l.anchors[0].x, l.anchors[0].y),
                        (p.anchors[0].x, p.anchors[0].y)
                    );
                }
            }
        }
    }

    #[test]
    fn invalid_targets_are_rejected_before_mapping() {
        let p = profile(
            "uiScale",
            "topLeft",
            [1920, 1080, 100],
            &["region", "0", "0", "4", "4"],
        );
        for (t, path) in [
            ((0, 1080, 100), "target.width"),
            ((1920, 16385, 100), "target.height"),
            ((1920, 1080, 24), "target.uiScalePercent"),
        ] {
            let err = p
                .layout(Target {
                    width: t.0,
                    height: t.1,
                    ui_scale_percent: t.2,
                })
                .unwrap_err();
            assert_eq!(err.path, path);
        }
    }
}
