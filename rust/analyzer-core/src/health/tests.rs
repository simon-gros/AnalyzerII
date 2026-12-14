use super::*;
use crate::{
    frame::PIXEL_FORMAT_BGRA8,
    ocr::{Image, Line, OcrError, region::DecimalMark},
};
use crate::{frame::Region, pixels::Anchor};
use Amount::*;
const F: FrameDescriptor = FrameDescriptor {
    width: 9,
    height: 1,
    stride_bytes: 40,
    frame_id: 10,
    monotonic_ns: 100,
    format: PIXEL_FORMAT_BGRA8,
};
const fn red(v: u8) -> Color {
    Color {
        rgb: [v, 0, 0],
        tolerance: 0,
    }
}
const ANCHORS: [Anchor; 1] = [Anchor {
    x: 0,
    y: 0,
    expected: red(0),
}];
const fn field(x: i32, width: i32) -> Field<'static> {
    Field {
        region: Region {
            x,
            y: 0,
            width,
            height: 1,
        },
        anchors: &ANCHORS,
    }
}
const IDS: [Identity; 2] = [
    Identity {
        id: "unit.a",
        pattern: Template {
            width: 1,
            height: 1,
            cells: &[Some(red(1))],
        },
    },
    Identity {
        id: "unit.b",
        pattern: Template {
            width: 1,
            height: 1,
            cells: &[Some(red(2))],
        },
    },
];
fn layout() -> Layout<'static> {
    Layout {
        role: Role::Selected,
        portrait: field(1, 1),
        identities: &IDS,
        absent_max_bp: 100,
        present_min_bp: 9500,
        amounts: Some(Format::Pair(field(2, 1))),
        percent: Some(field(3, 1)),
        bar: Some(Bar {
            field: field(5, 4),
            filled: red(255),
            empty: red(0),
            mask: None,
        }),
        settings: Settings::default(),
        confidence_floor_bp: 9000,
    }
}
fn pixels() -> [u8; 40] {
    let mut p = [0; 40];
    p[6] = 1;
    p[22] = 255;
    p[26] = 255;
    p
}
struct Fake<'a> {
    lines: std::slice::Iter<'a, &'a str>,
}
fn fake<'a>(lines: &'a [&'a str]) -> Fake<'a> {
    Fake {
        lines: lines.iter(),
    }
}
impl Provider for Fake<'_> {
    fn name(&self) -> &'static str {
        "fixture"
    }
    fn language(&self) -> &str {
        "mul"
    }
    fn recognize(&mut self, img: &Image<'_>) -> Result<Vec<Line>, OcrError> {
        assert_eq!((img.width(), img.height()), (1, 1));
        let s = *self.lines.next().expect("unexpected OCR call");
        match s {
            "" => Ok(vec![]),
            "error" => Err(OcrError::Unavailable),
            _ => Ok(s
                .split('|')
                .map(|text| Line {
                    text: text.into(),
                    confidence: Some(if s == "1/2" { 0.3 } else { 0.95 }),
                    bounds: None,
                })
                .collect()),
        }
    }
}
#[test]
fn exact_and_abbreviated_values_keep_provenance() {
    for role in [Role::Ally, Role::Enemy, Role::Selected] {
        let mut l = layout();
        l.role = role;
        let e = l
            .read(F, &pixels(), &mut fake(&["625 / 1.25K", "50%"]))
            .unwrap();
        assert_eq!(
            (e.role, e.entity_id, e.frame_id, e.monotonic_ns),
            (role, "unit.a", 10, 100)
        );
        assert_eq!(e.current.unwrap().value, Exact(625));
        assert_eq!(e.maximum.unwrap().value, Abbreviated(1250));
        assert_eq!(
            e.percent.unwrap().value,
            Number {
                coefficient: 50,
                scale: 0
            }
        );
        assert_eq!(e.bar_counts, Some((2, 4)));
        assert_eq!(e.maximum.unwrap().provider, "fixture");
        assert_eq!(e.current.unwrap().confidence, Some(0.95));
    }
}
#[test]
fn swapped_or_disappearing_portrait_never_inherits_a_value() {
    let l = layout();
    let mut p = pixels();
    let a = l.read(F, &p, &mut fake(&["30/60", "50%"])).unwrap();
    p[6] = 2;
    let b = l
        .read(
            FrameDescriptor { frame_id: 11, ..F },
            &p,
            &mut fake(&["", "error"]),
        )
        .unwrap();
    assert_ne!(a.entity_id, b.entity_id);
    assert_eq!((b.current, b.maximum, b.percent), (None, None, None));
    p[6] = 0;
    assert_eq!(l.read(F, &p, &mut fake(&[])), Err(Error::IdentityUnknown));
    p[6] = 1;
    p[2] = 1;
    assert_eq!(l.read(F, &p, &mut fake(&[])), Err(Error::IdentityUnknown));
}
#[test]
fn two_identity_matches_are_not_a_choice() {
    let mut l = layout();
    l.portrait = field(1, 2);
    let mut p = pixels();
    p[10] = 2;
    assert_eq!(l.read(F, &p, &mut fake(&[])), Err(Error::IdentityUnknown));
    p[10] = 1;
    assert_eq!(l.read(F, &p, &mut fake(&[])), Err(Error::IdentityUnknown));
}
#[test]
fn disappearance_is_not_zero_and_full_percent_is_explicit() {
    let l = layout();
    let p = pixels();
    let zero = l.read(F, &p, &mut fake(&["0/50", "0%"])).unwrap();
    assert_eq!(zero.current.unwrap().value, Exact(0));
    let full = l.read(F, &p, &mut fake(&["80/80", "100%"])).unwrap();
    assert_eq!(full.maximum.unwrap().value, Exact(80));
    assert_eq!(full.percent.unwrap().value.coefficient, 100);
    for s in ["", "1/2", "O/50", "7/", "2/3/4", "10/20|0/20", "error"] {
        let e = l.read(F, &p, &mut fake(&[s, "100.1%"])).unwrap();
        assert_eq!((e.current, e.maximum, e.percent), (None, None, None));
        assert_eq!(e.bar_counts, Some((2, 4)));
    }
}
#[test]
fn explicit_decimal_policy_and_separate_fields() {
    let mut l = layout();
    l.amounts = Some(Format::Separate {
        current: field(2, 1),
        maximum: Some(field(4, 1)),
    });
    l.settings.numbers = NumberFormat {
        decimal: DecimalMark::Comma,
        grouped: true,
    };
    let e = l
        .read(F, &pixels(), &mut fake(&["1,5M", "2.000.000", "75,0 %"]))
        .unwrap();
    assert_eq!(e.current.unwrap().value, Abbreviated(1500000));
    assert_eq!(e.maximum.unwrap().value, Exact(2000000));
    assert_eq!(
        e.percent.unwrap().value,
        Number {
            coefficient: 750,
            scale: 1
        }
    );
    let e = l
        .read(F, &pixels(), &mut fake(&["error", "1B", "75"]))
        .unwrap();
    assert_eq!(e.current, None);
    assert_eq!(e.maximum.unwrap().value, Abbreviated(1000000000));
    assert_eq!(e.percent, None);
}
#[test]
fn bar_estimate_requires_classified_pixels_and_disjoint_colors() {
    let mut l = layout();
    l.amounts = None;
    l.percent = None;
    let mut p = pixels();
    p[30] = 77;
    assert_eq!(l.read(F, &p, &mut fake(&[])).unwrap().bar_counts, None);
    l.bar.as_mut().unwrap().mask = Some(&[true, true, false, true]);
    assert_eq!(
        l.read(F, &p, &mut fake(&[])).unwrap().bar_counts,
        Some((2, 3))
    );
    l.bar.as_mut().unwrap().empty = red(255);
    assert_eq!(l.read(F, &p, &mut fake(&[])).unwrap().bar_counts, None);
}
#[test]
fn obscured_field_is_skipped_before_ocr() {
    let mut l = layout();
    let guard = [Anchor {
        x: 4,
        y: 0,
        expected: red(1),
    }];
    l.amounts = Some(Format::Pair(Field {
        anchors: &guard,
        ..field(2, 1)
    }));
    let e = l.read(F, &pixels(), &mut fake(&["50%"])).unwrap();
    assert_eq!(e.current, None);
    assert!(e.percent.is_some());
}
#[test]
fn malformed_units_and_overflow_never_round_to_hp() {
    for s in [
        "-0",
        "+8",
        "0.1",
        "0.0001K",
        "2KK",
        "2x",
        "9223372036854775807B",
        "12%",
        "5O",
    ] {
        assert_eq!(amount(s, NumberFormat::default()), None, "{s}");
    }
}
#[test]
fn impossible_pairs_cannot_become_zero_health() {
    for input in ["0/0", "99/0K", "101/100"] {
        let e = layout()
            .read(F, &pixels(), &mut fake(&[input, "50%"]))
            .unwrap();
        assert_eq!((e.current, e.maximum), (None, None));
        assert!(e.percent.is_some());
    }
}

