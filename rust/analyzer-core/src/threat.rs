//! Threat meter v1. One frame, calibrated columns, no inferred leader or retained OCR strings.
use crate::{
    events::is_id,
    frame::FrameDescriptor,
    ocr::{
        Provider,
        field::{Field, Observed},
        region::{Number, NumberFormat, Settings},
    },
    pixels::{Anchor, Visible},
};

pub mod dashboard;
pub mod simulation;
pub mod tracking;

pub const VERSION: u32 = 1;
#[derive(Debug, Clone, Copy, PartialEq, Eq, serde::Deserialize, serde::Serialize)]
pub enum Basis {
    Leader,
    Threshold,
    Unspecified,
}
#[derive(Debug, Clone, Copy, PartialEq, Eq, serde::Deserialize, serde::Serialize)]
pub enum Relationship {
    SelfUnit,
    Party,
    Other,
}
#[derive(Debug, Clone, Copy, PartialEq, Eq, serde::Deserialize, serde::Serialize)]
pub enum Role {
    Tank,
    Healer,
    Damage,
}

/// Private calibrated labels map to export-safe identifiers. No fuzzy matching.
pub struct Alias<'a> {
    pub label: &'a str,
    pub id: &'a str,
}
#[derive(Clone, Copy)]
pub struct Slot<'a> {
    pub anchors: &'a [Anchor],
    pub label: Field<'a>,
    pub raw: Option<Field<'a>>,
    pub percent: Option<Field<'a>>,
    pub rank: Option<Field<'a>>,
}
pub struct Layout<'a> {
    pub anchors: &'a [Anchor],
    pub slots: &'a [Slot<'a>],
    pub aliases: &'a [Alias<'a>],
    pub basis: Basis,
    pub settings: Settings<'a>,
    pub confidence_floor_bp: u16,
}
#[derive(Debug, PartialEq)]
pub struct Row<'a> {
    /// One-based physical slot, including gaps. Not a rank.
    pub position: u8,
    pub entity: Option<Observed<&'a str>>,
    pub raw: Option<Observed<Number>>,
    pub percent: Option<Observed<Number>>,
    pub rank: Option<Observed<u32>>,
    pub relationship: Option<Relationship>,
    pub role: Option<Role>,
}
#[derive(Debug, PartialEq)]
pub struct Meter<'a> {
    pub frame_id: u64,
    pub monotonic_ns: u64,
    pub basis: Basis,
    pub rows: Vec<Row<'a>>,
}
#[derive(Debug, PartialEq, Eq)]
pub enum Error {
    InvalidLayout,
    Unavailable,
}

