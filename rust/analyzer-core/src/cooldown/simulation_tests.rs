use super::*;
use crate::{
    cooldown::{
        Observation, Tracker,
        recognition::{Cast, Context},
    },
    frame::FrameDescriptor,
};
use State::*;
fn sim() -> Simulator {
    Simulator::new(&["a"], 500).unwrap()
}
fn clear() -> Context {
    Context {
        shared_cooldown: Some(false),
        resources_available: Some(true),
        cast: Some(Cast::Idle),
    }
}
fn sample(id: &str, n: u64, ms: u64, state: State) -> Reading<'_> {
    let mut t = Tracker::new(id, 9000, 500).unwrap();
    let f = FrameDescriptor {
        frame_id: n,
        monotonic_ns: ms * NS_PER_MS,
        ..Default::default()
    };
    t.observe(
        &f,
        Observation {
            state,
            confidence_bp: Some(9500),
            remaining_ms: None,
        },
    )
    .unwrap();
    let s = t.snapshot(f.monotonic_ns).unwrap();
    Reading {
        local: crate::cooldown::Snapshot {
            ability_id: id,
            ..s
        },
        context: clear(),
    }
}
fn tick(s: &mut Simulator, n: u64, state: State) -> Step {
    s.tick(n * NS_PER_MS, n, Some(false), &[sample("a", n, n, state)])
        .unwrap()
}
fn queued(step: Step) -> Request {
    let Step::Queued(r) = step else {
        panic!("expected queued, got {step:?}")
    };
    r
}
fn outcome(step: Step) -> Outcome {
    let Step::Finished(r) = step else {
        panic!("expected finished, got {step:?}")
    };
    r.outcome
}
#[test]
fn one_request_per_local_ready_cycle() {
    let mut s = sim();
    let r = queued(tick(&mut s, 1, Ready));
    assert_eq!(tick(&mut s, 1, Ready), Step::Idle);
    assert_eq!(s.pending(), Some(&r));
    assert_eq!(outcome(tick(&mut s, 2, Ready)), Outcome::SimulatedSuccess);
    for (n, state) in [(3, Ready), (4, Unknown), (5, Ready), (6, Cooldown)] {
        assert_eq!(tick(&mut s, n, state), Step::Idle);
    }
    assert_eq!(queued(tick(&mut s, 7, Ready)).id, 2);
    assert_eq!(s.history().len(), 1);
    assert_eq!(s.simulated_successes(), 1);
}
#[test]
fn expiry_even_without_frames_and_no_retry() {
    let mut s = sim();
    let r = queued(tick(&mut s, 1, Ready));
    assert_eq!(s.advance(r.expires_ns - 1), Ok(None));
    assert_eq!(
        s.advance(r.expires_ns).unwrap().unwrap().outcome,
        Outcome::Expired
    );
    assert_eq!(s.advance(r.expires_ns - 1), Err(Error::ClockRegressed));
    assert_eq!(tick(&mut s, 502, Ready), Step::Idle);
    assert_eq!(s.simulated_successes(), 0);
    assert_eq!(s.history()[0].finished_ns, r.expires_ns);
}
#[test]
fn manual_override_cancels_even_on_duplicate_and_unknown_suppresses() {
    for (manual, why) in [
        (Some(true), Reason::ManualActivity),
        (None, Reason::ActivityUnknown),
    ] {
        let mut s = sim();
        assert_eq!(s.tick(0, 0, manual, &[]), Ok(Step::Suppressed(why)));
        queued(tick(&mut s, 1, Ready));
        assert_eq!(
            outcome(s.tick(NS_PER_MS, 1, manual, &[]).unwrap()),
            Outcome::Cancelled(why)
        );
        assert_eq!(tick(&mut s, 2, Ready), Step::Idle);
        assert_eq!(s.simulated_successes(), 0);
    }
}
#[test]
fn cancellation_is_correlated_and_stop_is_terminal() {
    let mut s = sim();
    let first = queued(tick(&mut s, 1, Ready));
    assert_eq!(
        s.cancel(first.id).unwrap().outcome,
        Outcome::Cancelled(Reason::Operator)
    );
    tick(&mut s, 2, Active);
    let second = queued(tick(&mut s, 3, Ready));
    assert_eq!(s.cancel(first.id), Err(Error::WrongRequest));
    assert_eq!(s.pending(), Some(&second));
    assert_eq!(
        s.stop().unwrap().outcome,
        Outcome::Cancelled(Reason::Stopped)
    );
    assert_eq!(s.stop(), None);
    assert_eq!(
        s.tick(10 * NS_PER_MS, 10, Some(false), &[]),
        Err(Error::Stopped)
    );
    assert_eq!(s.history().len(), 2);
}
#[test]
fn stale_ambiguous_or_blocked_readings_never_execute() {
    for case in 0..10 {
        let mut s = sim();
        let mut r = sample("a", 2, 2, Ready);
        match case {
            0 => r.local.freshness = Freshness::Stale,
            1 => r.local.current = Unknown,
            2 => r.context.shared_cooldown = Some(true),
            3 => r.context.resources_available = None,
            4 => r.context.cast = Some(Cast::Casting),
            5 => r.context.cast = Some(Cast::Channeling),
            6 => r = sample("a", 2, 2, Unavailable),
            7 => r = sample("a", 1, 1, Ready),
            8 => r = sample("other", 2, 2, Ready),
            _ => r.context.resources_available = Some(false),
        }
        let mut empty = sim();
        empty
            .tick(2 * NS_PER_MS, 2, Some(false), std::slice::from_ref(&r))
            .unwrap();
        assert!(empty.pending().is_none());
        queued(tick(&mut s, 1, Ready));
        let result = s.tick(2 * NS_PER_MS, 2, Some(false), &[r]).unwrap();
        assert!(matches!(outcome(result), Outcome::Cancelled(_)));
        assert_eq!(s.simulated_successes(), 0);
    }
}
#[test]
fn priority_change_cancels_before_replacement() {
    let mut s = Simulator::new(&["a", "b"], 500).unwrap();
    let mut step = |n, state| {
        s.tick(
            n * NS_PER_MS,
            n,
            Some(false),
            &[sample("a", n, n, state), sample("b", n, n, Ready)],
        )
        .unwrap()
    };
    assert_eq!(queued(step(1, Cooldown)).ability_id, "b");
    assert_eq!(
        outcome(step(2, Ready)),
        Outcome::Cancelled(Reason::PriorityChanged)
    );
    assert_eq!(queued(step(3, Ready)).ability_id, "a");
    assert_eq!(outcome(step(4, Ready)), Outcome::SimulatedSuccess);
    assert_eq!(s.simulated_successes(), 1);
}
#[test]
fn synthetic_failure_is_audited_not_retried() {
    let mut s = sim();
    s.fail_next_attempt();
    queued(tick(&mut s, 1, Ready));
    assert_eq!(outcome(tick(&mut s, 2, Ready)), Outcome::SimulatedFailure);
    assert_eq!(tick(&mut s, 3, Ready), Step::Idle);
    assert_eq!(s.simulated_successes(), 0);
    assert!(
        serde_json::to_string(s.history())
            .unwrap()
            .contains("SimulatedFailure")
    );
}
#[test]
fn configuration_and_time_bounds() {
    for p in [&[][..], &["a", "a"], &["!"]] {
        assert_eq!(Simulator::new(p, 1).unwrap_err(), Error::InvalidPriority);
    }
    assert_eq!(Simulator::new(&["a"], 0).unwrap_err(), Error::InvalidTtl);
    let mut s = sim();
    let mut r = sample("a", 1, 0, Ready);
    r.local.last.as_mut().unwrap().monotonic_ns = u64::MAX;
    assert_eq!(s.tick(u64::MAX, 1, Some(false), &[r]), Err(Error::Overflow));
    assert!(s.pending().is_none());
}
#[test]
fn history_is_bounded_and_ordered() {
    let mut s = sim();
    for i in 0..=HISTORY_LIMIT as u64 {
        tick(&mut s, i * 3, Cooldown);
        queued(tick(&mut s, i * 3 + 1, Ready));
        tick(&mut s, i * 3 + 2, Ready);
    }
    assert_eq!(s.history().len(), HISTORY_LIMIT);
    assert_eq!(s.history()[0].request.id, 2);
    assert_eq!(
        s.history().back().unwrap().request.id,
        HISTORY_LIMIT as u64 + 1
    );
}
#[test]
fn disagreement_about_actor_wide_state_fails_closed() {
    let mut s = Simulator::new(&["a", "b"], 500).unwrap();
    let mut b = sample("b", 1, 1, Ready);
    b.context.shared_cooldown = Some(true);
    assert_eq!(
        s.tick(NS_PER_MS, 1, Some(false), &[sample("a", 1, 1, Ready), b]),
        Ok(Step::Suppressed(Reason::InvalidEvidence))
    );
    assert!(s.pending().is_none());
}
#[test]
fn deadline_frame_cannot_be_replayed_to_queue_a_second_ability() {
    let mut s = Simulator::new(&["a", "b"], 1).unwrap();
    let mut next = |n| {
        s.tick(
            n * NS_PER_MS,
            n,
            Some(false),
            &[sample("a", n, n, Ready), sample("b", n, n, Ready)],
        )
        .unwrap()
    };
    assert_eq!(queued(next(1)).ability_id, "a");
    assert_eq!(outcome(next(2)), Outcome::Expired);
    assert_eq!(next(2), Step::Idle);
    assert_eq!(queued(next(3)).ability_id, "b");
}
