//! Bounded offline threat replay v1. Reuse tracker decisions; never schedule actions.
use super::{
    Basis, Meter, Number, NumberFormat, Observed, Relationship, Role, Row, is_id,
    tracking::{Assignment, Metric, Rule, Tracker, Warning, Watch},
};
use serde::Deserialize;
use serde_json::{Value, json};
use std::cmp::Ordering;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Replay {
    version: u8,
    metric: Metric,
    watch: Watch,
    low: String,
    reset: String,
    min_score_bp: u16,
    stale_ms: u32,
    roster: Vec<Member>,
    ticks: Vec<Tick>,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Member {
    id: String,
    role: Option<Role>,
    relationship: Relationship,
    score_bp: u16,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Tick {
    target: Option<String>,
    age_ms: u32,
    basis: Basis,
    rows: Vec<Reading>,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Reading {
    position: u8,
    rank: Option<u32>,
    id: Option<String>,
    raw: Option<String>,
    percent: Option<String>,
    label_bp: Option<u16>,
    metric_bp: Option<u16>,
}
#[derive(Debug)]
pub struct InvalidReplay;
fn number(s: &str) -> Result<Number, InvalidReplay> {
    if s.len() > 38 || s.trim() != s || !s.starts_with(|c: char| c.is_ascii_digit()) {
        return Err(InvalidReplay);
    }
    NumberFormat::default().parse(s).ok_or(InvalidReplay)
}
fn observed<T>(value: T, bp: Option<u16>) -> Observed<T> {
    Observed {
        value,
        confidence: bp.map(|x| f32::from(x) / 10000.),
        provider: "replay",
    }
}
impl Reading {
    fn row(&self, basis: Basis) -> Result<Row<'_>, InvalidReplay> {
        if !(1..=64).contains(&self.position)
            || self.rank == Some(0)
            || self.id.as_deref().is_some_and(|s| !is_id(s))
            || [self.label_bp, self.metric_bp]
                .into_iter()
                .flatten()
                .any(|v| v > 10000)
        {
            return Err(InvalidReplay);
        }
        let percent = self.percent.as_deref().map(number).transpose()?;
        if basis == Basis::Leader
            && percent.is_some_and(|n| i128::from(n.coefficient) > 100 * 10i128.pow(n.scale.into()))
        {
            return Err(InvalidReplay);
        }
        Ok(Row {
            position: self.position,
            rank: self.rank.map(|n| observed(n, None)),
            entity: self.id.as_deref().map(|s| observed(s, self.label_bp)),
            raw: self
                .raw
                .as_deref()
                .map(number)
                .transpose()?
                .map(|n| observed(n, self.metric_bp)),
            percent: percent.map(|n| observed(n, self.metric_bp)),
            role: None,
            relationship: None,
        })
    }
}
fn frame(t: &Tick, i: usize, tracker: &mut Tracker<'_>) -> Result<Value, InvalidReplay> {
    if t.rows.len() > 64
        || t.rows.windows(2).any(|p| p[0].position >= p[1].position)
        || t.target.as_deref().is_some_and(|s| !is_id(s))
    {
        return Err(InvalidReplay);
    }
    // Offset accommodates observations captured before the first replay tick.
    let now = (u64::from(u32::MAX) + i as u64 * 500) * 1_000_000;
    let meter = Meter {
        frame_id: i as u64,
        monotonic_ns: now - u64::from(t.age_ms) * 1_000_000,
        basis: t.basis,
        rows: t
            .rows
            .iter()
            .map(|r| r.row(t.basis))
            .collect::<Result<_, _>>()?,
    };
    let mut result = json!({"target":t.target,"ageMs":t.age_ms,"basis":t.basis,"rows":[]});
    match tracker.update(now, t.target.as_deref(), Some(meter)) {
        Err(reason) => result["status"] = json!(format!("Unavailable: {reason:?}")),
        Ok(report) => {
            result["status"] = json!(format!("{:?}", report.warning));
            result["tank"] = json!(report.tank);
            if report.warning == Warning::Entered
                && let Some(id) = report.tank
            {
                result["advice"] = json!(match report.rule.watch {
                    Watch::TankMargin =>
                        format!("Low margin: consider defensive support for {id}."),
                    Watch::TankValue => format!("Low threat: review defensive options for {id}."),
                });
            }
            let rows = report
                .meter
                .rows
                .iter()
                .zip(report.associations)
                .zip(&t.rows);
            result["rows"] = Value::Array(
                rows.map(|((row, association), input)| {
                    // Keep original decimal precision; the display must not reconstruct
                    // missing values or substitute a different percentage basis.
                    let chart_value = if association.metric_valid {
                        match report.rule.metric {
                            Metric::Raw => input.raw.as_deref(),
                            Metric::LeaderPercent | Metric::ThresholdPercent => {
                                input.percent.as_deref()
                            }
                        }
                    } else {
                        None
                    };
                    let trend = association.trend.map(|v| match v {
                        Ordering::Greater => "Rising",
                        Ordering::Less => "Falling",
                        Ordering::Equal => "Steady",
                    });
                    json!({
                        "position": row.position, "rank": input.rank, "id": input.id,
                        "role": row.role, "relationship": row.relationship,
                        "scoreBp": association.score_bp, "metricBp": input.metric_bp,
                        "raw": input.raw, "percent": input.percent, "trend": trend,
                        "chartValue": chart_value
                    })
                })
                .collect(),
            );
        }
    }
    Ok(result)
}
pub fn evaluate(bytes: &[u8]) -> Result<String, InvalidReplay> {
    if bytes.len() > 4 << 20 {
        return Err(InvalidReplay);
    }
    let r: Replay = serde_json::from_slice(bytes).map_err(|_| InvalidReplay)?;
    if r.version != 1
        || !(1..=7200).contains(&r.ticks.len())
        || r.roster.len() > 64
        || r.ticks.iter().map(|t| t.rows.len()).sum::<usize>() > 16384
    {
        return Err(InvalidReplay);
    }
    let rule = Rule {
        metric: r.metric,
        watch: r.watch,
        low: number(&r.low)?,
        reset: number(&r.reset)?,
        min_score_bp: r.min_score_bp,
        stale_ns: u64::from(r.stale_ms) * 1_000_000,
    };
    let roster: Vec<_> = r
        .roster
        .iter()
        .map(|m| Assignment {
            id: &m.id,
            role: m.role,
            relationship: m.relationship,
            score_bp: m.score_bp,
        })
        .collect();
    let mut tracker = Tracker::new(&roster, rule).map_err(|_| InvalidReplay)?;
    let frames = r
        .ticks
        .iter()
        .enumerate()
        .map(|(i, t)| frame(t, i, &mut tracker))
        .collect::<Result<Vec<_>, _>>()?;
    Ok(json!({
        "metric": r.metric, "watch": r.watch, "low": r.low, "reset": r.reset,
        "minScoreBp": r.min_score_bp, "frames": frames
    })
    .to_string())
}
