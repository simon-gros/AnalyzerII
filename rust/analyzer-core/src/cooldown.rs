//! Per-ability cooldown model v1. One tracker per ability per capture epoch.
//! The tracker reads no clock and retains no images. Scheduling is isolated in simulation. See docs/COOLDOWNS.md.
use crate::frame::{FrameDescriptor, OrderError};

pub mod presentation;
pub mod recognition;
pub mod simulation;

pub const VERSION: u32 = 1;
const NS_PER_MS: u64 = 1_000_000;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum State {
    Unknown,
    Ready,
    Active,
    Cooldown,
    Unavailable,
}

/// One detector result. Submit Unknown for ambiguous evidence, not a prior reading.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Observation {
    pub state: State,
    pub confidence_bp: Option<u16>,
    /// Visible duration at capture time, not an absolute deadline.
    pub remaining_ms: Option<u32>,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Freshness {
    Missing,
    Fresh,
    Stale,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Error {
    InvalidId,
    InvalidConfidence,
    InvalidTimeout,
    InvalidTimer,
    Order(OrderError),
    BeforeObservation,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Sample {
    pub frame_id: u64,
    pub monotonic_ns: u64,
    pub observed: Observation,
}
#[derive(Debug, PartialEq, Eq)]
pub struct Snapshot<'a> {
    pub ability_id: &'a str,
    /// Last raw evidence, retained for diagnostics even when stale or below the floor.
    pub last: Option<Sample>,
    pub freshness: Freshness,
    /// Effective state after checking quality, age and countdown expiry.
    pub current: State,
    pub estimated_remaining_ms: Option<u32>,
}

#[derive(Debug)]
pub struct Tracker {
    id: String,
    floor_bp: u16,
    stale_ns: u64,
    last: Option<(FrameDescriptor, Observation)>,
}
impl Tracker {
    pub fn new(id: &str, floor_bp: u16, stale_after_ms: u32) -> Result<Self, Error> {
        crate::profile::identifier(id, "abilityId").map_err(|_| Error::InvalidId)?;
        if floor_bp > 10000 {
            return Err(Error::InvalidConfidence);
        }
        if !(1..=86_400_000).contains(&stale_after_ms) {
            return Err(Error::InvalidTimeout);
        }
        Ok(Self {
            id: id.to_owned(),
            floor_bp,
            stale_ns: u64::from(stale_after_ms) * NS_PER_MS,
            last: None,
        })
    }
    /// Invalid inputs fail atomically. Low confidence is valid evidence of uncertainty.
    pub fn observe(&mut self, frame: &FrameDescriptor, reading: Observation) -> Result<(), Error> {
        if let Some((previous, _)) = &self.last {
            frame.check_order(previous).map_err(Error::Order)?;
        }
        if reading.confidence_bp.is_some_and(|c| c > 10000) {
            return Err(Error::InvalidConfidence);
        }
        if reading.remaining_ms.is_some()
            && !matches!(reading.state, State::Cooldown | State::Active)
        {
            return Err(Error::InvalidTimer);
        }
        self.last = Some((*frame, reading));
        Ok(())
    }
    /// Pure projection on the same monotonic timebase as the captured frame.
    pub fn snapshot(&self, now_ns: u64) -> Result<Snapshot<'_>, Error> {
        let mut result = Snapshot {
            ability_id: &self.id,
            last: None,
            freshness: Freshness::Missing,
            current: State::Unknown,
            estimated_remaining_ms: None,
        };
        let Some((frame, observed)) = self.last else {
            return Ok(result);
        };
        let age = now_ns
            .checked_sub(frame.monotonic_ns)
            .ok_or(Error::BeforeObservation)?;
        result.last = Some(Sample {
            frame_id: frame.frame_id,
            monotonic_ns: frame.monotonic_ns,
            observed,
        });
        if age >= self.stale_ns {
            result.freshness = Freshness::Stale;
            return Ok(result);
        }
        result.freshness = Freshness::Fresh;
        if observed.confidence_bp.unwrap_or(0) < self.floor_bp {
            return Ok(result);
        }
        if let Some(ms) = observed.remaining_ms {
            // Subtract elapsed whole milliseconds to round positive fractions up.
            // Work in elapsed time, not absolute deadlines that could overflow.
            let left = u64::from(ms).saturating_sub(age / NS_PER_MS);
            if left == 0 {
                return Ok(result);
            }
            result.estimated_remaining_ms = Some(left as u32);
        }
        result.current = observed.state;
        Ok(result)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use State::*;
    fn tracker() -> Tracker {
        Tracker::new("demo.slot-1", 9000, 2000).unwrap()
    }
    fn frame(id: u64, ms: u64) -> FrameDescriptor {
        FrameDescriptor {
            frame_id: id,
            monotonic_ns: ms * NS_PER_MS,
            ..Default::default()
        }
    }
    fn reading(state: State, remaining_ms: Option<u32>) -> Observation {
        Observation {
            state,
            remaining_ms,
            confidence_bp: Some(9000),
        }
    }
    #[test]
    fn readiness_requires_current_explicit_evidence() {
        let mut t = tracker();
        let empty = t.snapshot(0).unwrap();
        assert_eq!(
            (empty.ability_id, empty.freshness, empty.current, empty.last),
            ("demo.slot-1", Freshness::Missing, Unknown, None)
        );
        t.observe(&frame(1, 0), reading(Cooldown, Some(500)))
            .unwrap();
        let before = t.snapshot(500 * NS_PER_MS - 1).unwrap();
        assert_eq!(
            (before.current, before.estimated_remaining_ms),
            (Cooldown, Some(1))
        );
        let end = t.snapshot(500 * NS_PER_MS).unwrap();
        assert_eq!((end.current, end.estimated_remaining_ms), (Unknown, None));
        assert_eq!(end.last.unwrap().observed.remaining_ms, Some(500));
        for (i, state) in [Ready, Active, Unavailable, Unknown]
            .into_iter()
            .enumerate()
        {
            t.observe(&frame(i as u64 + 2, 501), reading(state, None))
                .unwrap();
            let s = t.snapshot(501 * NS_PER_MS).unwrap();
            assert_eq!((s.current, s.estimated_remaining_ms), (state, None));
        }
    }
    #[test]
    fn new_observations_can_extend_shorten_or_clear_a_timer() {
        let mut t = tracker();
        for (i, ms) in [Some(400), Some(5000), Some(250), None, Some(0)]
            .into_iter()
            .enumerate()
        {
            let f = frame(i as u64, i as u64 * 100);
            t.observe(&f, reading(Active, ms)).unwrap();
            let s = t.snapshot(f.monotonic_ns + NS_PER_MS).unwrap();
            assert_eq!(
                s.estimated_remaining_ms,
                ms.filter(|m| *m > 0).map(|m| m - 1)
            );
            assert_eq!(s.current, if ms == Some(0) { Unknown } else { Active });
        }
    }
    #[test]
    fn repeated_frames_cannot_refresh_or_replace_evidence() {
        let mut t = tracker();
        t.observe(&frame(3, 10), reading(Ready, None)).unwrap();
        for (f, error) in [
            (frame(3, 1000), OrderError::FrameIdNotIncreasing),
            (frame(4, 9), OrderError::TimestampRegressed),
        ] {
            assert_eq!(
                t.observe(&f, reading(Unavailable, None)),
                Err(Error::Order(error))
            );
        }
        assert_eq!(
            t.snapshot(10 * NS_PER_MS - 1),
            Err(Error::BeforeObservation)
        );
        assert_eq!(t.snapshot(2010 * NS_PER_MS - 1).unwrap().current, Ready);
        let stale = t.snapshot(2010 * NS_PER_MS).unwrap();
        assert_eq!(
            (stale.freshness, stale.current),
            (Freshness::Stale, Unknown)
        );
        assert_eq!(stale.last.unwrap().observed.state, Ready);
    }
    #[test]
    fn uncertain_readings_immediately_displace_ready() {
        let mut t = tracker();
        t.observe(&frame(1, 0), reading(Ready, None)).unwrap();
        for (id, score) in [(2, Some(8999)), (3, None)] {
            t.observe(
                &frame(id, 1),
                Observation {
                    confidence_bp: score,
                    ..reading(Ready, None)
                },
            )
            .unwrap();
            let s = t.snapshot(NS_PER_MS).unwrap();
            assert_eq!((s.current, s.freshness), (Unknown, Freshness::Fresh));
            assert_eq!(s.last.unwrap().observed.confidence_bp, score);
        }
    }
    #[test]
    fn rejects_invalid_configuration_and_inconsistent_samples() {
        assert_eq!(Tracker::new("", 0, 10).unwrap_err(), Error::InvalidId);
        assert_eq!(
            Tracker::new("a", 10001, 10).unwrap_err(),
            Error::InvalidConfidence
        );
        assert_eq!(Tracker::new("a", 0, 0).unwrap_err(), Error::InvalidTimeout);
        let mut t = tracker();
        assert_eq!(
            t.observe(&frame(1, 0), reading(Ready, Some(0))),
            Err(Error::InvalidTimer)
        );
        assert_eq!(
            t.observe(
                &frame(1, 0),
                Observation {
                    confidence_bp: Some(10001),
                    ..reading(Ready, None)
                }
            ),
            Err(Error::InvalidConfidence)
        );
        assert!(t.snapshot(0).unwrap().last.is_none());
    }
    #[test]
    fn independent_abilities_do_not_share_timers_or_overflow() {
        let mut a = tracker();
        let b = Tracker::new("b", 0, 1).unwrap();
        let f = FrameDescriptor {
            monotonic_ns: u64::MAX - NS_PER_MS,
            ..frame(1, 0)
        };
        a.observe(&f, reading(Cooldown, Some(u32::MAX))).unwrap();
        assert_eq!(
            a.snapshot(u64::MAX).unwrap().estimated_remaining_ms,
            Some(u32::MAX - 1)
        );
        assert_eq!(b.snapshot(u64::MAX).unwrap().current, Unknown);
    }
}
