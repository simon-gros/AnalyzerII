use super::*;
use crate::threat::tracking::*;
use std::cmp::Ordering::*;
const TEAM: [Assignment; 2] = [
    Assignment {
        id: "unit.a",
        relationship: Relationship::SelfUnit,
        role: Some(Role::Tank),
        score_bp: 9200,
    },
    Assignment {
        id: "unit.b",
        relationship: Relationship::Party,
        role: Some(Role::Damage),
        score_bp: 9800,
    },
];
fn n(value: i64) -> Number {
    Number {
        coefficient: value,
        scale: 0,
    }
}
fn rule() -> Rule {
    Rule {
        watch: Watch::TankMargin,
        metric: Metric::Raw,
        low: n(10),
        reset: n(20),
        min_score_bp: 9000,
        stale_ns: 100,
    }
}
fn tracker() -> Tracker<'static> {
    Tracker::new(&TEAM, rule()).unwrap()
}
fn meter(t: u64, raw: &str) -> Meter<'static> {
    let mut fake = fixture();
    fake.0[1] = raw;
    static SLOTS: std::sync::LazyLock<[Slot<'static>; 2]> = std::sync::LazyLock::new(slots);
    layout(&SLOTS[..])
        .read(
            FrameDescriptor {
                frame_id: t,
                monotonic_ns: t,
                ..FRAME
            },
            &image(),
            &mut fake,
        )
        .unwrap()
}
fn tick(t: &mut Tracker<'_>, i: u64, v: &str) -> Report<'static> {
    t.update(i, Some("target"), Some(meter(i, v))).unwrap()
}
#[test]
fn assignment_is_not_rank_and_scores_are_conservative() {
    let r = tick(&mut tracker(), 1, "900");
    assert_eq!(r.tank, Some("unit.a"));
    assert_eq!(r.warning, Warning::Entered);
    assert_eq!(r.associations[0].score_bp, Some(9200));
    assert_eq!(r.associations[1].score_bp, Some(9500));
    assert_eq!(r.meter.rows[0].role, Some(Role::Tank));
    assert_eq!(r.meter.rows[1].relationship, Some(Relationship::Party));
}
#[test]
fn exact_margin_hysteresis_and_recovery() {
    let mut t = tracker();
    for (i, (v, w)) in [
        ("1010.00000000001", Warning::Clear),
        ("1010", Warning::Entered),
        ("1000", Warning::Active),
        ("1019.9999", Warning::Active),
        ("1020", Warning::Clear),
        ("1011", Warning::Clear),
        ("900", Warning::Entered),
    ]
    .into_iter()
    .enumerate()
    {
        assert_eq!(tick(&mut t, i as u64, v).warning, w);
    }
}
#[test]
fn reorder_tracks_ids_and_target_switch_resets() {
    let mut t = tracker();
    tick(&mut t, 1, "900");
    let mut m = meter(2, "901");
    m.rows.reverse();
    let r = t.update(2, Some("target"), Some(m)).unwrap();
    assert_eq!(r.associations[0].trend, Some(Equal));
    assert_eq!(r.associations[1].trend, Some(Greater));
    assert_eq!(tick(&mut t, 3, "800").associations[0].trend, Some(Less));
    let r = t.update(4, Some("other"), Some(meter(4, "1015"))).unwrap();
    assert_eq!(r.warning, Warning::Clear);
    assert!(r.associations.iter().all(|a| a.trend.is_none()));
}
#[test]
fn ambiguous_missing_or_weak_tank_never_warns() {
    for (case, mut team) in [TEAM; 4].into_iter().enumerate() {
        match case {
            0 => team[0].role = None,
            1 => team[1].role = Some(Role::Tank),
            2 => team[0].score_bp = 8999,
            _ => team[0].relationship = Relationship::Other,
        }
        let mut t = Tracker::new(&team, rule()).unwrap();
        let r = tick(&mut t, 1, "0");
        assert_eq!((r.tank, r.warning), (None, Warning::Unknown));
    }
}
#[test]
fn margin_requires_all_configured_party_values() {
    for i in 0..5 {
        let mut t = tracker();
        let mut m = meter(1, "900");
        let b = &mut m.rows[1];
        match i {
            0 => b.raw = None,
            1 => b.entity = None,
            2 => b.entity.as_mut().unwrap().confidence = Some(0.1),
            3 => b.raw.as_mut().unwrap().confidence = None,
            _ => {
                m.rows.pop();
            }
        }
        assert_eq!(
            t.update(1, Some("target"), Some(m)).unwrap().warning,
            Warning::Unknown
        );
    }
}
#[test]
fn threshold_and_leader_percent_never_substitute() {
    let mut t = Tracker::new(
        &TEAM,
        Rule {
            metric: Metric::ThresholdPercent,
            watch: Watch::TankValue,
            low: n(90),
            reset: n(110),
            ..rule()
        },
    )
    .unwrap();
    assert_eq!(tick(&mut t, 1, "0").warning, Warning::Unknown);
    let mut m = meter(2, "5000");
    m.basis = Basis::Threshold;
    m.rows.pop();
    assert_eq!(
        t.update(2, Some("target"), Some(m)).unwrap().warning,
        Warning::Entered
    );
    let mut m = meter(3, "0");
    m.basis = Basis::Unspecified;
    assert_eq!(
        t.update(3, Some("target"), Some(m)).unwrap().warning,
        Warning::Unknown
    );
}
#[test]
fn loss_staleness_and_time_regression_break_history() {
    let mut t = tracker();
    tick(&mut t, 1, "900");
    assert_eq!(t.update(2, None, None).unwrap_err(), Missing::Meter);
    assert_eq!(tick(&mut t, 3, "1015").associations[0].trend, None);
    assert_eq!(
        t.update(4, None, Some(meter(4, "0"))).unwrap_err(),
        Missing::Target
    );
    assert_eq!(
        t.update(105, Some("a"), Some(meter(5, "0"))).unwrap_err(),
        Missing::Stale
    );
    assert_eq!(
        t.update(104, Some("a"), Some(meter(6, "0"))).unwrap_err(),
        Missing::OutOfOrder
    );
    tick(&mut t, 106, "1010");
    assert_eq!(
        t.update(107, Some("a"), Some(meter(106, "0"))).unwrap_err(),
        Missing::OutOfOrder
    );
    tick(&mut t, 108, "900");
    let r = tick(&mut t, 208, "1015");
    assert_eq!(r.warning, Warning::Clear);
    assert_eq!(r.associations[0].trend, None);
}
#[test]
fn invalid_configuration_is_rejected() {
    for r in [
        Rule {
            low: n(20),
            ..rule()
        },
        Rule {
            reset: n(-1),
            ..rule()
        },
        Rule {
            min_score_bp: 0,
            ..rule()
        },
        Rule {
            stale_ns: 0,
            ..rule()
        },
        Rule {
            metric: Metric::LeaderPercent,
            reset: n(101),
            ..rule()
        },
    ] {
        assert!(matches!(Tracker::new(&TEAM, r), Err(ConfigError::Rule)));
    }
    assert!(matches!(
        Tracker::new(&[TEAM[0], TEAM[0]], rule()),
        Err(ConfigError::Roster)
    ));
}

#[test]
fn highest_party_competitor_wins_even_without_unique_leader() {
    let team = [
        TEAM[0],
        TEAM[1],
        Assignment {
            id: "unit.c",
            ..TEAM[1]
        },
    ];
    let mut t = Tracker::new(&team, rule()).unwrap();
    for (time, other, expected) in [
        (1, 1045, Warning::Entered),
        (2, 1050, Warning::Active),
        (3, 1000, Warning::Clear),
    ] {
        let mut m = meter(time, "1050");
        let b = &m.rows[1];
        let mut label = b.entity.unwrap();
        label.value = "unit.c";
        let mut raw = b.raw.unwrap();
        raw.value = n(other);
        m.rows.push(Row {
            position: 3,
            entity: Some(label),
            raw: Some(raw),
            percent: None,
            rank: None,
            relationship: None,
            role: None,
        });
        let report = t.update(time, Some("target"), Some(m)).unwrap();
        assert_eq!(report.warning, expected);
    }
}

#[test]
fn malformed_or_empty_reports_do_not_reuse_prior_values() {
    let mut t = tracker();
    tick(&mut t, 1, "0");
    let mut m = meter(2, "0");
    m.rows[1].entity = m.rows[0].entity;
    assert_eq!(
        t.update(2, Some("target"), Some(m)).unwrap_err(),
        Missing::InvalidRows
    );
    let mut m = meter(3, "0");
    m.rows.clear();
    assert_eq!(
        t.update(3, Some("target"), Some(m)).unwrap_err(),
        Missing::Meter
    );
    let r = tick(&mut t, 4, "1015");
    assert_eq!(r.warning, Warning::Clear);
    assert_eq!(r.associations[0].trend, None);
}

#[path = "defensive_trials.rs"]
mod defensive_trials;
