//! Offline-only ability requests v1. The clock is supplied by the replay driver.
//! No callbacks, external input adapters, wall clock, background tasks or retries.
use super::{Freshness, NS_PER_MS, State, recognition::Reading};
use serde::Serialize;
use std::collections::VecDeque;

pub const HISTORY_LIMIT: usize = 256;

#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct Request {
    pub id: u64,
    pub ability_id: String,
    pub frame_id: u64,
    pub created_ns: u64,
    pub expires_ns: u64,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize)]
pub enum Reason {
    Operator,
    ManualActivity,
    ActivityUnknown,
    InvalidEvidence,
    ReadinessLost,
    PriorityChanged,
    PolicyBlocked,
    Stopped,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize)]
pub enum Outcome {
    SimulatedSuccess,
    SimulatedFailure,
    Expired,
    Cancelled(Reason),
}
#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct Record {
    pub request: Request,
    pub finished_ns: u64,
    pub outcome: Outcome,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Error {
    InvalidPriority,
    InvalidTtl,
    ClockRegressed,
    Overflow,
    Stopped,
    WrongRequest,
}
#[derive(Debug, PartialEq, Eq)]
pub enum Step {
    Idle,
    Suppressed(Reason),
    Queued(Request),
    Finished(Record),
}

/// Closed synthetic executor. A failed attempt is terminal, never implicitly retried.
#[derive(Default, Debug)]
struct Synthetic {
    fail_next: bool,
    successes: u64,
}
impl Synthetic {
    fn execute(&mut self) -> Outcome {
        if std::mem::take(&mut self.fail_next) {
            Outcome::SimulatedFailure
        } else {
            self.successes += 1;
            Outcome::SimulatedSuccess
        }
    }
}

