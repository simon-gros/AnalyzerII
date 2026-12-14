use super::*;
use crate::frame::{PIXEL_FORMAT_BGRA8, RegionError};

const FRAME: FrameDescriptor = FrameDescriptor {
    frame_id: 21,
    monotonic_ns: 321,
    width: 4,
    height: 3,
    stride_bytes: 20,
    format: PIXEL_FORMAT_BGRA8,
};
const ROI: Region = Region {
    x: 1,
    y: 1,
    width: 2,
    height: 2,
};
struct Probe;
impl Provider for Probe {
    fn name(&self) -> &'static str {
        "probe"
    }
    fn language(&self) -> &str {
        "en-US"
    }
    fn recognize(&mut self, image: &super::super::Image<'_>) -> Result<Vec<Line>, OcrError> {
        assert_eq!((image.width(), image.height()), (4, 4));
        let rows: Vec<_> = image.rows().collect();
        assert_eq!(
            rows[0],
            &[
                0, 128, 255, 42, 0, 128, 255, 42, 255, 0, 0, 13, 255, 0, 0, 13
            ]
        );
        assert_eq!(rows[0], rows[1]);
        assert_eq!(rows[2], rows[3]);
        assert_eq!(rows[2], &[0, 0, 0, 255].repeat(4));
        Ok(vec![line("12.50", 1., 2.)])
    }
}
fn line(text: &str, left: f32, top: f32) -> Line {
    Line {
        text: text.into(),
        confidence: Some(0.9),
        bounds: Some(Bounds {
            left,
            top,
            width: 2.,
            height: 2.,
        }),
    }
}
fn input() -> [u8; 60] {
    let mut pixels = [99; 60];
    pixels[24..32].copy_from_slice(&[10, 110, 210, 42, 250, 0, 10, 13]);
    pixels[44..52].copy_from_slice(&[0, 0, 0, 255, 0, 0, 0, 255]);
    pixels
}
#[test]
fn transforms_only_crop_and_maps_bounds_back_to_client() {
    let settings = Settings {
        language: Some("en-us"),
        scale: 2,
        levels: (10, 210),
        ..Settings::default()
    };
    let r = analyze(&mut Probe, &FRAME, &input(), ROI, settings).unwrap();
    assert_eq!((r.frame_id, r.monotonic_ns, r.region), (21, 321, ROI));
    assert_eq!(
        r.single_number(),
        Some(Number {
            coefficient: 1250,
            scale: 2
        })
    );
    let item = &r.rows[0][0];
    assert_eq!(
        item.bounds,
        Some(Bounds {
            left: 1.5,
            top: 2.,
            width: 1.,
            height: 1.
        })
    );
    assert_eq!(item.confidence, Some(0.9));
    assert!(item.text.is_none());
}
#[test]
fn rejects_invalid_settings_and_bad_geometry_before_inference() {
    let check = |settings| analyze(&mut Probe, &FRAME, &input(), ROI, settings).err();
    for scale in [0, 5, 255] {
        assert_eq!(
            check(Settings {
                scale,
                ..Default::default()
            }),
            Some(OcrError::InvalidSettings)
        );
    }
    assert_eq!(
        check(Settings {
            levels: (120, 120),
            ..Default::default()
        }),
        Some(OcrError::InvalidSettings)
    );
    assert_eq!(
        check(Settings {
            language: Some("fr-FR"),
            ..Default::default()
        }),
        Some(OcrError::UnsupportedLanguage)
    );
    let settings = Settings {
        scale: 4,
        ..Default::default()
    };
    assert_eq!(
        analyze(
            &mut Probe,
            &FRAME,
            &input(),
            Region { x: 3, ..ROI },
            settings
        )
        .err(),
        Some(OcrError::Region(RegionError::OutOfBounds))
    );
    let wide = FrameDescriptor {
        width: 4097,
        height: 1,
        stride_bytes: 4097 * 4,
        ..FRAME
    };
    assert_eq!(
        analyze(
            &mut Probe,
            &wide,
            &[0; 4097 * 4],
            Region {
                x: 0,
                y: 0,
                width: 4097,
                height: 1
            },
            settings
        )
        .err(),
        Some(OcrError::ImageTooLarge)
    );
}
#[test]
fn groups_in_reading_order_without_joining_numbers() {
    let region = Region {
        x: 0,
        y: 0,
        width: 100,
        height: 100,
    };
    let r = Reading {
        frame_id: 1,
        monotonic_ns: 2,
        region,
        provider: "probe",
        language: "mul".into(),
        lines: vec![
            line("bottom", 5., 20.),
            Line {
                bounds: None,
                ..line("unplaced", 0., 0.)
            },
            line("34", 15., 1.),
            line("12", 2., 1.4),
        ],
    };
    let a = group(
        r,
        region,
        Settings {
            keep_text: true,
            ..Default::default()
        },
    );
    assert_eq!(a.rows.len(), 3);
    assert_eq!(a.rows[0].len(), 2);
    assert_eq!(a.rows[0][0].text.as_deref(), Some("12"));
    assert_eq!(a.rows[0][1].text.as_deref(), Some("34"));
    assert_eq!(a.rows[1][0].text.as_deref(), Some("bottom"));
    assert!(a.rows[2][0].bounds.is_none());
    assert_eq!(a.single_number(), None);
}
#[test]
fn decimal_formats_do_not_guess_or_round() {
    let us = NumberFormat {
        grouped: true,
        ..Default::default()
    };
    let eu = NumberFormat {
        decimal: DecimalMark::Comma,
        grouped: true,
    };
    let value = Some(Number {
        coefficient: -123450,
        scale: 2,
    });
    assert_eq!(us.parse(" -1,234.50 "), value);
    assert_eq!(eu.parse("-1.234,50"), value);
    assert_eq!(
        us.parse("+0"),
        Some(Number {
            coefficient: 0,
            scale: 0
        })
    );
    assert_eq!(
        us.parse("-9223372036854775808").unwrap().coefficient,
        i64::MIN
    );
    assert_eq!(
        us.parse("9007199254740993").unwrap().coefficient,
        9007199254740993
    );
    assert_eq!(NumberFormat::default().parse("1,234"), None);
    for invalid in [
        "",
        "-",
        "+",
        ".5",
        "1.",
        "1,23",
        "1,234,56",
        "1,,000",
        "1.23,456",
        "1.2.3",
        "1 2",
        "O0",
        "1e3",
        "-5%",
        "NaN",
        "0.0000000000000000001",
        "9223372036854775808",
    ] {
        assert_eq!(us.parse(invalid), None, "{invalid}");
    }
}
