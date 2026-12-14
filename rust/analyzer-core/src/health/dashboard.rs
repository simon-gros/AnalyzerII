//! Offline health presentation v1. No timers, notifications or I/O in the evaluator.
use super::{Amount, Evidence, Observed, Role, reconcile::Source};
use crate::ocr::region::Number;
use serde::{Deserialize, Serialize};
use std::collections::HashMap;

#[derive(Deserialize, Clone, Copy)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Rule {
    pub percent: bool,
    pub low: u64,
    pub gap: u64,
    pub samples: u8,
    pub stale_ms: u32,
    #[serde(default)]
    pub heal_allies: bool,
    #[serde(default)]
    pub control_enemies: bool,
    #[serde(default)]
    pub simulate: bool,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Request {
    rule: Rule,
    replay: Replay,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Replay {
    version: u32,
    ticks: Vec<Vec<Input>>,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Input {
    id: String,
    role: String,
    age_ms: u32,
    confidence_bp: Option<u16>,
    current: Option<u64>,
    maximum: Option<u64>,
    percent_bp: Option<u16>,
    bar: Option<(u32, u32)>,
}
#[derive(Debug, PartialEq, Eq)]
pub enum Error {
    InvalidRule,
    InvalidReplay,
}
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct Card<'a> {
    id: &'a str,
    role: &'a str,
    age_ms: u32,
    confidence_bp: Option<u16>,
    current: Option<u64>,
    maximum: Option<u64>,
    percent_bp: Option<u16>,
    below_one_bp: bool,
    source: &'static str,
    trend: &'static str,
    status: &'static str,
    alert: bool,
    recommendation: Option<Advice>,
    simulation: Option<Trial>,
}
#[derive(Clone, Copy, Serialize, PartialEq, Eq)]
enum Advice {
    Heal,
    Control,
}

#[derive(Serialize)]
enum Trial {
    Queued,
    Cancelled,
    Simulated,
}

// One synthetic request per stable entity. No ability readiness or live execution implied.
struct Pending {
    advice: Advice,
    observed_ms: i64,
}

impl Card<'_> {
    fn advise(&mut self, rule: Rule, low: bool, stamp: i64, history: &mut History) {
        let eligible = match self.role {
            "Ally" if rule.heal_allies => Some(Advice::Heal),
            "Enemy" if rule.control_enemies => Some(Advice::Control),
            _ => None,
        }
        .filter(|_| low && self.current.is_some_and(|hp| hp > 0));
        if let Some(request) = history.pending.take() {
            self.simulation = Some(
                if eligible == Some(request.advice) && stamp > request.observed_ms {
                    Trial::Simulated
                } else {
                    Trial::Cancelled
                },
            );
        }
        if self.alert {
            self.recommendation = eligible;
            if rule.simulate
                && let Some(advice) = eligible
            {
                history.pending = Some(Pending {
                    advice,
                    observed_ms: stamp,
                });
                self.simulation = Some(Trial::Queued);
            }
        }
    }
}

