//! One horizontal reference-pixel row. Divider offsets are physical, not scaled or removed from the denominator.
use super::{Error, Field, Kind, Profile, Source, Target, check};
use crate::{
    frame::{FrameDescriptor, Region},
    pixels::{Anchor, Color, Visible},
};
use serde::{Deserialize, Serialize};

#[derive(Clone, Debug, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub enum FillDirection {
    LeftToRight,
    RightToLeft,
}

#[derive(Clone, Debug, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct BarFill {
    pub rgb: [u8; 3],
    pub tolerance: u8,
    pub direction: FillDirection,
    pub divider_columns: Vec<u16>,
    /// Opt in only when the primary color is rested XP and this one is normal XP.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub normal_xp: Option<NormalXp>,
}

#[derive(Clone, Debug, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct NormalXp {
    pub rgb: [u8; 3],
    pub tolerance: u8,
    pub row_offset: i32,
}

impl BarFill {
    pub(super) fn validate(&self, field: &Field, height: u32, path: &str) -> Result<(), Error> {
        check(
            field.height == 1 && field.width >= 2,
            path,
            "expected a horizontal track at least two pixels wide and one pixel high",
        )?;
        check(
            self.rgb.iter().any(|&v| v.max(255 - v) > self.tolerance),
            &format!("{path}.tolerance"),
            "fill would match every color",
        )?;
        if let Some(normal) = &self.normal_xp {
            check(
                field
                    .y
                    .checked_add(normal.row_offset)
                    .is_some_and(|y| (0..height as i32).contains(&y)),
                &format!("{path}.normalXp.rowOffset"),
                "outside reference",
            )?;
            let radius = u16::from(self.tolerance) + u16::from(normal.tolerance);
            check(
                self.rgb
                    .iter()
                    .zip(normal.rgb)
                    .any(|(&a, b)| u16::from(a.abs_diff(b)) > radius),
                &format!("{path}.normalXp.tolerance"),
                "rested and normal color ranges overlap",
            )?;
        }
        let mut previous = 0;
        for (i, &column) in self.divider_columns.iter().enumerate() {
            check(
                column > previous && i32::from(column) < field.width - 1,
                &format!("{path}.dividerColumns[{i}]"),
                "expected increasing interior offsets from the left",
            )?;
            previous = column;
        }
        Ok(())
    }
}

/// Owned calibration for one authorized strip. Never retains frame data.
pub struct BarPlan {
    size: (u32, u32),
    anchors: Vec<Anchor>,
    region: Region,
    fill: BarFill,
}

impl Profile {
    /// A1 geometric evidence only, not a qualified event. The caller owns authorization,
    /// frame identity, freshness and quality. Never extrapolate the mask onto a resized client.
    pub fn live_bar_bp(
        &self,
        detector: &str,
        target: Target,
        origin: (i32, i32),
        frame: FrameDescriptor,
        pixels: &[u8],
    ) -> Option<u16> {
        self.live_bar_sample(detector, target, origin, frame, pixels)
            .map(|(bp, _)| bp)
    }

    /// The second result is Some(true) for rested, Some(false) for normal, None for generic fill.
    pub fn live_bar_sample(
        &self,
        detector: &str,
        target: Target,
        origin: (i32, i32),
        frame: FrameDescriptor,
        pixels: &[u8],
    ) -> Option<(u16, Option<bool>)> {
        self.prepare_bar(detector, target, origin, (frame.width, frame.height))?
            .sample(frame, pixels)
    }

    pub fn prepare_bar(
        &self,
        detector: &str,
        target: Target,
        origin: (i32, i32),
        size: (u32, u32),
    ) -> Option<BarPlan> {
        if self.source != Source::Live
            || target.width != self.reference.width
            || target.height != self.reference.height
            || target.ui_scale_percent != self.reference.ui_scale_percent
            || origin.0 < 0
            || origin.1 < 0
            || (origin.0 as u32).checked_add(size.0)? > target.width
            || (origin.1 as u32).checked_add(size.1)? > target.height
        {
            return None;
        }
        let d = self
            .detectors
            .iter()
            .find(|d| d.id == detector && d.enabled && d.kind == Kind::ColorCoverage)?;
        let fill = d.fill.as_ref()?;
        let field = self.regions.iter().find(|f| f.id == d.region)?;
        let anchors = field
            .anchors
            .iter()
            .map(|id| {
                let a = self.anchors.iter().find(|a| a.id == *id)?;
                Some(Anchor {
                    x: a.x - origin.0,
                    y: a.y - origin.1,
                    expected: Color {
                        rgb: a.rgb,
                        tolerance: a.tolerance,
                    },
                })
            })
            .collect::<Option<Vec<_>>>()?;
        let mut region = field.rect();
        region.x -= origin.0;
        region.y -= origin.1;
        let inside =
            |x: i32, y: i32| x >= 0 && y >= 0 && (x as u32) < size.0 && (y as u32) < size.1;
        if !inside(region.x, region.y)
            || !inside(region.x.checked_add(region.width - 1)?, region.y)
            || anchors.iter().any(|a| !inside(a.x, a.y))
        {
            return None;
        }
        if let Some(normal) = &fill.normal_xp
            && !inside(region.x, region.y.checked_add(normal.row_offset)?)
        {
            return None;
        }
        Some(BarPlan {
            size,
            anchors,
            region,
            fill: fill.clone(),
        })
    }
}