#[derive(Debug)]
struct Slot {
    id: String,
    consumed: bool,
}
#[derive(Debug)]
pub struct Simulator {
    slots: Vec<Slot>,
    ttl_ns: u64,
    now_ns: u64,
    last_frame: Option<(u64, u64)>,
    sequence: u64,
    pending: Option<Request>,
    history: VecDeque<Record>,
    executor: Synthetic,
    stopped: bool,
}
impl Simulator {
    /// Highest priority first. One instance per simulated session and calibration epoch.
    pub fn new(priority: &[&str], ttl_ms: u32) -> Result<Self, Error> {
        if !(1..=32).contains(&priority.len())
            || priority.iter().enumerate().any(|(i, id)| {
                crate::profile::identifier(id, "abilityId").is_err() || priority[..i].contains(id)
            })
        {
            return Err(Error::InvalidPriority);
        }
        if ttl_ms == 0 {
            return Err(Error::InvalidTtl);
        }
        Ok(Self {
            slots: priority
                .iter()
                .map(|id| Slot {
                    id: (*id).to_owned(),
                    consumed: false,
                })
                .collect(),
            ttl_ns: u64::from(ttl_ms) * NS_PER_MS,
            now_ns: 0,
            last_frame: None,
            sequence: 0,
            pending: None,
            history: VecDeque::new(),
            executor: Synthetic::default(),
            stopped: false,
        })
    }
    pub fn pending(&self) -> Option<&Request> {
        self.pending.as_ref()
    }
    pub fn history(&self) -> &VecDeque<Record> {
        &self.history
    }
    pub fn simulated_successes(&self) -> u64 {
        self.executor.successes
    }
    pub fn fail_next_attempt(&mut self) {
        self.executor.fail_next = true;
    }
    fn finish(&mut self, outcome: Outcome) -> Record {
        let record = Record {
            request: self.pending.take().expect("pending request"),
            finished_ns: self.now_ns,
            outcome,
        };
        if self.history.len() == HISTORY_LIMIT {
            self.history.pop_front();
        }
        self.history.push_back(record.clone());
        record
    }
    /// Advance even during gaps. The deadline is exclusive; expiry wins at equality.
    pub fn advance(&mut self, now_ns: u64) -> Result<Option<Record>, Error> {
        if self.stopped {
            return Err(Error::Stopped);
        }
        if now_ns < self.now_ns {
            return Err(Error::ClockRegressed);
        }
        self.now_ns = now_ns;
        Ok(self
            .pending
            .as_ref()
            .is_some_and(|p| now_ns >= p.expires_ns)
            .then(|| self.finish(Outcome::Expired)))
    }
    /// Cancel at the current simulation time. A late cancellation cannot affect a successor.
    pub fn cancel(&mut self, id: u64) -> Result<Record, Error> {
        if self.pending.as_ref().map(|p| p.id) != Some(id) {
            return Err(Error::WrongRequest);
        }
        Ok(self.finish(Outcome::Cancelled(Reason::Operator)))
    }
    pub fn stop(&mut self) -> Option<Record> {
        self.stopped = true;
        self.pending
            .is_some()
            .then(|| self.finish(Outcome::Cancelled(Reason::Stopped)))
    }
    pub(crate) fn suppress(&mut self, reason: Reason) -> Step {
        if self.pending.is_some() {
            Step::Finished(self.finish(Outcome::Cancelled(reason)))
        } else {
            Step::Suppressed(reason)
        }
    }
    /// Submit all configured abilities for one simulated frame, in priority order.
    /// Only a new frame can confirm a pending request. One transition per call.
    pub fn tick(
        &mut self,
        now_ns: u64,
        frame_id: u64,
        manual: Option<bool>,
        readings: &[Reading<'_>],
    ) -> Result<Step, Error> {
        self.tick_if(now_ns, frame_id, manual, readings, true)
    }

    /// A domain rule may veto a request but never bypass readiness or expiry.
    /// Still observe local cooldown transitions while the rule is inactive.
    pub(crate) fn tick_if(
        &mut self,
        now_ns: u64,
        frame_id: u64,
        manual: Option<bool>,
        readings: &[Reading<'_>],
        permitted: bool,
    ) -> Result<Step, Error> {
        let expired = self.advance(now_ns)?;
        let repeated = self
            .last_frame
            .is_some_and(|(id, ns)| frame_id <= id || now_ns <= ns);
        if !repeated {
            self.last_frame = Some((frame_id, now_ns));
        }
        if let Some(record) = expired {
            return Ok(Step::Finished(record));
        }
        match manual {
            Some(true) => return Ok(self.suppress(Reason::ManualActivity)),
            None => return Ok(self.suppress(Reason::ActivityUnknown)),
            Some(false) => (),
        }
        if repeated {
            return Ok(Step::Idle);
        }
        // Shared lockout and observed casting refer to one actor. Resource
        // sufficiency, by contrast, may differ by ability.
        if readings.len() != self.slots.len()
            || readings.windows(2).any(|pair| {
                pair[0].context.shared_cooldown != pair[1].context.shared_cooldown
                    || pair[0].context.cast != pair[1].context.cast
            })
            || self.slots.iter().zip(readings).any(|(slot, r)| {
                let s = &r.local;
                s.ability_id != slot.id
                    || s.freshness != Freshness::Fresh
                    || s.last.is_none_or(|v| {
                        v.frame_id != frame_id
                            || v.monotonic_ns != now_ns
                            || v.observed.confidence_bp.is_some_and(|bp| bp > 10000)
                            || (s.current == State::Ready
                                && (v.observed.remaining_ms.is_some()
                                    || s.estimated_remaining_ms.is_some()))
                            || (s.current != State::Unknown && s.current != v.observed.state)
                    })
            })
        {
            return Ok(self.suppress(Reason::InvalidEvidence));
        }
        let mut winner = None;
        for (i, (slot, r)) in self.slots.iter_mut().zip(readings).enumerate() {
            // A gap, context change or low score is not a new local readiness cycle.
            if matches!(
                r.local.current,
                State::Cooldown | State::Active | State::Unavailable
            ) {
                slot.consumed = false;
            }
            let pending = self
                .pending
                .as_ref()
                .is_some_and(|p| p.ability_id == slot.id);
            if winner.is_none() && (!slot.consumed || pending) && r.ready_now() {
                winner = Some(i);
            }
        }
        if !permitted {
            return Ok(self.suppress(Reason::PolicyBlocked));
        }
        if let Some(p) = &self.pending {
            let Some(i) = winner else {
                return Ok(self.suppress(Reason::ReadinessLost));
            };
            if self.slots[i].id != p.ability_id {
                return Ok(self.suppress(Reason::PriorityChanged));
            }
            let outcome = self.executor.execute();
            return Ok(Step::Finished(self.finish(outcome)));
        }
        let Some(i) = winner else {
            return Ok(Step::Idle);
        };
        let expires_ns = now_ns.checked_add(self.ttl_ns).ok_or(Error::Overflow)?;
        self.sequence = self.sequence.checked_add(1).ok_or(Error::Overflow)?;
        let slot = &mut self.slots[i];
        slot.consumed = true;
        let request = Request {
            id: self.sequence,
            ability_id: slot.id.clone(),
            frame_id,
            created_ns: now_ns,
            expires_ns,
        };
        self.pending = Some(request.clone());
        Ok(Step::Queued(request))
    }
}
#[cfg(test)]
#[path = "simulation_tests.rs"]
mod tests;
