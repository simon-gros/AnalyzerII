use super::*;
use crate::{
    frame::PIXEL_FORMAT_BGRA8,
    ocr::region::{Fragment, NumberFormat},
};
const FRAME: FrameDescriptor = FrameDescriptor {
    width: 4,
    height: 3,
    stride_bytes: 20,
    frame_id: 42,
    monotonic_ns: 700,
    format: PIXEL_FORMAT_BGRA8,
};
const ROI: Region = Region {
    x: 1,
    y: 1,
    width: 3,
    height: 2,
};
const RED: Color = Color {
    rgb: [255, 0, 0],
    tolerance: 2,
};
const BLACK: Color = Color {
    rgb: [0; 3],
    tolerance: 0,
};
const GUARD: Anchor = Anchor {
    x: 0,
    y: 0,
    expected: BLACK,
};
fn fixture() -> [u8; 60] {
    let mut p = [0; 60];
    // .RR / ..R, with red padding and unrelated red left neighbor.
    for i in [20, 28, 32, 36, 52, 56] {
        p[i..i + 4].copy_from_slice(&[0, 2, 253, 17]);
    }
    p
}
fn visible(p: &[u8]) -> Visible<'_> {
    Visible::check(FRAME, p, &[GUARD]).unwrap()
}
#[test]
fn coverage_respects_stride_shape_and_channel_order() {
    let p = fixture();
    let v = visible(&p);
    assert_eq!(v.coverage(ROI, RED, None).unwrap().counts(), (3, 6));
    let shape = [false, true, true, false, true, true];
    assert_eq!(
        v.coverage(ROI, RED, Some(&shape)).unwrap().basis_points(),
        7500
    );
    assert_eq!(
        v.coverage(
            ROI,
            Color {
                tolerance: 1,
                ..RED
            },
            None
        )
        .unwrap()
        .counts(),
        (0, 6)
    );
    for mask in [&[true][..], &[false; 6]] {
        assert_eq!(v.coverage(ROI, RED, Some(mask)), Err(Error::InvalidMask));
    }
}
#[test]
fn overlay_blocks_observation_and_clean_frame_recovers() {
    let mut p = fixture();
    let checks = [
        GUARD,
        Anchor {
            x: 3,
            y: 2,
            expected: RED,
        },
    ];
    p[54] = 0;
    assert_eq!(
        Visible::check(FRAME, &p, &checks).err(),
        Some(Error::Occluded)
    );
    assert!(Visible::check(FRAME, &fixture(), &checks).is_ok());
    assert_eq!(
        Visible::check(FRAME, &p, &[]).err(),
        Some(Error::InvalidMask)
    );
    assert_eq!(
        Visible::check(FRAME, &p[..59], &checks).err(),
        Some(Error::InvalidView)
    );
    assert_eq!(
        visible(&p).coverage(Region { x: -1, ..ROI }, RED, None),
        Err(Error::InvalidView)
    );
}
fn icon(p: &[u8]) -> Icon {
    visible(p)
        .icon(
            ROI,
            Template {
                width: 2,
                height: 2,
                cells: &[Some(RED), Some(RED), None, Some(RED)],
            },
            3000,
            9500,
        )
        .unwrap()
}
#[test]
fn shifted_icon_partial_and_absent_are_distinct() {
    let mut p = fixture();
    assert_eq!(
        icon(&p),
        Icon {
            present: Some(true),
            score_bp: 10000,
            location: Some(Region {
                x: 2,
                y: 1,
                width: 2,
                height: 2
            })
        }
    );
    p[54] = 0;
    assert_eq!(
        icon(&p),
        Icon {
            present: None,
            score_bp: 6666,
            location: None
        }
    );
    assert_eq!(icon(&[0; 60]).present, Some(false));
    p[26] = 255;
    p[50] = 255;
    p[54] = 255;
    assert_eq!(
        icon(&p),
        Icon {
            present: Some(true),
            score_bp: 10000,
            location: None
        }
    );
}
#[test]
fn invalid_or_expensive_templates_are_rejected() {
    let p = fixture();
    let v = visible(&p);
    let template = || Template {
        width: 1,
        height: 1,
        cells: &[None],
    };
    assert_eq!(
        v.icon(ROI, template(), 20, 20),
        Err(Error::InvalidThreshold)
    );
    assert_eq!(v.icon(ROI, template(), 0, 1), Err(Error::InvalidTemplate));
    assert_eq!(
        v.icon(
            ROI,
            Template {
                width: u32::MAX,
                ..template()
            },
            0,
            1
        ),
        Err(Error::InvalidTemplate)
    );
    let frame = FrameDescriptor {
        width: 256,
        height: 256,
        stride_bytes: 1024,
        ..FRAME
    };
    let data = vec![0; 256 * 1024];
    let large = Visible::check(frame, &data, &[GUARD]).unwrap();
    assert_eq!(
        large.icon(
            Region {
                x: 0,
                y: 0,
                width: 256,
                height: 256
            },
            Template {
                width: 32,
                height: 32,
                cells: &[Some(RED); 1024]
            },
            0,
            1
        ),
        Err(Error::WorkLimit)
    );
}
fn text(value: &str) -> Analysis {
    Analysis {
        frame_id: 42,
        monotonic_ns: 700,
        region: ROI,
        provider: "fake",
        language: "en".into(),
        rows: vec![vec![Fragment {
            number: NumberFormat::default().parse(value),
            bounds: None,
            text: None,
            confidence: None,
        }]],
    }
}
#[test]
fn compare_without_rounding_or_guessing() {
    let c = visible(&fixture()).coverage(ROI, RED, None).unwrap();
    let confirm = |s| c.confirm_percent(Some(&text(s)), ROI, 25);
    assert_eq!(confirm("49.75").unwrap().coefficient, 4975);
    assert_eq!(confirm("50.250001"), Err(Error::Disagreement));
    assert_eq!(confirm("5O"), Err(Error::MissingText));
    assert_eq!(c.confirm_percent(None, ROI, 0), Err(Error::MissingText));
    assert_eq!(c.counts(), (3, 6));
    let empty = visible(&[0; 60]).coverage(ROI, RED, None).unwrap();
    assert_eq!(
        empty
            .confirm_percent(Some(&text("0")), ROI, 0)
            .unwrap()
            .coefficient,
        0
    );
    assert_eq!(
        empty.confirm_percent(Some(&text("-0.01")), ROI, 1),
        Err(Error::Disagreement)
    );
}
#[test]
fn reject_wrong_field_stale_frame_and_competing_text() {
    let c = visible(&fixture()).coverage(ROI, RED, None).unwrap();
    for mut a in [text("50"), text("50.0"), text("50.00")] {
        match a.single_number().unwrap().scale {
            0 => a.frame_id -= 1,
            1 => a.monotonic_ns -= 1,
            _ => a.region.x -= 1,
        }
        assert_eq!(
            c.confirm_percent(Some(&a), ROI, 0),
            Err(Error::MismatchedSource)
        );
    }
    let mut a = text("50");
    a.rows.extend(text("50").rows);
    assert_eq!(c.confirm_percent(Some(&a), ROI, 0), Err(Error::MissingText));
}
