//! Role-aware meter tracking v1. One tracker per session, calibration and roster epoch.
use super::{Basis, Meter, Number, Observed, Relationship, Role, is_id};
use std::{cmp::Ordering, collections::HashMap};

#[derive(Clone, Copy, Debug)]
pub struct Assignment<'a> {
    pub id: &'a str,
    pub relationship: Relationship,
    pub role: Option<Role>,
    /// Confidence in this configured association, in basis points.
    pub score_bp: u16,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq, serde::Deserialize, serde::Serialize)]
pub enum Metric {
    Raw,
    LeaderPercent,
    ThresholdPercent,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq, serde::Deserialize, serde::Serialize)]
pub enum Watch {
    TankValue,
    TankMargin,
}
#[derive(Clone, Copy, Debug)]
pub struct Rule {
    pub metric: Metric,
    pub watch: Watch,
    pub low: Number,
    pub reset: Number,
    pub min_score_bp: u16,
    pub stale_ns: u64,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Warning {
    Unknown,
    Clear,
    Entered,
    Active,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Missing {
    Meter,
    Target,
    Stale,
    OutOfOrder,
    InvalidRows,
}
#[derive(Debug)]
pub struct Association {
    pub score_bp: Option<u16>,
    /// Qualified current observation, including the first point before a direction exists.
    pub metric_valid: bool,
    pub trend: Option<Ordering>,
}
#[derive(Debug)]
pub struct Report<'a> {
    pub meter: Meter<'a>,
    /// Aligned one-to-one with meter.rows in physical order.
    pub associations: Vec<Association>,
    pub tank: Option<&'a str>,
    pub rule: Rule,
    pub warning: Warning,
    /// A latched warning alone is not evidence that the metric is still low.
    pub low_now: bool,
}
#[derive(Debug, PartialEq, Eq)]
pub enum ConfigError {
    Rule,
    Roster,
}

// Common fixed scale: even i64::MAX * 10^18 fits in i128. Never round before comparison.
fn units(n: Number) -> Option<i128> {
    if n.coefficient < 0 || n.scale > 18 {
        return None;
    }
    Some(i128::from(n.coefficient) * 10i128.pow(18 - u32::from(n.scale)))
}
fn score<T>(o: &Observed<T>) -> Option<u16> {
    let c = o.confidence?;
    (0.0..=1.0).contains(&c).then_some((c * 10000.) as u16)
}
impl Rule {
    fn value(self, row: &super::Row<'_>, basis: Basis) -> Option<i128> {
        let metric = match (self.metric, basis) {
            (Metric::Raw, _) => row.raw,
            (Metric::LeaderPercent, Basis::Leader)
            | (Metric::ThresholdPercent, Basis::Threshold) => row.percent,
            _ => None,
        }?;
        if score(&metric)? < self.min_score_bp {
            return None;
        }
        units(metric.value)
            .filter(|&v| self.metric != Metric::LeaderPercent || v <= 100 * 10i128.pow(18))
    }
}

pub struct Tracker<'a> {
    roster: &'a [Assignment<'a>],
    rule: Rule,
    low: i128,
    reset: i128,
    last: Option<(u64, u64)>,
    clock: Option<u64>,
    target: String,
    values: HashMap<&'a str, i128>,
    active: bool,
}
impl<'a> Tracker<'a> {
    pub fn new(roster: &'a [Assignment<'a>], rule: Rule) -> Result<Self, ConfigError> {
        let low = units(rule.low).ok_or(ConfigError::Rule)?;
        let reset = units(rule.reset).ok_or(ConfigError::Rule)?;
        if low >= reset
            || rule.stale_ns == 0
            || !(1..=10000).contains(&rule.min_score_bp)
            || (rule.metric == Metric::LeaderPercent && reset > 100 * 10i128.pow(18))
        {
            return Err(ConfigError::Rule);
        }
        if roster.len() > 64
            || roster.iter().enumerate().any(|(i, a)| {
                !is_id(a.id) || a.score_bp > 10000 || roster[..i].iter().any(|b| b.id == a.id)
            })
            || roster
                .iter()
                .filter(|a| a.relationship == Relationship::SelfUnit)
                .count()
                > 1
        {
            return Err(ConfigError::Roster);
        }
        Ok(Self {
            roster,
            rule,
            low,
            reset,
            last: None,
            clock: None,
            target: String::new(),
            values: HashMap::new(),
            active: false,
        })
    }
    fn clear(&mut self) {
        self.active = false;
        self.values.clear();
    }
    fn accept(
        &mut self,
        now: u64,
        target: Option<&str>,
        meter: Option<&Meter<'_>>,
    ) -> Result<(), Missing> {
        if self.clock.is_some_and(|t| now < t) {
            return Err(Missing::OutOfOrder);
        }
        self.clock = Some(now);
        let m = meter.ok_or(Missing::Meter)?;
        if m.monotonic_ns > now
            || self
                .last
                .is_some_and(|(id, t)| m.frame_id <= id || m.monotonic_ns <= t)
        {
            return Err(Missing::OutOfOrder);
        }
        let previous = self.last.replace((m.frame_id, m.monotonic_ns));
        if now - m.monotonic_ns >= self.rule.stale_ns {
            return Err(Missing::Stale);
        }
        let target = target.filter(|id| is_id(id)).ok_or(Missing::Target)?;
        if m.rows.is_empty() {
            return Err(Missing::Meter);
        }
        if m.rows.len() > 64
            || m.rows.iter().enumerate().any(|(i, row)| {
                row.entity.is_some_and(|o| {
                    !is_id(o.value)
                        || m.rows[..i]
                            .iter()
                            .any(|r| r.entity.is_some_and(|other| other.value == o.value))
                })
            })
        {
            return Err(Missing::InvalidRows);
        }
        if target != self.target
            || previous.is_some_and(|(_, t)| m.monotonic_ns - t >= self.rule.stale_ns)
        {
            self.clear();
            target.clone_into(&mut self.target);
        }
        Ok(())
    }
    /// Pass None on capture loss or failed detection. Times use the same monotonic clock.
    pub fn update<'m>(
        &mut self,
        now_ns: u64,
        target: Option<&str>,
        meter: Option<Meter<'m>>,
    ) -> Result<Report<'m>, Missing> {
        if let Err(reason) = self.accept(now_ns, target, meter.as_ref()) {
            self.clear();
            return Err(reason);
        }
        let mut meter = meter.ok_or(Missing::Meter)?;
        let mut values = HashMap::new();
        let mut associations = Vec::with_capacity(meter.rows.len());
        for row in &mut meter.rows {
            row.relationship = None;
            row.role = None;
            let mut association = Association {
                score_bp: None,
                metric_valid: false,
                trend: None,
            };
            if let Some(label) = row.entity
                && let Some(a) = self.roster.iter().find(|a| a.id == label.value)
            {
                association.score_bp = score(&label).map(|v| v.min(a.score_bp));
                if association
                    .score_bp
                    .is_some_and(|v| v >= self.rule.min_score_bp)
                {
                    row.relationship = Some(a.relationship);
                    row.role = a.role;
                    if let Some(value) = self.rule.value(row, meter.basis) {
                        association.metric_valid = true;
                        association.trend = self.values.get(label.value).map(|old| value.cmp(old));
                        values.insert(a.id, value);
                    }
                }
            }
            associations.push(association);
        }
        self.values = values;
        let mut tanks = self
            .roster
            .iter()
            .filter(|a| a.relationship != Relationship::Other && a.role == Some(Role::Tank));
        let tank = tanks
            .next()
            .filter(|_| tanks.next().is_none())
            .and_then(|a| {
                meter
                    .rows
                    .iter()
                    .find(|r| {
                        r.role == Some(Role::Tank) && r.entity.is_some_and(|id| id.value == a.id)
                    })?
                    .entity
                    .map(|o| o.value)
            });
        let observed = tank.and_then(|id| self.measure(id));
        let warning = match observed {
            None => {
                self.active = false;
                Warning::Unknown
            }
            Some(v) if v >= self.reset => {
                self.active = false;
                Warning::Clear
            }
            Some(_) if self.active => Warning::Active,
            Some(v) if v <= self.low => {
                self.active = true;
                Warning::Entered
            }
            _ => Warning::Clear,
        };
        Ok(Report {
            meter,
            associations,
            tank,
            rule: self.rule,
            warning,
            low_now: observed.is_some_and(|v| v <= self.low),
        })
    }
    fn measure(&self, tank: &str) -> Option<i128> {
        let value = *self.values.get(tank)?;
        if self.rule.watch == Watch::TankValue {
            return Some(value);
        }
        let mut highest = None;
        for a in self
            .roster
            .iter()
            .filter(|a| a.relationship != Relationship::Other && a.id != tank)
        {
            let other = *self.values.get(a.id)?;
            highest = Some(highest.map_or(other, |previous: i128| previous.max(other)));
        }
        Some(value - highest?)
    }
}
