//! Health evidence v1. One guarded frame in, no retained identity or OCR text.
use crate::{
    events::is_id,
    frame::{FrameDescriptor, Region},
    ocr::{
        Provider,
        region::{Number, NumberFormat, Settings, analyze},
    },
    pixels::{Anchor, Color, Template, Visible},
};

pub mod dashboard;
pub mod reconcile;

pub const VERSION: u32 = 1;
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Role {
    Ally,
    Enemy,
    Selected,
}

/// The identity template must discriminate entities, not just identify a shared class icon.
pub struct Identity<'a> {
    pub id: &'a str,
    pub pattern: Template<'a>,
}
#[derive(Clone, Copy)]
pub struct Field<'a> {
    pub region: Region,
    pub anchors: &'a [Anchor],
}
#[derive(Clone, Copy)]
pub enum Format<'a> {
    Pair(Field<'a>),
    Separate {
        current: Field<'a>,
        maximum: Option<Field<'a>>,
    },
}
pub struct Bar<'a> {
    pub field: Field<'a>,
    pub filled: Color,
    pub empty: Color,
    pub mask: Option<&'a [bool]>,
}
pub struct Layout<'a> {
    pub role: Role,
    pub portrait: Field<'a>,
    pub identities: &'a [Identity<'a>],
    pub absent_max_bp: u16,
    pub present_min_bp: u16,
    pub amounts: Option<Format<'a>>,
    pub percent: Option<Field<'a>>,
    pub bar: Option<Bar<'a>>,
    pub settings: Settings<'a>,
    pub confidence_floor_bp: u16,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Amount {
    Exact(u64),
    Abbreviated(u64),
}
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Observed<T> {
    pub value: T,
    pub confidence: Option<f32>,
    pub provider: &'static str,
}
#[derive(Debug, PartialEq)]
pub struct Evidence<'a> {
    pub entity_id: &'a str,
    pub role: Role,
    pub frame_id: u64,
    pub monotonic_ns: u64,
    pub identity_score_bp: u16,
    pub current: Option<Observed<Amount>>,
    pub maximum: Option<Observed<Amount>>,
    /// Decimal percentage points, not a fraction or basis points.
    pub percent: Option<Observed<Number>>,
    /// Matched pixels / selected pixels. Not a measurement of absolute HP.
    pub bar_counts: Option<(u32, u32)>,
    // Preserve impossible ranges even after removing unsafe raw amounts.
    invalid_range: bool,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Error {
    InvalidLayout,
    IdentityUnknown,
}

