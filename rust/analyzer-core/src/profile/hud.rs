//! HUD readings for one identified crop: named bar (colorCoverage) and state (colorState)
//! detectors read together in one pass. Each reading is guarded by its own region's anchors, so
//! an occluded or absent panel is unknown rather than empty. Geometric evidence only: frame
//! identity, freshness and the meaning of a state belong to the caller.
use super::{Error, Kind, Profile, Source, Target, check, identifier};
use crate::{
    frame::{FrameDescriptor, Region},
    pixels::{Anchor, Color, Visible},
};
use serde::{Deserialize, Serialize};
use std::collections::HashSet;

/// Most states per colorState detector.
pub const MAX_STATES: usize = 8;
/// Most detectors per HUD plan.
pub const MAX_ENTRIES: usize = 32;

/// One calibrated state: the region shows it when at least `min_coverage_bp` of its pixels
/// are within `tolerance` of `rgb`.
#[derive(Clone, Debug, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct StateColor {
    pub id: String,
    pub rgb: [u8; 3],
    pub tolerance: u8,
    pub min_coverage_bp: u16,
}

pub(super) fn validate_states(states: &[StateColor], path: &str) -> Result<(), Error> {
    check(
        (1..=MAX_STATES).contains(&states.len()),
        path,
        "expected 1..8 states",
    )?;
    let mut seen = HashSet::new();
    for (i, s) in states.iter().enumerate() {
        let p = format!("{path}[{i}]");
        identifier(&s.id, &format!("{p}.id"))?;
        check(
            seen.insert(s.id.as_str()),
            &format!("{p}.id"),
            "duplicate id",
        )?;
        check(
            (1..=10000).contains(&s.min_coverage_bp),
            &format!("{p}.minCoverageBp"),
            "expected 1..10000",
        )?;
        check(
            s.rgb.iter().any(|&v| v.max(255 - v) > s.tolerance),
            &format!("{p}.tolerance"),
            "state would match every color",
        )?;
    }
    Ok(())
}

/// One reading. Unknown: anchors failed, the view was invalid or the fill was not one clean
/// prefix. Never read Unknown or an empty fill as zero health without other evidence.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum HudValue {
    Unknown,
    /// colorCoverage: fill in basis points, or None when no pixel of the fill colour is present.
    Fill(Option<u16>),
    /// colorState: index of the winning state, or None when no state reaches its minimum.
    /// Two states tied above their minimums are Unknown.
    State(Option<u8>),
}

/// `coverage_bp`: the winning (or best) state's coverage; zero for bars and unknown readings.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct HudReading {
    pub value: HudValue,
    pub coverage_bp: u16,
}

enum Probe {
    Fill {
        color: Color,
        dividers: Vec<u16>,
        reverse: bool,
    },
    States(Vec<(Color, u16)>),
}

struct Entry {
    anchors: Vec<Anchor>,
    region: Region,
    probe: Probe,
}

/// Owned plan for one crop. Never retains frame data.
pub struct HudPlan {
    size: (u32, u32),
    entries: Vec<Entry>,
}