mod reconciliation {
    use super::super::reconcile::{Error as Issue, Source::*};
    use super::*;
    fn read(pair: &str, percent: &str, bar: Option<(u32, u32)>) -> Evidence<'static> {
        let mut e = layout()
            .read(F, &pixels(), &mut fake(&[pair, percent]))
            .unwrap();
        e.bar_counts = bar;
        e
    }
    #[test]
    fn locale_and_explicit_units_are_never_guessed() {
        let fmt = NumberFormat {
            decimal: DecimalMark::Comma,
            grouped: true,
        };
        for s in ["1.250 HP", "1\u{a0}250hp", "1\u{202f}250 HP"] {
            assert_eq!(amount(s, fmt), Some(Exact(1250)));
        }
        assert_eq!(amount("1,25 K HP", fmt), Some(Abbreviated(1250)));
        for s in [
            "1,25K MP",
            "1 250 HP",
            "1\u{a0}250.000 HP",
            "1\u{a0}25 HP",
            "1.25K HP",
            "80 HP HP",
            "80% HP",
        ] {
            assert_eq!(amount(s, fmt), None, "{s}");
        }
        assert_eq!(amount("1\u{a0}250 HP", NumberFormat::default()), None);
        let mut l = layout();
        l.settings.numbers = fmt;
        let e = l
            .read(
                F,
                &pixels(),
                &mut fake(&["1\u{202f}250 / 2,5K HP", "50,0 %"]),
            )
            .unwrap();
        let r = e.reconcile(0).unwrap();
        assert_eq!(r.percentage.unwrap().source, DisplayPercent);
        assert_eq!(r.evidence.current.unwrap().value, Exact(1250));
    }
    #[test]
    fn all_three_channels_must_agree_pairwise() {
        let e = read("2/4", "49%", Some((51, 100)));
        assert_eq!(
            e.reconcile(100).unwrap_err(),
            Issue::Disagreement(DisplayPercent, BarEstimate)
        );
        let r = e.reconcile(200).unwrap();
        let p = r.percentage.unwrap();
        assert_eq!((p.source, p.basis_points_floor()), (ExactPair, 5000));
        assert_eq!(r.evidence.entity_id, "unit.a");
        assert_eq!(r.evidence.frame_id, F.frame_id);
    }
    #[test]
    fn tolerance_is_inclusive_and_never_rounded_first() {
        let e = read("1/3", "33.33%", Some((1, 3)));
        assert_eq!(
            e.reconcile(0).unwrap_err(),
            Issue::Disagreement(ExactPair, DisplayPercent)
        );
        let p = e.reconcile(1).unwrap().percentage.unwrap();
        assert_eq!(p.basis_points_floor(), 3333);
        assert!(!p.at_most(3333));
        assert!(p.at_most(3334));
        assert!(read("2/4", "50.25%", None).reconcile(25).is_ok());
        for s in ["50.250001%", "49.749999%"] {
            assert!(read("2/4", s, None).reconcile(25).is_err());
        }
    }
    #[test]
    fn no_fallback_from_impossible_ranges() {
        for (pair, text) in [
            ("1/0", "50%"),
            ("9/8", "50%"),
            ("2K/1K", "50%"),
            ("2/4", "101%"),
        ] {
            assert_eq!(
                read(pair, text, Some((1, 2))).reconcile(50).unwrap_err(),
                Issue::InvalidRange
            );
        }
        for counts in [(0, 0), (5, 4)] {
            assert_eq!(
                read("2/4", "50%", Some(counts)).reconcile(0).unwrap_err(),
                Issue::InvalidRange
            );
        }
        assert_eq!(
            read("2/4", "", None).reconcile(10000).unwrap_err(),
            Issue::InvalidTolerance
        );
    }
    #[test]
    fn bar_only_and_abbreviations_remain_estimates() {
        let e = read("error", "", Some((0, 100)));
        let r = e.reconcile(0).unwrap();
        assert_eq!(r.percentage.unwrap().source, BarEstimate);
        assert!(r.evidence.current.is_none());
        let e = read("1K/2K", "", Some((2, 4)));
        let r = e.reconcile(0).unwrap();
        assert_eq!(r.percentage.unwrap().source, AbbreviatedPair);
        assert_eq!(r.evidence.current.unwrap().value, Abbreviated(1000));
        assert_eq!(read("", "", None).reconcile(0).unwrap_err(), Issue::Missing);
    }
    #[test]
    fn zero_is_never_confirmed_by_contradictory_evidence() {
        assert_eq!(
            read("0/100", "0%", Some((1, 1000)))
                .reconcile(50)
                .unwrap_err(),
            Issue::ZeroConflict(BarEstimate)
        );
        let e = read("0/80", "0%", Some((0, 4)));
        assert_eq!(
            e.reconcile(0).unwrap().evidence.current.unwrap().value,
            Exact(0)
        );
        let mut e = read("2/4", "", None);
        e.maximum = None;
        assert!(e.reconcile(0).unwrap().percentage.is_none());
        e.current = None;
        assert_eq!(e.reconcile(0).unwrap_err(), Issue::Missing);
    }
    #[test]
    fn tiny_positive_and_large_denominators_are_safe() {
        let mut e = read("2/4", "0.000000000000000005%", None);
        e.maximum.as_mut().unwrap().value = Exact(u64::MAX);
        let p = e.reconcile(1).unwrap().percentage.unwrap();
        assert_eq!(p.basis_points_floor(), 0);
        assert!(!p.at_most(0));
        e.percent.as_mut().unwrap().value.scale = u8::MAX;
        assert_eq!(e.reconcile(1).unwrap_err(), Issue::InvalidRange);
    }
}

#[test]
fn rejected_low_confidence_pair_never_controls_reconciliation() {
    let e = layout()
        .read(F, &pixels(), &mut fake(&["1/2", "50%"]))
        .unwrap();
    let r = e.reconcile(0).unwrap();
    assert_eq!(
        r.percentage.unwrap().source,
        reconcile::Source::DisplayPercent
    );
    assert!(r.evidence.current.is_none());
}
