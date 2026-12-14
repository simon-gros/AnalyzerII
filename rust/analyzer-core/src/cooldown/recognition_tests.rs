use super::*;
use crate::{
    frame::PIXEL_FORMAT_BGRA8,
    ocr::region::{Fragment, NumberFormat},
    pixels::Color,
};
const fn cell(x: i32) -> Region {
    Region {
        x,
        y: 0,
        width: 1,
        height: 1,
    }
}
const fn color(v: u8) -> Color {
    Color {
        rgb: [v, 0, 0],
        tolerance: 0,
    }
}
const ANCHORS: [Anchor; 1] = [Anchor {
    x: 0,
    y: 0,
    expected: color(0),
}];
macro_rules! patterns {
    ($($label:expr=>$v:literal),*)=>{&[$(($label,Template{width:1,height:1,cells:&[Some(color($v))]})),*]};
}
const LOCAL: &[(State, Template)] =
    patterns![State::Ready=>1,State::Cooldown=>2,State::Active=>3,State::Unavailable=>4];
const BINARY: &[(bool, Template)] = patterns![false=>1,true=>2];
const CAST: &[(Cast, Template)] = patterns![Cast::Idle=>1,Cast::Casting=>2,Cast::Channeling=>3];
fn panel<T>(x: i32, patterns: &'static [(T, Template<'static>)]) -> Panel<'static, T> {
    Panel {
        region: cell(x),
        patterns,
        anchors: &ANCHORS,
        absent_max_bp: 100,
        present_min_bp: 9500,
    }
}
fn layout() -> Layout<'static> {
    Layout {
        local: panel(1, LOCAL),
        shared: panel(2, BINARY),
        resources: panel(3, BINARY),
        cast: panel(4, CAST),
        overlay: Some(cell(5)),
    }
}
fn recognizer() -> Recognizer<'static> {
    Recognizer::new("test.slot", 9000, 1500, layout()).unwrap()
}
fn frame(id: u64, ms: u64) -> FrameDescriptor {
    FrameDescriptor {
        frame_id: id,
        monotonic_ns: ms * NS_PER_MS,
        width: 6,
        height: 1,
        stride_bytes: 28,
        format: PIXEL_FORMAT_BGRA8,
    }
}
fn pixels(values: [u8; 4]) -> [u8; 28] {
    let mut buf = [0; 28];
    for (i, v) in values.into_iter().enumerate() {
        buf[6 + i * 4] = v;
    }
    buf
}
fn analysis(f: FrameDescriptor, s: &str) -> Analysis {
    Analysis {
        region: cell(5),
        frame_id: f.frame_id,
        monotonic_ns: f.monotonic_ns,
        provider: "fixture",
        language: "mul".into(),
        rows: if s.is_empty() {
            vec![]
        } else {
            vec![vec![Fragment {
                number: NumberFormat::default().parse(s),
                confidence: Some(0.95),
                bounds: None,
                text: None,
            }]]
        },
    }
}
const READY: [u8; 4] = [1, 1, 2, 1];
const TIMER: [u8; 4] = [2, 1, 2, 1];
fn push<'r>(
    r: &'r mut Recognizer<'_>,
    id: u64,
    ms: u64,
    icons: [u8; 4],
    text: &str,
) -> Reading<'r> {
    let f = frame(id, ms);
    r.observe(&f, &pixels(icons), Some(&analysis(f, text)))
        .unwrap();
    r.snapshot(f.monotonic_ns).unwrap()
}
#[test]
fn shared_resource_and_cast_blocks_do_not_relabel_local_state() {
    for (icons, shared, resources, cast) in [
        (READY, false, true, Cast::Idle),
        ([1, 2, 2, 1], true, true, Cast::Idle),
        ([1, 1, 1, 1], false, false, Cast::Idle),
        ([1, 1, 2, 2], false, true, Cast::Casting),
        ([1, 1, 2, 3], false, true, Cast::Channeling),
    ] {
        let mut r = recognizer();
        assert!(!push(&mut r, 1, 0, icons, "").ready_now());
        let s = push(&mut r, 2, 100, icons, "");
        assert_eq!(s.local.current, State::Ready);
        assert_eq!(
            s.context,
            Context {
                shared_cooldown: Some(shared),
                resources_available: Some(resources),
                cast: Some(cast)
            }
        );
        assert_eq!(s.ready_now(), icons == READY);
    }
}
#[test]
fn numeric_overlay_tracks_decimal_seconds_and_resets() {
    let mut r = recognizer();
    push(&mut r, 1, 0, TIMER, "2.5");
    let s = push(&mut r, 2, 100, TIMER, "2.4");
    assert_eq!(
        (s.local.current, s.local.estimated_remaining_ms),
        (State::Cooldown, Some(2400))
    );
    assert_eq!(s.local.last.unwrap().observed.confidence_bp, Some(9500));
    assert_eq!(
        push(&mut r, 3, 200, TIMER, "8").local.current,
        State::Unknown
    );
    let reset = push(&mut r, 4, 300, TIMER, "8");
    assert_eq!(reset.local.last.unwrap().observed.remaining_ms, Some(8000));
    assert_eq!(reset.local.estimated_remaining_ms, Some(7900));
    assert_eq!(
        push(&mut r, 5, 400, TIMER, "1").local.current,
        State::Unknown
    );
    assert_eq!(
        push(&mut r, 6, 500, TIMER, "1").local.current,
        State::Cooldown
    );
    assert_eq!(
        r.snapshot(1500 * NS_PER_MS).unwrap().local.current,
        State::Unknown
    );
}
#[test]
fn dropped_duplicate_or_stale_frames_do_not_confirm() {
    let mut r = recognizer();
    push(&mut r, 1, 0, READY, "");
    assert!(matches!(
        r.observe(&frame(1, 1), &pixels(READY), None),
        Err(Error::Order(_))
    ));
    for (id, ms) in [(3, 100), (4, 100), (5, 1600)] {
        assert!(!push(&mut r, id, ms, READY, "").ready_now());
    }
    assert!(push(&mut r, 6, 1700, READY, "").ready_now());
    let stale = r.snapshot(3200 * NS_PER_MS).unwrap();
    assert_eq!(stale.context, Context::default());
    assert!(!stale.ready_now());
    assert!(!push(&mut r, 7, 3300, READY, "").ready_now());
}
#[test]
fn conflicting_or_unreadable_overlay_never_establishes_readiness() {
    for (icons, text) in [
        (READY, "3"),
        (TIMER, ""),
        (TIMER, "0"),
        (TIMER, "1.0001"),
        (TIMER, "1O"),
        (TIMER, "-1"),
        (TIMER, "4294968"),
    ] {
        let mut r = recognizer();
        push(&mut r, 1, 0, icons, text);
        assert_eq!(
            push(&mut r, 2, 100, icons, text).local.current,
            State::Unknown
        );
    }
}
#[test]
fn bad_ocr_does_not_remove_independent_global_evidence() {
    let mut r = recognizer();
    push(&mut r, 1, 0, TIMER, "3");
    for i in 2..=6 {
        let f = frame(i, i * 100);
        let mut a = analysis(f, "3");
        match i {
            2 => a.frame_id -= 1,
            3 => a.region = cell(4),
            4 => a.rows[0][0].confidence = Some(0.2),
            5 => a.rows[0][0].confidence = None,
            _ => (),
        }
        r.observe(&f, &pixels(TIMER), (i != 6).then_some(&a))
            .unwrap();
        let s = r.snapshot(f.monotonic_ns).unwrap();
        assert_eq!(s.local.current, State::Unknown);
        assert_eq!(s.context.cast, Some(Cast::Idle));
    }
}
#[test]
fn guards_and_uncertain_context_clear_readiness_immediately() {
    let mut r = recognizer();
    push(&mut r, 1, 0, READY, "");
    assert!(push(&mut r, 2, 100, READY, "").ready_now());
    let s = push(&mut r, 3, 200, [1, 0, 2, 1], "");
    assert_eq!(s.local.current, State::Ready);
    assert!(!s.ready_now());
    let f = frame(4, 300);
    let mut p = pixels(READY);
    p[2] = 255;
    r.observe(&f, &p, Some(&analysis(f, ""))).unwrap();
    let s = r.snapshot(f.monotonic_ns).unwrap();
    assert_eq!(s.local.current, State::Unknown);
    assert_eq!(s.context, Context::default());
}
#[test]
fn icon_only_mode_and_ambiguous_templates() {
    const BOTH: &[(State, Template)] = patterns![State::Ready=>1,State::Active=>1];
    for (patterns, icons, expected) in [
        (LOCAL, TIMER, State::Cooldown),
        (BOTH, READY, State::Unknown),
    ] {
        let mut l = layout();
        l.local.patterns = patterns;
        l.overlay = None;
        let mut r = Recognizer::new("icon", 0, 500, l).unwrap();
        for id in 1..=2 {
            r.observe(&frame(id, id), &pixels(icons), None).unwrap();
        }
        assert_eq!(r.snapshot(2 * NS_PER_MS).unwrap().local.current, expected);
    }
}
#[test]
fn a_frozen_digit_cannot_keep_renewing_a_countdown() {
    let mut r = recognizer();
    push(&mut r, 1, 0, TIMER, "1");
    let s = push(&mut r, 2, 900, TIMER, "1");
    assert_eq!(s.local.estimated_remaining_ms, Some(100));
    assert_eq!(
        r.snapshot(1000 * NS_PER_MS).unwrap().local.current,
        State::Unknown
    );
    for id in 3..=8 {
        assert_eq!(
            push(&mut r, id, 1000 + 100 * id, TIMER, "1").local.current,
            State::Unknown
        );
    }
    assert_eq!(
        push(&mut r, 9, 1900, TIMER, "5").local.current,
        State::Unknown
    );
    assert_eq!(
        push(&mut r, 10, 2000, TIMER, "5")
            .local
            .estimated_remaining_ms,
        Some(4900)
    );
}
