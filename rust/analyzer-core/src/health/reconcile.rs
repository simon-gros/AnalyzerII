//! Same-frame health reconciliation. No cross-entity or previous-frame fallback.
use super::{Amount, Evidence, Number};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Source {
    ExactPair,
    DisplayPercent,
    AbbreviatedPair,
    BarEstimate,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Error {
    InvalidTolerance,
    InvalidRange,
    Disagreement(Source, Source),
    ZeroConflict(Source),
    Missing,
}

/// Exact ratio in basis points, stored as a mixed fraction. Keep the remainder
/// until presentation: even a tiny positive fraction must not compare as zero.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Percentage {
    pub source: Source,
    whole: u16,
    remainder: u64,
    denominator: u64,
}
impl Percentage {
    fn new(source: Source, n: u128, d: u64) -> Result<Self, Error> {
        let denom = u128::from(d);
        if d == 0 || n > 10000 * denom {
            return Err(Error::InvalidRange);
        }
        Ok(Self {
            source,
            whole: (n / denom) as u16,
            remainder: (n % denom) as u64,
            denominator: d,
        })
    }
    fn displayed(n: Number) -> Result<Self, Error> {
        if n.coefficient < 0 || n.scale > 18 {
            return Err(Error::InvalidRange);
        }
        // Convert percentage points to basis points before forming a denominator.
        let value = n.coefficient as u128 * 10u128.pow(2u8.saturating_sub(n.scale).into());
        Self::new(
            Source::DisplayPercent,
            value,
            10u64.pow(n.scale.saturating_sub(2).into()),
        )
    }
    pub fn basis_points_floor(self) -> u16 {
        self.whole
    }
    pub fn at_most(self, bp: u16) -> bool {
        self.whole < bp || (self.whole == bp && self.remainder == 0)
    }
    fn agrees(self, other: Self, tolerance: u16) -> bool {
        let (hi, lo) = if self.whole >= other.whole {
            (self, other)
        } else {
            (other, self)
        };
        // At the integer boundary only the fractional parts decide. Products
        // of two u64 operands fit u128 even at maximum HP and 18 decimal places.
        let gap = hi.whole - lo.whole;
        let a = u128::from(hi.remainder) * u128::from(lo.denominator);
        let b = u128::from(lo.remainder) * u128::from(hi.denominator);
        if tolerance == 0 {
            gap == 0 && a == b
        } else {
            gap < tolerance || (gap == tolerance && a <= b)
        }
    }
}

/// Borrow the original single observation to retain identity, age and confidence.
#[derive(Debug)]
pub struct Resolved<'e, 'id> {
    pub evidence: &'e Evidence<'id>,
    pub percentage: Option<Percentage>,
}
impl Amount {
    fn units(self) -> u64 {
        match self {
            Self::Exact(v) | Self::Abbreviated(v) => v,
        }
    }
}
impl<'id> Evidence<'id> {
    /// Inclusive absolute tolerance in basis points, not a percent of the reading.
    pub fn reconcile(&self, tolerance_bp: u16) -> Result<Resolved<'_, 'id>, Error> {
        if tolerance_bp >= 10000 {
            return Err(Error::InvalidTolerance);
        }
        let current = self.current.map(|v| v.value);
        let maximum = self.maximum.map(|v| v.value);
        if self.invalid_range || maximum.is_some_and(|m| m.units() == 0) {
            return Err(Error::InvalidRange);
        }
        let pair = match (current, maximum) {
            (Some(c), Some(m)) => {
                let source = if matches!((c, m), (Amount::Exact(_), Amount::Exact(_))) {
                    Source::ExactPair
                } else {
                    Source::AbbreviatedPair
                };
                Some(Percentage::new(
                    source,
                    u128::from(c.units()) * 10000,
                    m.units(),
                )?)
            }
            _ => None,
        };
        let text = self
            .percent
            .map(|p| Percentage::displayed(p.value))
            .transpose()?;
        let bar = self
            .bar_counts
            .map(|(hits, total)| {
                Percentage::new(Source::BarEstimate, u128::from(hits) * 10000, total.into())
            })
            .transpose()?;
        let channels = [pair, text, bar];
        for (i, a) in channels.iter().enumerate() {
            if let Some(a) = a {
                for b in channels[..i].iter().flatten() {
                    if !a.agrees(*b, tolerance_bp) {
                        return Err(Error::Disagreement(b.source, a.source));
                    }
                }
            }
        }
        // Do not accept an OCR zero against positive evidence, even inside tolerance.
        if current == Some(Amount::Exact(0)) {
            for other in [text, bar].into_iter().flatten() {
                if !other.at_most(0) {
                    return Err(Error::ZeroConflict(other.source));
                }
            }
        }
        let percentage = pair
            .filter(|p| p.source == Source::ExactPair)
            .or(text)
            .or(pair)
            .or(bar);
        if current.is_none() && percentage.is_none() {
            return Err(Error::Missing);
        }
        Ok(Resolved {
            evidence: self,
            percentage,
        })
    }
}
