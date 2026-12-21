//! One horizontal reference-pixel row. Divider offsets are physical, not scaled or removed from the denominator.
use super::{Error, Field, Kind, Profile, Source, Target, check};
use crate::{
    frame::FrameDescriptor,
    pixels::{Anchor, Color, Visible},
};
use serde::{Deserialize, Serialize};

#[derive(Debug, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub enum FillDirection {
    LeftToRight,
    RightToLeft,
}

#[derive(Debug, Deserialize, Serialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct BarFill {
    pub rgb: [u8; 3],
    pub tolerance: u8,
    pub direction: FillDirection,
    pub divider_columns: Vec<u16>,
}

impl BarFill {
    pub(super) fn validate(&self, field: &Field, path: &str) -> Result<(), Error> {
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
        if self.source != Source::Live
            || target.width != self.reference.width
            || target.height != self.reference.height
            || target.ui_scale_percent != self.reference.ui_scale_percent
            || origin.0 < 0
            || origin.1 < 0
            || (origin.0 as u32).checked_add(frame.width)? > target.width
            || (origin.1 as u32).checked_add(frame.height)? > target.height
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
        let visible = Visible::check(frame, pixels, &anchors).ok()?;
        let mut region = field.rect();
        region.x -= origin.0;
        region.y -= origin.1;
        visible
            .fill_end_bp(
                region,
                Color {
                    rgb: fill.rgb,
                    tolerance: fill.tolerance,
                },
                &fill.divider_columns,
                fill.direction == FillDirection::RightToLeft,
            )
            .ok()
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