fn numeric(text: &str, fmt: NumberFormat) -> Option<Number> {
    let body = text.trim();
    body.as_bytes().first()?.is_ascii_digit().then_some(())?;
    fmt.parse(body)
}
fn percent(text: &str, fmt: NumberFormat, basis: Basis) -> Option<Number> {
    let n = numeric(text.trim().strip_suffix('%')?, fmt)?;
    // Threshold meters may legitimately exceed 100%. Never clamp to leader semantics.
    if basis == Basis::Leader && i128::from(n.coefficient) > 100 * 10i128.pow(n.scale.into()) {
        return None;
    }
    Some(n)
}
fn parse<T>(s: Observed<String>, convert: impl FnOnce(&str) -> Option<T>) -> Option<Observed<T>> {
    Some(Observed {
        value: convert(s.value.trim())?,
        provider: s.provider,
        confidence: s.confidence,
    })
}
impl Layout<'_> {
    fn validate(&self, f: FrameDescriptor) -> Result<(), Error> {
        let valid = |a: &[Anchor]| {
            (1..=64).contains(&a.len())
                && a.iter()
                    .all(|p| p.x >= 0 && p.y >= 0 && p.x < f.width as i32 && p.y < f.height as i32)
        };
        if !valid(self.anchors)
            || !(1..=64).contains(&self.slots.len())
            || self.aliases.len() > 256
            || !(1..=10000).contains(&self.confidence_floor_bp)
            || !(1..=4).contains(&self.settings.scale)
            || self.settings.levels.0 >= self.settings.levels.1
        {
            return Err(Error::InvalidLayout);
        }
        for (i, a) in self.aliases.iter().enumerate() {
            if !is_id(a.id)
                || a.label.is_empty()
                || a.label.len() > 256
                || a.label.trim() != a.label
                || a.label.chars().any(char::is_control)
                || self.aliases[..i].iter().any(|b| b.label == a.label)
            {
                return Err(Error::InvalidLayout);
            }
        }
        let mut bottom = 0;
        for slot in self.slots {
            if !valid(slot.anchors) || (slot.raw.is_none() && slot.percent.is_none()) {
                return Err(Error::InvalidLayout);
            }
            let fields = [Some(slot.label), slot.raw, slot.percent, slot.rank];
            // All columns must intersect a common horizontal scanline.
            let mut common_top = bottom;
            let mut common_end = f.height as i32;
            let mut end = bottom;
            for (i, field) in fields.iter().enumerate() {
                let Some(field) = field else { continue };
                let r = field.region;
                if !valid(field.anchors)
                    || r.validate(f.width, f.height).is_err()
                    || r.y < bottom
                    || fields[..i].iter().flatten().any(|other| {
                        let b = other.region;
                        r.x < b.x + b.width
                            && b.x < r.x + r.width
                            && r.y < b.y + b.height
                            && b.y < r.y + r.height
                    })
                {
                    return Err(Error::InvalidLayout);
                }
                common_top = common_top.max(r.y);
                common_end = common_end.min(r.y + r.height);
                end = end.max(r.y + r.height);
            }
            if common_top >= common_end {
                return Err(Error::InvalidLayout);
            }
            bottom = end;
        }
        Ok(())
    }
}
impl<'a> Layout<'a> {
    pub fn read(
        &self,
        f: FrameDescriptor,
        pixels: &[u8],
        provider: &mut dyn Provider,
    ) -> Result<Meter<'a>, Error> {
        f.validate(pixels.len() as u64)
            .map_err(|_| Error::Unavailable)?;
        self.validate(f)?;
        Visible::check(f, pixels, self.anchors).map_err(|_| Error::Unavailable)?;
        let mut rows = Vec::new();
        let fmt = self.settings.numbers;
        let mut text = |field: Field<'_>| {
            field.text(f, pixels, provider, self.settings, self.confidence_floor_bp)
        };
        for (index, slot) in self.slots.iter().enumerate() {
            if Visible::check(f, pixels, slot.anchors).is_err() {
                continue;
            }
            let entity = text(slot.label).and_then(|s| {
                parse(s, |label| {
                    self.aliases.iter().find(|a| a.label == label).map(|a| a.id)
                })
            });
            let raw = slot
                .raw
                .and_then(&mut text)
                .and_then(|s| parse(s, |v| numeric(v, fmt)));
            let percent = slot
                .percent
                .and_then(&mut text)
                .and_then(|s| parse(s, |v| percent(v, fmt, self.basis)));
            let rank = slot.rank.and_then(&mut text).and_then(|s| {
                parse(s, |v| {
                    v.bytes()
                        .all(|b| b.is_ascii_digit())
                        .then(|| v.parse::<u32>().ok())?
                        .filter(|&n| n > 0)
                })
            });
            rows.push(Row {
                position: (index + 1) as u8,
                entity,
                raw,
                percent,
                rank,
                relationship: None,
                role: None,
            });
        }
        // Clear every occurrence, including the first; aliases can share an ID.
        let mut counts = std::collections::HashMap::new();
        for id in rows.iter().filter_map(|row| row.entity) {
            *counts.entry(id.value).or_insert(0usize) += 1;
        }
        for row in &mut rows {
            row.entity = row.entity.filter(|id| counts[id.value] == 1);
        }
        Ok(Meter {
            frame_id: f.frame_id,
            monotonic_ns: f.monotonic_ns,
            basis: self.basis,
            rows,
        })
    }
}
#[cfg(test)]
mod tests;