impl BarPlan {
    pub fn sample(&self, frame: FrameDescriptor, pixels: &[u8]) -> Option<(u16, Option<bool>)> {
        if self.size != (frame.width, frame.height) {
            return None;
        }
        let visible = Visible::check(frame, pixels, &self.anchors).ok()?;
        let mut region = self.region;
        let fill = &self.fill;
        let measure = |row, rgb, tolerance| {
            visible
                .fill_end_bp(
                    row,
                    Color { rgb, tolerance },
                    &fill.divider_columns,
                    fill.direction == FillDirection::RightToLeft,
                )
                .ok()
        };
        let primary = measure(region, fill.rgb, fill.tolerance)?;
        let Some(normal) = &fill.normal_xp else {
            return Some((primary?, None));
        };
        region.y = region.y.checked_add(normal.row_offset)?;
        let alternate = measure(region, normal.rgb, normal.tolerance)?;
        match (primary, alternate) {
            (Some(bp), None) => Some((bp, Some(true))),
            (None, Some(bp)) => Some((bp, Some(false))),
            _ => None,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::frame::PIXEL_FORMAT_BGRA8;
    use serde_json::{Value, json};

    const TARGET: Target = Target {
        width: 1920,
        height: 1080,
        ui_scale_percent: 100,
    };
    fn config() -> Value {
        let mut v: Value =
            serde_json::from_str(include_str!("../../../../profiles/defaults/starter.json"))
                .unwrap();
        v["anchors"][0]["x"] = json!(7);
        v["anchors"][0]["y"] = json!(8);
        v["regions"][0]["width"] = json!(10);
        v["regions"][0]["height"] = json!(1);
        let d = &mut v["detectors"][0];
        d["kind"] = json!("colorCoverage");
        d["unit"] = json!("basisPoints");
        d["enabled"] = json!(true);
        d["fill"] =
            json!({"rgb":[255,0,0],"tolerance":2,"direction":"leftToRight","dividerColumns":[2]});
        v
    }
    fn read(v: &Value, row: &str, target: Target) -> Option<u16> {
        let p = Profile::parse(v.to_string().as_bytes()).unwrap();
        let bytes: Vec<u8> = row
            .bytes()
            .flat_map(|b| {
                if b == b'R' {
                    [0, 2, 253, 255]
                } else {
                    [0, 0, 0, 255]
                }
            })
            .collect();
        let frame = FrameDescriptor {
            width: row.len() as u32,
            height: 1,
            stride_bytes: bytes.len() as u32,
            format: PIXEL_FORMAT_BGRA8,
            frame_id: 1,
            monotonic_ns: 10,
        };
        p.live_bar_bp("value.number", target, (7, 8), frame, &bytes)
    }
    #[test]
    fn end_uses_physical_distance_and_direction() {
        let mut v = config();
        assert_eq!(read(&v, ".RR.RRR....", TARGET), Some(6000));
        assert_eq!(read(&v, ".RR.RRRRRRR", TARGET), Some(10000));
        v["detectors"][0]["fill"]["direction"] = json!("rightToLeft");
        assert_eq!(read(&v, "..R.RRRRRRR", TARGET), Some(9000));
        assert_eq!(read(&v, ".....RRRRRR", TARGET), Some(6000));
    }
    #[test]
    fn absence_ambiguity_and_missing_guards_are_not_zero() {
        let mut v = config();
        for row in [
            "...........",
            ".RR........",
            ".RR.R.R....",
            "RRR.RRR....",
            ".RR.RRR...",
        ] {
            assert_eq!(read(&v, row, TARGET), None, "{row}");
        }
        assert_eq!(
            read(
                &v,
                ".RR.RRR....",
                Target {
                    ui_scale_percent: 125,
                    ..TARGET
                }
            ),
            None
        );
        assert_eq!(
            read(
                &v,
                ".RR.RRR....",
                Target {
                    width: 1919,
                    ..TARGET
                }
            ),
            None
        );
        v["detectors"][0]["enabled"] = json!(false);
        assert_eq!(read(&v, ".RR.RRR....", TARGET), None);
        v["detectors"][0]["enabled"] = json!(true);
        v["source"] = json!("replay");
        assert_eq!(read(&v, ".RR.RRR....", TARGET), None);
    }
    #[test]
    fn sub_basis_point_fill_is_not_reported_as_empty() {
        let mut v = config();
        v["reference"]["width"] = json!(12000);
        v["regions"][0]["width"] = json!(10001);
        let row = format!(".R{}", ".".repeat(10000));
        assert_eq!(
            read(
                &v,
                &row,
                Target {
                    width: 12000,
                    ..TARGET
                }
            ),
            None
        );
    }

    #[test]
    fn xp_mode_switch_preserves_position_and_requires_both_rows() {
        let mut v = config();
        v["detectors"][0]["fill"]["normalXp"] =
            json!({"rgb":[120,50,150],"tolerance":3,"rowOffset":1});
        let profile = Profile::parse(v.to_string().as_bytes()).unwrap();
        let read = |rows: u32, primary: usize, normal: usize| {
            let mut pixels = [0; 88];
            for (row, n, color) in [
                (0, primary, [0, 0, 255, 255]),
                (1, normal, [150, 50, 120, 255]),
            ] {
                for x in 0..n {
                    if x != 2 {
                        let start = (row * 11 + x + 1) * 4;
                        pixels[start..start + 4].copy_from_slice(&color);
                    }
                }
            }
            let frame = FrameDescriptor {
                width: 11,
                height: rows,
                stride_bytes: 44,
                format: PIXEL_FORMAT_BGRA8,
                frame_id: 1,
                monotonic_ns: 10,
            };
            profile.live_bar_sample(
                "value.number",
                TARGET,
                (7, 8),
                frame,
                &pixels[..rows as usize * 44],
            )
        };
        assert_eq!(read(2, 6, 0), Some((6000, Some(true))));
        assert_eq!(read(2, 0, 6), Some((6000, Some(false))));
        assert_eq!(read(2, 6, 6), None);
        assert_eq!(read(2, 6, 2), None);
        assert_eq!(read(2, 0, 0), None);
        assert_eq!(read(1, 6, 0), None);
        for bad in [
            Value::Null,
            json!([[1, 2, 3], 0, 0]),
            json!({"rgb":[250,0,0],"tolerance":3,"rowOffset":0}),
            json!({"rgb":[120,50,150],"tolerance":3,"rowOffset":-9}),
        ] {
            v["detectors"][0]["fill"]["normalXp"] = bad;
            assert!(Profile::parse(v.to_string().as_bytes()).is_err());
        }
    }

    #[test]
    fn invalid_calibrations_rejected_before_use() {
        for (ptr, bad) in [
            ("/detectors/0/fill", Value::Null),
            (
                "/detectors/0/fill",
                json!([[255, 0, 0], 2, "leftToRight", []]),
            ),
            ("/detectors/0/fill/tolerance", json!(255)),
            ("/detectors/0/fill/direction", json!("guess")),
            ("/detectors/0/fill/rgb", json!([0, 256, 2])),
            ("/detectors/0/fill/dividerColumns", json!([0])),
            ("/detectors/0/fill/dividerColumns", json!([9])),
            ("/detectors/0/fill/dividerColumns", json!([2, 2])),
            ("/detectors/0/fill/dividerColumns", json!([3, 1])),
            ("/detectors/0/kind", json!("ocrNumber")),
            ("/regions/0/height", json!(2)),
        ] {
            let mut v = config();
            *v.pointer_mut(ptr).unwrap() = bad;
            assert!(Profile::parse(v.to_string().as_bytes()).is_err(), "{ptr}");
        }
        let mut v = config();
        v["detectors"][0].as_object_mut().unwrap().remove("fill");
        assert_eq!(
            Profile::parse(v.to_string().as_bytes()).unwrap_err().path,
            "detectors[0].fill"
        );
    }
}