impl Profile {
    /// Prepare the named detectors for a crop at `origin` of `size` on a client of `target`.
    /// Each must be enabled, a calibrated colorCoverage (without normal XP) or colorState, and lie
    /// with its anchors inside the crop. None when any does not: the caller's calibration and
    /// crop disagree, so nothing is read rather than a subset silently.
    pub fn prepare_hud(
        &self,
        detectors: &[&str],
        target: Target,
        origin: (i32, i32),
        size: (u32, u32),
    ) -> Option<HudPlan> {
        if self.source != Source::Live
            || target.width != self.reference.width
            || target.height != self.reference.height
            || target.ui_scale_percent != self.reference.ui_scale_percent
            || origin.0 < 0
            || origin.1 < 0
            || (origin.0 as u32).checked_add(size.0)? > target.width
            || (origin.1 as u32).checked_add(size.1)? > target.height
            || !(1..=MAX_ENTRIES).contains(&detectors.len())
        {
            return None;
        }
        let inside =
            |x: i32, y: i32| x >= 0 && y >= 0 && (x as u32) < size.0 && (y as u32) < size.1;
        let mut entries = Vec::with_capacity(detectors.len());
        for id in detectors {
            let d = self.detectors.iter().find(|d| d.id == *id && d.enabled)?;
            let field = self.regions.iter().find(|f| f.id == d.region)?;
            let anchors = field
                .anchors
                .iter()
                .map(|aid| {
                    let a = self.anchors.iter().find(|a| a.id == *aid)?;
                    let anchor = Anchor {
                        x: a.x - origin.0,
                        y: a.y - origin.1,
                        expected: Color {
                            rgb: a.rgb,
                            tolerance: a.tolerance,
                        },
                    };
                    inside(anchor.x, anchor.y).then_some(anchor)
                })
                .collect::<Option<Vec<_>>>()?;
            let mut region = field.rect();
            region.x -= origin.0;
            region.y -= origin.1;
            if !inside(region.x, region.y)
                || !inside(region.x + region.width - 1, region.y + region.height - 1)
            {
                return None;
            }
            let probe = match (&d.kind, &d.fill, &d.states) {
                (Kind::ColorCoverage, Some(fill), _) if fill.normal_xp.is_none() => Probe::Fill {
                    color: Color {
                        rgb: fill.rgb,
                        tolerance: fill.tolerance,
                    },
                    dividers: fill.divider_columns.clone(),
                    reverse: fill.direction == super::FillDirection::RightToLeft,
                },
                (Kind::ColorState, _, Some(states)) => Probe::States(
                    states
                        .iter()
                        .map(|s| {
                            (
                                Color {
                                    rgb: s.rgb,
                                    tolerance: s.tolerance,
                                },
                                s.min_coverage_bp,
                            )
                        })
                        .collect(),
                ),
                _ => return None,
            };
            entries.push(Entry {
                anchors,
                region,
                probe,
            });
        }
        Some(HudPlan { size, entries })
    }
}

impl HudPlan {
    pub fn len(&self) -> usize {
        self.entries.len()
    }
    pub fn is_empty(&self) -> bool {
        self.entries.is_empty()
    }