fn unsigned(s: &str, fmt: NumberFormat) -> Option<Number> {
    let s = s.trim();
    if !s.as_bytes().first()?.is_ascii_digit() {
        return None;
    }
    // Grouped locales may use a nonbreaking space. Never strip arbitrary
    // spaces or combine punctuation and space grouping in one value.
    if let Some(space) = s.chars().find(|c| matches!(c, '\u{a0}' | '\u{202f}')) {
        let separator = match fmt.decimal {
            crate::ocr::region::DecimalMark::Dot => ',',
            crate::ocr::region::DecimalMark::Comma => '.',
        };
        if !fmt.grouped || s.contains(separator) {
            return None;
        }
        return fmt.parse(&s.replace(space, &separator.to_string()));
    }
    fmt.parse(s)
}
fn amount(s: &str, fmt: NumberFormat) -> Option<Amount> {
    let s = s.trim();
    // Only HP may label an amount. The suffix is optional in calibrated HP fields.
    let s = if s
        .as_bytes()
        .last_chunk::<2>()
        .is_some_and(|u| u.eq_ignore_ascii_case(b"HP"))
    {
        s[..s.len() - 2].trim_end()
    } else {
        s
    };
    let power: u32 = match s.as_bytes().last()? {
        b'k' | b'K' => 3,
        b'm' | b'M' => 6,
        b'b' | b'B' => 9,
        _ => 0,
    };
    let body = if power == 0 { s } else { &s[..s.len() - 1] };
    let n = unsigned(body, fmt)?;
    let factor = 10u64.checked_pow(power.checked_sub(u32::from(n.scale))?)?;
    let value = u64::try_from(n.coefficient).ok()?.checked_mul(factor)?;
    Some(if power == 0 {
        Amount::Exact(value)
    } else {
        Amount::Abbreviated(value)
    })
}
fn percent(s: &str, fmt: NumberFormat) -> Option<Number> {
    unsigned(s.trim().strip_suffix('%')?, fmt)
}
fn bar_counts(f: FrameDescriptor, pixels: &[u8], bar: &Bar<'_>) -> Option<(u32, u32)> {
    // Require disjoint RGB tolerance boxes and a known class at every selected pixel.
    let separation = u16::from(bar.filled.tolerance) + u16::from(bar.empty.tolerance);
    if !bar
        .filled
        .rgb
        .iter()
        .zip(bar.empty.rgb)
        .any(|(&a, b)| u16::from(a.abs_diff(b)) > separation)
    {
        return None;
    }
    let view = Visible::check(f, pixels, bar.field.anchors).ok()?;
    let counts = |color| {
        view.coverage(bar.field.region, color, bar.mask)
            .ok()
            .map(|c| c.counts())
    };
    let (hits, total) = counts(bar.filled)?;
    (hits + counts(bar.empty)?.0 == total).then_some((hits, total))
}
impl<'a> Layout<'a> {
    fn identify(&self, f: FrameDescriptor, pixels: &[u8]) -> Result<(&'a str, u16), Error> {
        if self.confidence_floor_bp > 10000
            || self.present_min_bp > 10000
            || self.absent_max_bp >= self.present_min_bp
            || !(1..=64).contains(&self.identities.len())
        {
            return Err(Error::InvalidLayout);
        }
        let view =
            Visible::check(f, pixels, self.portrait.anchors).map_err(|_| Error::IdentityUnknown)?;
        let mut found = None;
        for (i, candidate) in self.identities.iter().enumerate() {
            if !is_id(candidate.id) || self.identities[..i].iter().any(|c| c.id == candidate.id) {
                return Err(Error::InvalidLayout);
            }
            let t = &candidate.pattern;
            let icon = view
                .icon(
                    self.portrait.region,
                    Template {
                        width: t.width,
                        height: t.height,
                        cells: t.cells,
                    },
                    self.absent_max_bp,
                    self.present_min_bp,
                )
                .map_err(|_| Error::InvalidLayout)?;
            match icon.present {
                Some(false) => (),
                Some(true) if found.is_none() && icon.location.is_some() => {
                    found = Some((candidate.id, icon.score_bp))
                }
                _ => return Err(Error::IdentityUnknown),
            }
        }
        found.ok_or(Error::IdentityUnknown)
    }
    /// OCR failures suppress only their field. Identity failures suppress the entire result.
    pub fn read(
        &self,
        f: FrameDescriptor,
        pixels: &[u8],
        provider: &mut dyn Provider,
    ) -> Result<Evidence<'a>, Error> {
        let (entity_id, identity_score_bp) = self.identify(f, pixels)?;
        let mut result = Evidence {
            entity_id,
            identity_score_bp,
            role: self.role,
            frame_id: f.frame_id,
            monotonic_ns: f.monotonic_ns,
            invalid_range: false,
            current: None,
            maximum: None,
            percent: None,
            bar_counts: self.bar.as_ref().and_then(|b| bar_counts(f, pixels, b)),
        };
        let mut text = |field: Field<'_>| {
            Visible::check(f, pixels, field.anchors).ok()?;
            let mut a = analyze(
                provider,
                &f,
                pixels,
                field.region,
                Settings {
                    keep_text: true,
                    ..self.settings
                },
            )
            .ok()?;
            let [row] = a.rows.as_mut_slice() else {
                return None;
            };
            let [part] = row.as_mut_slice() else {
                return None;
            };
            if part.confidence.unwrap_or(0.) * 10000. < f32::from(self.confidence_floor_bp) {
                return None;
            }
            Some(Observed {
                value: part.text.take()?,
                confidence: part.confidence,
                provider: a.provider,
            })
        };
        let fmt = self.settings.numbers;
        let parse = |s: &Observed<String>, body: &str| {
            Some(Observed {
                value: amount(body, fmt)?,
                confidence: s.confidence,
                provider: s.provider,
            })
        };
        match self.amounts {
            Some(Format::Pair(field)) => {
                if let Some(s) = text(field) {
                    if let Some((a, b)) = s.value.split_once('/') {
                        if let (Some(current), Some(maximum)) = (parse(&s, a), parse(&s, b)) {
                            result.current = Some(current);
                            result.maximum = Some(maximum);
                        }
                    }
                }
            }
            Some(Format::Separate { current, maximum }) => {
                result.current = text(current).and_then(|s| parse(&s, &s.value));
                result.maximum = maximum
                    .and_then(&mut text)
                    .and_then(|s| parse(&s, &s.value));
            }
            None => (),
        }
        // Suppress both halves of an impossible pair. Rounded abbreviations are
        // evidence, not exact bounds; leave their reconciliation to the next stage.
        let current = result.current.map(|v| v.value);
        let maximum = result.maximum.map(|v| v.value);
        if matches!(maximum, Some(Amount::Exact(0) | Amount::Abbreviated(0)))
            || matches!((current,maximum),(Some(Amount::Exact(c)),Some(Amount::Exact(m))) if c>m)
        {
            result.invalid_range = true;
            result.current = None;
            result.maximum = None;
        }
        result.percent = self.percent.and_then(text).and_then(|s| {
            Some(Observed {
                value: percent(&s.value, fmt)?,
                confidence: s.confidence,
                provider: s.provider,
            })
        });
        if result.percent.is_some_and(|p| {
            i128::from(p.value.coefficient) > 100 * 10i128.pow(p.value.scale.into())
        }) {
            result.invalid_range = true;
            result.percent = None;
        }
        Ok(result)
    }
}
#[cfg(test)]
mod tests;
