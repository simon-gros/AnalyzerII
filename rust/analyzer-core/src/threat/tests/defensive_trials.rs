use super::{TEAM, meter, rule, tracker};
use crate::{
    cooldown::{
        Freshness, Observation, Sample, Snapshot, State,
        recognition::{Cast, Context, Reading},
        simulation::{Error, Outcome, Reason, Step},
    },
    threat::{
        Relationship, Role,
        simulation::DefensiveTrial,
        tracking::{Metric, Tracker},
    },
};
fn trial() -> DefensiveTrial<'static> {
    DefensiveTrial::new(tracker(), "guard", 500).unwrap()
}
fn ready(t: u64) -> Reading<'static> {
    Reading {
        local: Snapshot {
            ability_id: "guard",
            current: State::Ready,
            freshness: Freshness::Fresh,
            estimated_remaining_ms: None,
            last: Some(Sample {
                frame_id: t,
                monotonic_ns: t,
                observed: Observation {
                    state: State::Ready,
                    confidence_bp: Some(9500),
                    remaining_ms: None,
                },
            }),
        },
        context: Context {
            shared_cooldown: Some(false),
            resources_available: Some(true),
            cast: Some(Cast::Idle),
        },
    }
}
fn step(trial: &mut DefensiveTrial<'_>, time: u64, value: &str) -> Step {
    trial
        .tick(
            time,
            Some("focus"),
            Some(meter(time, value)),
            Some(false),
            Some(&ready(time)),
        )
        .unwrap()
}
fn finish(step: Step) -> Outcome {
    let Step::Finished(record) = step else {
        panic!("expected terminal record, got {step:?}")
    };
    record.outcome
}
#[test]
fn exact_crossing_and_new_frame_confirm_only_one_request() {
    let mut t = trial();
    assert_eq!(
        step(&mut t, 1, "1010.00001"),
        Step::Suppressed(Reason::PolicyBlocked)
    );
    let Step::Queued(request) = step(&mut t, 2, "1010") else {
        panic!()
    };
    assert_eq!(request.ability_id, "guard");
    let mut reordered = meter(3, "1000");
    reordered.rows.reverse();
    let Step::Finished(record) = t
        .tick(
            3,
            Some("focus"),
            Some(reordered),
            Some(false),
            Some(&ready(3)),
        )
        .unwrap()
    else {
        panic!()
    };
    assert_eq!(record.request, request);
    assert_eq!(record.outcome, Outcome::SimulatedSuccess);
    assert_eq!(
        step(&mut t, 4, "900"),
        Step::Suppressed(Reason::PolicyBlocked)
    );
    step(&mut t, 5, "1020");
    assert_eq!(step(&mut t, 6, "900"), Step::Idle);
}
#[test]
fn cooldown_observed_while_clear_rearms_the_next_cycle() {
    let mut t = trial();
    step(&mut t, 1, "900");
    step(&mut t, 2, "900");
    let mut busy = ready(3);
    busy.local.current = State::Cooldown;
    busy.local.last.as_mut().unwrap().observed.state = State::Cooldown;
    t.tick(
        3,
        Some("focus"),
        Some(meter(3, "1020")),
        Some(false),
        Some(&busy),
    )
    .unwrap();
    assert!(matches!(step(&mut t, 4, "900"), Step::Queued(_)));
}
#[test]
fn party_tank_unknown_role_and_multiple_tanks_do_not_authorize_self() {
    for i in 0..4 {
        let mut roster = TEAM;
        match i {
            0 => roster[0].relationship = Relationship::Party,
            1 => roster[0].role = None,
            2 => roster[1].role = Some(Role::Tank),
            _ => roster[0].score_bp = 8999,
        }
        let mut t =
            DefensiveTrial::new(Tracker::new(&roster, rule()).unwrap(), "guard", 500).unwrap();
        assert_eq!(
            step(&mut t, 1, "900"),
            Step::Suppressed(Reason::PolicyBlocked)
        );
    }
}
#[test]
fn latch_is_not_a_low_reading_and_wrong_basis_is_not_raw() {
    let mut t = trial();
    step(&mut t, 1, "900");
    assert_eq!(
        finish(step(&mut t, 2, "1010.01")),
        Outcome::Cancelled(Reason::PolicyBlocked)
    );
    let mut r = rule();
    r.metric = Metric::ThresholdPercent;
    let mut t = DefensiveTrial::new(Tracker::new(&TEAM, r).unwrap(), "guard", 500).unwrap();
    assert_eq!(
        step(&mut t, 1, "900"),
        Step::Suppressed(Reason::PolicyBlocked)
    );
}
#[test]
fn pending_requires_continuous_identity_target_and_metric() {
    for i in 0..7 {
        let mut t = trial();
        step(&mut t, 1, "900");
        let mut m = meter(2, "900");
        let mut target = Some("focus");
        match i {
            0 => target = Some("changed"),
            1 => target = None,
            2 => m.rows[0].entity = None,
            3 => m.rows[1].raw = None,
            4 => m.rows.clear(),
            5 => m.monotonic_ns = 1,
            _ => m.rows[0].raw.as_mut().unwrap().confidence = Some(0.1),
        }
        let s = t
            .tick(2, target, Some(m), Some(false), Some(&ready(2)))
            .unwrap();
        assert!(matches!(finish(s), Outcome::Cancelled(_)));
    }
}
#[test]
fn incomplete_or_blocked_readiness_prevents_both_transitions() {
    for pending in [false, true] {
        for i in 0..13 {
            let mut t = trial();
            if pending {
                step(&mut t, 1, "900");
            }
            let mut r = ready(2);
            let mut manual = Some(false);
            match i {
                0 => r.context.resources_available = None,
                1 => r.context.shared_cooldown = Some(true),
                2 => r.context.cast = None,
                3 => r.local.freshness = Freshness::Stale,
                4 => r.local.ability_id = "other",
                5 => r.local.last.as_mut().unwrap().frame_id = 1,
                6 => manual = None,
                7 => manual = Some(true),
                8 => r.local.last.as_mut().unwrap().observed.confidence_bp = None,
                9 => r.local.last.as_mut().unwrap().observed.confidence_bp = Some(8999),
                10 => r.local.current = State::Unknown,
                11 => r.local.estimated_remaining_ms = Some(50),
                _ => (),
            }
            let s = t
                .tick(
                    2,
                    Some("focus"),
                    Some(meter(2, "900")),
                    manual,
                    (i != 12).then_some(&r),
                )
                .unwrap();
            if pending {
                assert!(matches!(finish(s), Outcome::Cancelled(_)));
            } else {
                assert!(matches!(s, Step::Idle | Step::Suppressed(_)));
            }
            assert!(!matches!(step(&mut t, 3, "900"), Step::Queued(_)));
        }
    }
}
#[test]
fn expiry_stop_and_clock_regression_are_terminal() {
    let mut t = trial();
    step(&mut t, 1, "900");
    assert_eq!(finish(step(&mut t, 500_000_001, "900")), Outcome::Expired);
    let mut t = trial();
    step(&mut t, 1, "900");
    assert_eq!(
        t.stop().unwrap().outcome,
        Outcome::Cancelled(Reason::Stopped)
    );
    assert_eq!(t.tick(2, None, None, None, None), Err(Error::Stopped));
    let mut t = trial();
    step(&mut t, 2, "900");
    assert_eq!(
        t.tick(1, None, None, None, None),
        Err(Error::ClockRegressed)
    );
    assert_eq!(t.tick(3, None, None, None, None), Err(Error::Stopped));
}