    /// One reading per prepared detector, in preparation order. None for a frame of another size.
    pub fn sample(&self, frame: FrameDescriptor, pixels: &[u8]) -> Option<Vec<HudReading>> {
        if self.size != (frame.width, frame.height) {
            return None;
        }
        let unknown = HudReading {
            value: HudValue::Unknown,
            coverage_bp: 0,
        };
        Some(
            self.entries
                .iter()
                .map(|e| {
                    let Ok(visible) = Visible::check(frame, pixels, &e.anchors) else {
                        return unknown;
                    };
                    match &e.probe {
                        Probe::Fill {
                            color,
                            dividers,
                            reverse,
                        } => match visible.fill_end_bp(e.region, *color, dividers, *reverse) {
                            Ok(bp) => HudReading {
                                value: HudValue::Fill(bp),
                                coverage_bp: 0,
                            },
                            Err(_) => unknown,
                        },
                        Probe::States(states) => {
                            let mut best: Option<(u16, usize)> = None;
                            let mut top = 0u16;
                            let mut tied = false;
                            for (i, (color, min)) in states.iter().enumerate() {
                                let Ok(c) = visible.coverage(e.region, *color, None) else {
                                    return unknown;
                                };
                                let bp = c.basis_points();
                                top = top.max(bp);
                                if bp < *min {
                                    continue;
                                }
                                match best {
                                    Some((b, _)) if bp < b => {}
                                    Some((b, _)) if bp == b => tied = true,
                                    _ => {
                                        best = Some((bp, i));
                                        tied = false;
                                    }
                                }
                            }
                            match best {
                                _ if tied => unknown,
                                Some((bp, i)) => HudReading {
                                    value: HudValue::State(Some(i as u8)),
                                    coverage_bp: bp,
                                },
                                None => HudReading {
                                    value: HudValue::State(None),
                                    coverage_bp: top,
                                },
                            }
                        }
                    }
                })
                .collect(),
        )
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::frame::PIXEL_FORMAT_BGRA8;
    use serde_json::{Value, json};

    const TARGET: Target = Target {
        width: 64,
        height: 32,
        ui_scale_percent: 100,
    };
    const RED: [u8; 3] = [220, 30, 20];
    const GOLD: [u8; 3] = [215, 175, 120];
    const GREEN: [u8; 3] = [60, 150, 35];
    const FRAME: [u8; 3] = [164, 135, 97];

    /// A unit frame: anchor pixel at (2, 2), a 4x2 ring patch at (4, 4), a bar row at y=10 x=4..24.
    fn profile() -> Value {
        json!({
            "schemaVersion": 2, "id": "hud-test", "source": "live",
            "reference": {"width": 64, "height": 32, "uiScalePercent": 100},
            "scaling": "fixed", "pollIntervalMs": 500,
            "anchors": [{"id": "unit.border", "x": 2, "y": 2, "rgb": FRAME, "tolerance": 20}],
            "regions": [
                {"id": "unit.ring", "x": 4, "y": 4, "width": 4, "height": 2, "anchors": ["unit.border"]},
                {"id": "unit.health", "x": 4, "y": 10, "width": 20, "height": 1, "anchors": ["unit.border"]}
            ],
            "detectors": [
                {"id": "unit.combat", "kind": "colorState", "region": "unit.ring", "unit": "count",
                 "enabled": true, "confidenceFloorBp": 0, "staleAfterMs": 1500, "threshold": 1, "hysteresis": 1,
                 "states": [
                    {"id": "combat", "rgb": RED, "tolerance": 40, "minCoverageBp": 5000},
                    {"id": "idle", "rgb": GOLD, "tolerance": 40, "minCoverageBp": 5000}
                 ]},
                {"id": "unit.health", "kind": "colorCoverage", "region": "unit.health", "unit": "basisPoints",
                 "enabled": true, "confidenceFloorBp": 0, "staleAfterMs": 1500, "threshold": 1, "hysteresis": 1,
                 "fill": {"rgb": GREEN, "tolerance": 40, "direction": "leftToRight", "dividerColumns": []}}
            ]
        })
    }
    fn parse(v: &Value) -> Result<Profile, Error> {
        Profile::parse(v.to_string().as_bytes())
    }

    struct Canvas {
        w: u32,
        h: u32,
        px: Vec<u8>,
    }
    impl Canvas {
        fn new(w: u32, h: u32) -> Self {
            Self {
                w,
                h,
                px: [30, 90, 40, 255].repeat((w * h) as usize),
            }
        }
        fn paint(&mut self, x: u32, y: u32, w: u32, h: u32, rgb: [u8; 3]) {
            for yy in y..y + h {
                for xx in x..x + w {
                    let i = ((yy * self.w + xx) * 4) as usize;
                    self.px[i..i + 4].copy_from_slice(&[rgb[2], rgb[1], rgb[0], 255]);
                }
            }
        }
        fn frame(&self) -> FrameDescriptor {
            FrameDescriptor {
                frame_id: 1,
                monotonic_ns: 1,
                width: self.w,
                height: self.h,
                stride_bytes: self.w * 4,
                format: PIXEL_FORMAT_BGRA8,
            }
        }
    }

    fn unit(ring: [u8; 3], fill: u32) -> Canvas {
        let mut c = Canvas::new(64, 32);
        c.paint(2, 2, 1, 1, FRAME);
        c.paint(4, 4, 4, 2, ring);
        c.paint(4, 10, 20, 1, [37, 29, 19]);
        c.paint(4, 10, fill, 1, GREEN);
        c
    }

    fn read(p: &Profile, c: &Canvas, origin: (i32, i32)) -> Vec<HudValue> {
        let plan = p
            .prepare_hud(&["unit.combat", "unit.health"], TARGET, origin, (c.w, c.h))
            .unwrap();
        plan.sample(c.frame(), &c.px)
            .unwrap()
            .iter()
            .map(|r| r.value)
            .collect()
    }

    #[test]
    fn states_and_fill_are_read_together() {
        let p = parse(&profile()).unwrap();
        assert_eq!(
            read(&p, &unit(RED, 15), (0, 0)),
            [HudValue::State(Some(0)), HudValue::Fill(Some(7500))]
        );
        assert_eq!(
            read(&p, &unit(GOLD, 20), (0, 0)),
            [HudValue::State(Some(1)), HudValue::Fill(Some(10000))]
        );
        // Neither colour: no state, not unknown. Empty bar: no fill, not zero.
        assert_eq!(
            read(&p, &unit([0, 0, 255], 0), (0, 0)),
            [HudValue::State(None), HudValue::Fill(None)]
        );
    }

    #[test]
    fn a_hidden_anchor_makes_every_guarded_reading_unknown() {
        let p = parse(&profile()).unwrap();
        let mut c = unit(RED, 10);
        c.paint(2, 2, 1, 1, [0, 0, 0]);
        assert_eq!(read(&p, &c, (0, 0)), [HudValue::Unknown, HudValue::Unknown]);
    }

    #[test]
    fn a_broken_fill_is_unknown() {
        let p = parse(&profile()).unwrap();
        let mut c = unit(GOLD, 10);
        c.paint(18, 10, 2, 1, GREEN);
        assert_eq!(read(&p, &c, (0, 0))[1], HudValue::Unknown);
    }

    #[test]
    fn tied_states_are_unknown() {
        let mut v = profile();
        v["detectors"][0]["states"][1]["rgb"] = json!(RED);
        let p = parse(&v).unwrap();
        assert_eq!(read(&p, &unit(RED, 5), (0, 0))[0], HudValue::Unknown);
    }

    #[test]
    fn crop_origin_offsets_every_coordinate() {
        let p = parse(&profile()).unwrap();
        // A crop smaller than the client keeps client coordinates; one that cuts off an anchor is refused.
        let mut c = Canvas::new(40, 20);
        c.paint(2, 2, 1, 1, FRAME);
        c.paint(4, 4, 4, 2, RED);
        c.paint(4, 10, 20, 1, [37, 29, 19]);
        c.paint(4, 10, 5, 1, GREEN);
        let plan = p
            .prepare_hud(&["unit.combat", "unit.health"], TARGET, (0, 0), (40, 20))
            .unwrap();
        assert_eq!(plan.len(), 2);
        let shifted = p.prepare_hud(&["unit.combat"], TARGET, (10, 5), (40, 20));
        assert!(
            shifted.is_none(),
            "anchor (2, 2) is outside a crop at (10, 5)"
        );
        let r = plan.sample(c.frame(), &c.px).unwrap();
        assert_eq!(r[0].value, HudValue::State(Some(0)));
        assert_eq!(r[0].coverage_bp, 10000);
        assert_eq!(r[1].value, HudValue::Fill(Some(2500)));
    }

    #[test]
    fn plans_refuse_unusable_requests() {
        let p = parse(&profile()).unwrap();
        let size = (64, 32);
        assert!(
            p.prepare_hud(&["unit.nope"], TARGET, (0, 0), size)
                .is_none()
        );
        assert!(p.prepare_hud(&[], TARGET, (0, 0), size).is_none());
        let wide = Target {
            width: 128,
            ..TARGET
        };
        assert!(
            p.prepare_hud(&["unit.combat"], wide, (0, 0), size)
                .is_none()
        );
        let mut v = profile();
        v["detectors"][0]["enabled"] = json!(false);
        let off = parse(&v).unwrap();
        assert!(
            off.prepare_hud(&["unit.combat"], TARGET, (0, 0), size)
                .is_none()
        );
        let plan = p
            .prepare_hud(&["unit.combat"], TARGET, (0, 0), size)
            .unwrap();
        let small = Canvas::new(32, 32);
        assert!(plan.sample(small.frame(), &small.px).is_none());
    }

    #[test]
    fn state_calibration_is_validated() {
        let err = |f: &dyn Fn(&mut Value)| {
            let mut v = profile();
            f(&mut v);
            parse(&v).unwrap_err().path
        };
        assert_eq!(
            err(&|v| v["detectors"][0]["states"] = json!([])),
            "detectors[0].states"
        );
        assert_eq!(
            err(&|v| v["detectors"][0]["states"][1]["id"] = json!("combat")),
            "detectors[0].states[1].id"
        );
        assert_eq!(
            err(&|v| v["detectors"][0]["states"][0]["minCoverageBp"] = json!(0)),
            "detectors[0].states[0].minCoverageBp"
        );
        assert_eq!(
            err(&|v| v["detectors"][0]["states"][0]["tolerance"] = json!(255)),
            "detectors[0].states[0].tolerance"
        );
        assert_eq!(
            err(&|v| v["detectors"][0]["unit"] = json!("boolean")),
            "detectors[0].unit"
        );
        assert_eq!(
            err(&|v| {
                v["detectors"][0].as_object_mut().unwrap().remove("states");
            }),
            "detectors[0].states"
        );
        assert_eq!(
            err(&|v| v["detectors"][1]["states"] = v["detectors"][0]["states"].clone()),
            "detectors[1].states"
        );
        // A disabled, uncalibrated colorState is a valid placeholder.
        let mut v = profile();
        v["detectors"][0]["enabled"] = json!(false);
        v["detectors"][0].as_object_mut().unwrap().remove("states");
        parse(&v).unwrap();
    }
}