#[derive(Default)]
struct History {
    pending: Option<Pending>,
    stamp: Option<i64>,
    last_percent: Option<u16>,
    last_bar: Option<(u32, u32)>,
    last_hp: Option<u64>,
    last_max: Option<u64>,
    low_count: u8,
    latched: bool,
}
impl History {
    fn update(
        &mut self,
        rule: Rule,
        stamp: i64,
        low: bool,
        recovered: bool,
    ) -> (&'static str, bool) {
        let distinct = self.stamp != Some(stamp);
        if distinct {
            self.stamp = Some(stamp);
        }
        if recovered {
            self.latched = false;
        }
        if !low {
            self.low_count = 0;
        } else if distinct {
            self.low_count = self.low_count.saturating_add(1);
        }
        let alert = !self.latched && self.low_count >= rule.samples;
        self.latched |= alert;
        (
            if self.latched {
                "Low"
            } else if low {
                "Confirming"
            } else {
                "Clear"
            },
            alert,
        )
    }
}
fn observed<T>(value: T, score: Option<u16>) -> Observed<T> {
    Observed {
        value,
        confidence: score.map(|v| f32::from(v) / 10000.),
        provider: "replay",
    }
}
impl Input {
    fn card(&self, now: i64, rule: Rule, h: &mut History) -> Result<Card<'_>, Error> {
        let role = match self.role.as_str() {
            "Ally" => Role::Ally,
            "Enemy" => Role::Enemy,
            "Selected" => Role::Selected,
            _ => return Err(Error::InvalidReplay),
        };
        if !crate::events::is_id(&self.id) || self.confidence_bp.is_some_and(|c| c > 10000) {
            return Err(Error::InvalidReplay);
        }
        let stamp = now - i64::from(self.age_ms);
        let mut card = Card {
            id: &self.id,
            role: &self.role,
            age_ms: self.age_ms,
            confidence_bp: None,
            current: None,
            maximum: None,
            percent_bp: None,
            below_one_bp: false,
            source: "",
            trend: "Unknown",
            status: "Unknown",
            alert: false,
            recommendation: None,
            simulation: h.pending.as_ref().map(|_| Trial::Cancelled),
        };
        if self.age_ms >= rule.stale_ms {
            *h = History::default();
            card.status = "Stale";
            return Ok(card);
        }
        let evidence = Evidence {
            entity_id: &self.id,
            role,
            frame_id: now as u64 / 500,
            monotonic_ns: stamp.max(0) as u64 * 1_000_000,
            identity_score_bp: 10000,
            current: self
                .current
                .map(|v| observed(Amount::Exact(v), self.confidence_bp)),
            maximum: self
                .maximum
                .map(|v| observed(Amount::Exact(v), self.confidence_bp)),
            percent: self.percent_bp.map(|v| {
                observed(
                    Number {
                        coefficient: v.into(),
                        scale: 2,
                    },
                    self.confidence_bp,
                )
            }),
            bar_counts: self.bar,
            invalid_range: false,
        };
        let Ok(resolved) = evidence.reconcile(100) else {
            *h = History::default();
            return Ok(card);
        };
        if h.stamp.is_some_and(|last| last > stamp) {
            return Err(Error::InvalidReplay);
        }
        if h.stamp
            .is_some_and(|last| stamp - last > i64::from(rule.stale_ms))
        {
            *h = History::default();
        }
        if h.stamp == Some(stamp)
            && (h.last_hp, h.last_max, h.last_percent, h.last_bar)
                != (self.current, self.maximum, self.percent_bp, self.bar)
        {
            return Err(Error::InvalidReplay);
        }
        h.last_percent = self.percent_bp;
        h.last_bar = self.bar;
        card.current = self.current;
        card.maximum = self.maximum;
        card.confidence_bp = self.confidence_bp;
        if let Some(p) = resolved.percentage {
            card.percent_bp = Some(p.basis_points_floor());
            card.below_one_bp = p.basis_points_floor() == 0 && !p.at_most(0);
            card.source = match p.source {
                Source::ExactPair => "HP ratio",
                Source::DisplayPercent => "Displayed",
                Source::BarEstimate => "Bar estimate",
                Source::AbbreviatedPair => "Approximate",
            };
        }
        if h.last_max == self.maximum && h.stamp != Some(stamp) {
            if let Some((old, new)) = h.last_hp.zip(self.current) {
                card.trend = match new.cmp(&old) {
                    std::cmp::Ordering::Less => "Falling",
                    std::cmp::Ordering::Equal => "Steady",
                    std::cmp::Ordering::Greater => "Rising",
                };
            }
        }
        h.last_hp = self.current;
        h.last_max = self.maximum;
        let thresholds = if rule.percent {
            resolved.percentage.map(|p| {
                (
                    p.at_most(rule.low as u16),
                    u64::from(p.basis_points_floor()) >= rule.low + rule.gap,
                )
            })
        } else {
            self.current
                .map(|v| (v <= rule.low, v >= rule.low + rule.gap))
        };
        if let Some((low, recovered)) = thresholds {
            (card.status, card.alert) = h.update(rule, stamp, low, recovered);
            card.advise(rule, low, stamp, h);
        } else {
            *h = History::default();
            card.status = "No rule input";
        }
        Ok(card)
    }
}
/// One replay per call, 500 ms per tick. The history is never shared across files.
pub fn evaluate(bytes: &[u8]) -> Result<String, Error> {
    if bytes.len() > 4 << 20 {
        return Err(Error::InvalidReplay);
    }
    let Request { rule, replay } =
        serde_json::from_slice(bytes).map_err(|_| Error::InvalidReplay)?;
    if rule.gap == 0
        || rule
            .low
            .checked_add(rule.gap)
            .is_none_or(|v| rule.percent && v > 10000)
        || !(1..=60).contains(&rule.samples)
        || !(500..=60000).contains(&rule.stale_ms)
    {
        return Err(Error::InvalidRule);
    }
    if replay.version != 1 || !(1..=7200).contains(&replay.ticks.len()) {
        return Err(Error::InvalidReplay);
    }
    let mut previous: HashMap<&str, (&str, History)> = HashMap::new();
    let mut result = Vec::new();
    let mut count = 0;
    for (i, tick) in replay.ticks.iter().enumerate() {
        count += tick.len();
        if tick.len() > 32 || count > 16384 {
            return Err(Error::InvalidReplay);
        }
        let mut next = HashMap::new();
        let mut cards = Vec::new();
        for input in tick {
            let mut h = previous
                .remove(input.id.as_str())
                .filter(|(role, _)| *role == input.role)
                .map(|(_, history)| history)
                .unwrap_or_default();
            cards.push(input.card(i as i64 * 500, rule, &mut h)?);
            if next
                .insert(input.id.as_str(), (input.role.as_str(), h))
                .is_some()
            {
                return Err(Error::InvalidReplay);
            }
        }
        previous = next;
        result.push(cards);
    }
    serde_json::to_string(&result).map_err(|_| Error::InvalidReplay)
}
