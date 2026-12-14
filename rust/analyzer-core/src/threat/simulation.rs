//! Offline defensive trials v1. A fixed roster and one self-only ability per replay epoch.
use super::{
    Meter, Relationship, Role,
    tracking::{Tracker, Warning},
};
use crate::cooldown::{
    recognition::Reading,
    simulation::{Error, Reason, Record, Simulator, Step},
};

pub struct DefensiveTrial<'a> {
    threat: Tracker<'a>,
    ability: Simulator,
}
impl<'a> DefensiveTrial<'a> {
    pub fn new(threat: Tracker<'a>, ability_id: &str, ttl_ms: u32) -> Result<Self, Error> {
        Ok(Self {
            threat,
            ability: Simulator::new(&[ability_id], ttl_ms)?,
        })
    }

    /// Synchronous synthetic frames only. Pass None for missing evidence rather than
    /// resubmitting a previous frame. Clock regression terminates this trial.
    pub fn tick(
        &mut self,
        now_ns: u64,
        target: Option<&str>,
        meter: Option<Meter<'_>>,
        manual: Option<bool>,
        ability: Option<&Reading<'_>>,
    ) -> Result<Step, Error> {
        let expired = match self.ability.advance(now_ns) {
            Ok(value) => value,
            Err(e) => {
                self.ability.stop();
                return Err(e);
            }
        };
        let report = self.threat.update(now_ns, target, meter);
        if let Some(record) = expired {
            return Ok(Step::Finished(record));
        }
        let (Ok(report), Some(reading)) = (report, ability) else {
            return Ok(self.ability.suppress(Reason::InvalidEvidence));
        };
        if report.meter.monotonic_ns != now_ns
            || reading.local.last.is_none_or(|s| {
                s.observed
                    .confidence_bp
                    .is_none_or(|bp| bp < report.rule.min_score_bp)
            })
        {
            return Ok(self.ability.suppress(Reason::InvalidEvidence));
        }
        // A changed target or a gap resets the latch, so a new Entered event
        // cannot confirm a request queued in the previous context.
        let expected = if self.ability.pending().is_some() {
            Warning::Active
        } else {
            Warning::Entered
        };
        let permitted = report.warning == expected
            && report.low_now
            && report.tank.is_some_and(|tank| {
                report.meter.rows.iter().any(|row| {
                    row.role == Some(Role::Tank)
                        && row.relationship == Some(Relationship::SelfUnit)
                        && row.entity.is_some_and(|e| e.value == tank)
                })
            });
        self.ability.tick_if(
            now_ns,
            report.meter.frame_id,
            manual,
            std::slice::from_ref(reading),
            permitted,
        )
    }
    pub fn stop(&mut self) -> Option<Record> {
        self.ability.stop()
    }
}
