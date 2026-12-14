use super::*;
use crate::{
    frame::{PIXEL_FORMAT_BGRA8, Region},
    ocr::{Image, Line, OcrError, region::DecimalMark},
    pixels::Color,
};
const FRAME: FrameDescriptor = FrameDescriptor {
    width: 7,
    height: 2,
    stride_bytes: 32,
    frame_id: 7,
    monotonic_ns: 95,
    format: PIXEL_FORMAT_BGRA8,
};
const fn guard(x: i32, y: i32) -> Anchor {
    Anchor {
        x,
        y,
        expected: Color {
            rgb: [0; 3],
            tolerance: 0,
        },
    }
}
const METER: [Anchor; 1] = [guard(0, 0)];
const ROWS: [[Anchor; 1]; 2] = [[guard(1, 0)], [guard(1, 1)]];
const COLUMNS: [[Anchor; 1]; 2] = [[guard(2, 0)], [guard(2, 1)]];
const ALIASES: [Alias; 3] = [
    Alias {
        label: "Alpha",
        id: "unit.a",
    },
    Alias {
        label: "Bravo",
        id: "unit.b",
    },
    Alias {
        label: "Alternate",
        id: "unit.a",
    },
];
fn slots() -> [Slot<'static>; 2] {
    [0, 1].map(|i| {
        let field = |x| Field {
            region: Region {
                x,
                y: i as i32,
                width: 1,
                height: 1,
            },
            anchors: if x == 4 { &COLUMNS[i] } else { &ROWS[i] },
        };
        Slot {
            anchors: &ROWS[i],
            label: field(3),
            raw: Some(field(4)),
            percent: Some(field(5)),
            rank: Some(field(6)),
        }
    })
}
fn layout<'a>(slots: &'a [Slot<'a>]) -> Layout<'a> {
    Layout {
        anchors: &METER,
        slots,
        aliases: &ALIASES,
        basis: Basis::Leader,
        settings: Settings::default(),
        confidence_floor_bp: 9000,
    }
}
// Per-crop tokens exercise actual region addressing, including stride padding and skipped calls.
fn image() -> [u8; 64] {
    let mut pixels = [0; 64];
    for (i, b) in [12, 16, 20, 24, 44, 48, 52, 56].into_iter().enumerate() {
        pixels[b] = i as u8;
    }
    pixels
}
struct Fake<'a>([&'a str; 8], usize);
fn fixture() -> Fake<'static> {
    Fake(
        ["Alpha", "900", "90%", "2", "Bravo", "1000", "100%", "1"],
        0,
    )
}
impl Provider for Fake<'_> {
    fn name(&self) -> &'static str {
        "synthetic"
    }
    fn language(&self) -> &str {
        "mul"
    }
    fn recognize(&mut self, img: &Image<'_>) -> Result<Vec<Line>, OcrError> {
        self.1 += 1;
        let token = img.rows().next().unwrap()[0];
        let s = self.0[token as usize];
        if s == "error" {
            return Err(OcrError::Unavailable);
        }
        Ok(s.split('|')
            .map(|text| Line {
                text: text.trim_start_matches('!').into(),
                bounds: None,
                confidence: Some(if s.starts_with('!') { 0.25 } else { 0.95 }),
            })
            .collect())
    }
}
#[test]
fn physical_order_is_not_rank_or_role() {
    let slots = slots();
    let m = layout(&slots)
        .read(FRAME, &image(), &mut fixture())
        .unwrap();
    assert_eq!((m.frame_id, m.monotonic_ns), (7, 95));
    let a = &m.rows[0];
    assert_eq!((a.position, a.rank.unwrap().value), (1, 2));
    assert_eq!(a.entity.unwrap().value, "unit.a");
    assert_eq!(a.raw.unwrap().value.coefficient, 900);
    assert_eq!(a.percent.unwrap().value.coefficient, 90);
    assert_eq!((a.role, a.relationship), (None, None));
    assert_eq!(a.raw.unwrap().provider, "synthetic");
    assert_eq!(a.entity.unwrap().confidence, Some(0.95));
    assert!(!format!("{m:?}").contains("Alpha"));
}
#[test]
fn reordered_ties_and_changed_target_do_not_inherit_identity() {
    let slots = slots();
    let l = layout(&slots);
    let mut p = image();
    let mut fake = fixture();
    let first = l.read(FRAME, &p, &mut fake).unwrap();
    p.rotate_left(32);
    fake.0[1] = "1000";
    fake.0[2] = "100%";
    fake.0[3] = "1";
    let next = l
        .read(
            FrameDescriptor {
                frame_id: 8,
                monotonic_ns: 96,
                ..FRAME
            },
            &p,
            &mut fake,
        )
        .unwrap();
    assert_eq!(first.rows[1].entity, next.rows[0].entity);
    assert_eq!(next.rows[0].rank, next.rows[1].rank);
    assert_eq!(next.rows[0].raw, next.rows[1].raw);
    fake.0[4] = "Elsewhere";
    assert!(
        l.read(FRAME, &p, &mut fake).unwrap().rows[0]
            .entity
            .is_none()
    );
}
#[test]
fn occlusion_skips_ocr_without_renumbering() {
    let slots = slots();
    let l = layout(&slots);
    let mut p = image();
    let mut fake = fixture();
    p[0] = 1;
    assert_eq!(l.read(FRAME, &p, &mut fake), Err(Error::Unavailable));
    assert_eq!(fake.1, 0);
    p[0] = 0;
    p[4] = 1;
    p[40] = 1;
    let m = l.read(FRAME, &p, &mut fake).unwrap();
    assert_eq!(fake.1, 3);
    assert_eq!(m.rows.len(), 1);
    assert_eq!(m.rows[0].position, 2);
    assert!(m.rows[0].raw.is_none());
    assert!(m.rows[0].percent.is_some());
    p[36] = 1;
    assert!(l.read(FRAME, &p, &mut fake).unwrap().rows.is_empty());
}
#[test]
fn ambiguous_associations_abstain_without_erasing_metrics() {
    let slots = slots();
    let l = layout(&slots);
    let mut fake = fixture();
    for label in ["Alpha", "Alternate"] {
        fake.0[4] = label;
        let m = l.read(FRAME, &image(), &mut fake).unwrap();
        assert!(m.rows.iter().all(|r| r.entity.is_none() && r.raw.is_some()));
    }
    for label in ["!Alpha", "Alpha|Bravo", "alpha", "error"] {
        fake.0[0] = label;
        assert!(
            l.read(FRAME, &image(), &mut fake).unwrap().rows[0]
                .entity
                .is_none()
        );
    }
}
#[test]
fn invalid_fields_are_not_zero_or_swapped() {
    let slots = slots();
    let l = layout(&slots);
    let mut fake = fixture();
    for (raw, pct, rank) in [
        ("30%", "30", "0"),
        ("-1", "101%", "1.0"),
        ("!9", "!0%", "!1"),
        ("1|2", "-1%", "+2"),
        ("error", "1K%", "4294967296"),
    ] {
        fake.0[1] = raw;
        fake.0[2] = pct;
        fake.0[3] = rank;
        let m = l.read(FRAME, &image(), &mut fake).unwrap();
        let a = &m.rows[0];
        assert!(a.raw.is_none() && a.percent.is_none() && a.rank.is_none());
        assert!(a.entity.is_some());
    }
}
#[test]
fn percent_basis_and_locale_are_explicit() {
    let mut slots = slots();
    slots[0].raw = None;
    slots[1].percent = None;
    slots[1].rank = None;
    let mut l = layout(&slots);
    l.basis = Basis::Threshold;
    l.settings.numbers = NumberFormat {
        decimal: DecimalMark::Comma,
        grouped: true,
    };
    let mut fake = fixture();
    fake.0[2] = "110,25%";
    fake.0[5] = "1.234,5";
    let m = l.read(FRAME, &image(), &mut fake).unwrap();
    assert_eq!(m.basis, Basis::Threshold);
    assert_eq!(
        m.rows[0].percent.unwrap().value,
        Number {
            coefficient: 11025,
            scale: 2
        }
    );
    assert!(m.rows[0].raw.is_none());
    assert_eq!(
        m.rows[1].raw.unwrap().value,
        Number {
            coefficient: 12345,
            scale: 1
        }
    );
    assert!(m.rows[1].percent.is_none() && m.rows[1].rank.is_none());
}
#[test]
fn true_zero_and_exact_leader_boundary() {
    let slots = slots();
    let mut fake = fixture();
    fake.0[1] = "0";
    fake.0[2] = "0%";
    fake.0[6] = "100.000000000000001%";
    let m = layout(&slots).read(FRAME, &image(), &mut fake).unwrap();
    assert_eq!(m.rows[0].raw.unwrap().value.coefficient, 0);
    assert_eq!(m.rows[0].percent.unwrap().value.coefficient, 0);
    assert!(m.rows[1].percent.is_none());
}
#[test]
fn malformed_layouts_fail_before_inference() {
    let mut fake = fixture();
    let mut s = slots();
    s.swap(0, 1);
    assert_eq!(
        layout(&s).read(FRAME, &image(), &mut fake),
        Err(Error::InvalidLayout)
    );
    s.swap(0, 1);
    s[1].rank = s[1].raw;
    assert_eq!(
        layout(&s).read(FRAME, &image(), &mut fake),
        Err(Error::InvalidLayout)
    );
    let s = slots();
    let mut l = layout(&s);
    l.aliases = &[
        Alias {
            label: "A",
            id: "a",
        },
        Alias {
            label: "A",
            id: "b",
        },
    ];
    assert_eq!(
        l.read(FRAME, &image(), &mut fake),
        Err(Error::InvalidLayout)
    );
    assert_eq!(fake.1, 0);
}

#[test]
fn never_pair_a_label_with_the_next_rows_value() {
    let mut s = slots();
    s[0].raw = s[1].raw;
    let mut fake = fixture();
    assert_eq!(
        layout(&s[..1]).read(FRAME, &image(), &mut fake),
        Err(Error::InvalidLayout)
    );
    assert_eq!(fake.1, 0);
}

mod tracking_cases;
