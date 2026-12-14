//! Cooldown recognition v1. One immutable calibration and one stream per recognizer.
use super::{Error, Freshness, NS_PER_MS, Observation, Snapshot, State, Tracker};
use crate::{
    frame::{FrameDescriptor, Region},
    ocr::region::Analysis,
    pixels::{Anchor, Template, Visible},
};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Cast {
    Idle,
    Casting,
    Channeling,
}

/// One mutually exclusive set. Every state, including idle/clear, needs positive evidence.
pub struct Panel<'a, T> {
    pub region: Region,
    pub anchors: &'a [Anchor],
    pub patterns: &'a [(T, Template<'a>)],
    pub absent_max_bp: u16,
    pub present_min_bp: u16,
}
impl<T: Copy> Panel<'_, T> {
    fn read(&self, f: FrameDescriptor, pixels: &[u8], floor: u16) -> Option<(T, u16)> {
        let view = Visible::check(f, pixels, self.anchors).ok()?;
        let mut hit = None;
        for (label, t) in self.patterns {
            let icon = view
                .icon(
                    self.region,
                    Template {
                        width: t.width,
                        height: t.height,
                        cells: t.cells,
                    },
                    self.absent_max_bp,
                    self.present_min_bp,
                )
                .ok()?;
            if icon.present? {
                if hit.is_some() || icon.location.is_none() || icon.score_bp < floor {
                    return None;
                }
                hit = Some((*label, icon.score_bp));
            }
        }
        hit
    }
}

pub struct Layout<'a> {
    pub local: Panel<'a, State>,
    /// true = shared lockout; false = explicitly clear.
    pub shared: Panel<'a, bool>,
    /// true = sufficient; false = insufficient.
    pub resources: Panel<'a, bool>,
    pub cast: Panel<'a, Cast>,
    /// Local timer in decimal seconds. None selects icon-only recognition.
    pub overlay: Option<Region>,
}
#[derive(Default, Debug, Clone, Copy, PartialEq, Eq)]
pub struct Context {
    pub shared_cooldown: Option<bool>,
    pub resources_available: Option<bool>,
    pub cast: Option<Cast>,
}
impl Context {
    fn confirm(self, old: Self) -> Self {
        fn same<T: PartialEq>(a: Option<T>, b: Option<T>) -> Option<T> {
            a.filter(|v| Some(v) == b.as_ref())
        }
        Self {
            shared_cooldown: same(self.shared_cooldown, old.shared_cooldown),
            resources_available: same(self.resources_available, old.resources_available),
            cast: same(self.cast, old.cast),
        }
    }
}
#[derive(Debug)]
pub struct Reading<'a> {
    pub local: Snapshot<'a>,
    pub context: Context,
}
impl Reading<'_> {
    /// Display only. Unknown context never implies an unobstructed ability.
    pub fn ready_now(&self) -> bool {
        self.local.current == State::Ready
            && self.context.shared_cooldown == Some(false)
            && self.context.resources_available == Some(true)
            && self.context.cast == Some(Cast::Idle)
    }
}

// Possible deadlines for a rounded display. Intersect across the entire run, not
// just adjacent samples: a frozen number must eventually lose confirmation.
#[derive(Clone, Copy)]
struct Window {
    start: u128,
    end: u128,
}
impl Window {
    fn intersect(self, b: Self) -> Option<Self> {
        let start = self.start.max(b.start);
        let end = self.end.min(b.end);
        (start < end).then_some(Self { start, end })
    }
}
#[derive(Clone, Copy)]
struct Candidate {
    reading: Observation,
    deadline: Option<Window>,
}
impl Candidate {
    fn confirm(&mut self, old: Self) -> Option<Observation> {
        if self.reading.state != old.reading.state {
            return None;
        }
        match (self.deadline, old.deadline) {
            (None, None) => (),
            (Some(a), Some(b)) => {
                if self.reading.remaining_ms > old.reading.remaining_ms {
                    return None;
                }
                let Some(overlap) = a.intersect(b) else {
                    // A frozen digit is not a new timer every other frame.
                    if self.reading.remaining_ms == old.reading.remaining_ms {
                        self.deadline = Some(b);
                    }
                    return None;
                };
                self.deadline = Some(overlap);
            }
            _ => return None,
        }
        Some(Observation {
            confidence_bp: self.reading.confidence_bp.min(old.reading.confidence_bp),
            ..self.reading
        })
    }
}
impl Layout<'_> {
    fn candidate(
        &self,
        f: FrameDescriptor,
        pixels: &[u8],
        text: Option<&Analysis>,
        floor: u16,
    ) -> Option<Candidate> {
        let (state, score) = self.local.read(f, pixels, floor)?;
        if state == State::Unknown {
            return None;
        }
        let mut c = Candidate {
            reading: Observation {
                state,
                confidence_bp: Some(score),
                remaining_ms: None,
            },
            deadline: None,
        };
        let Some(region) = self.overlay else {
            return Some(c);
        };
        let a = text?;
        if (a.frame_id, a.monotonic_ns, a.region) != (f.frame_id, f.monotonic_ns, region)
            || region.validate(f.width, f.height).is_err()
        {
            return None;
        }
        if a.rows.is_empty() {
            return (state != State::Cooldown).then_some(c);
        }
        if !matches!(state, State::Cooldown | State::Active) {
            return None;
        }
        let n = a.single_number()?;
        let unit = 10u32.checked_pow(3u32.checked_sub(n.scale.into())?)?;
        let ms = u32::try_from(n.coefficient).ok()?.checked_mul(unit)?;
        if ms == 0 {
            return None;
        }
        let confidence = a.rows[0][0].confidence;
        if confidence.is_some_and(|v| !(0.0..=1.0).contains(&v)) {
            return None;
        }
        let bp = confidence.map(|v| (v * 10000.) as u16);
        if bp.unwrap_or(0) < floor {
            return None;
        }
        c.reading.confidence_bp = bp.map(|b| b.min(score));
        c.reading.remaining_ms = Some(ms);
        let end = u128::from(f.monotonic_ns) + u128::from(ms) * u128::from(NS_PER_MS);
        c.deadline = Some(Window {
            start: end - u128::from(unit) * u128::from(NS_PER_MS),
            end,
        });
        Some(c)
    }
}

pub struct Recognizer<'a> {
    layout: Layout<'a>,
    tracker: Tracker,
    previous: Option<Candidate>,
    raw: Context,
    confirmed: Context,
}
impl<'a> Recognizer<'a> {
    pub fn new(
        id: &str,
        floor_bp: u16,
        stale_after_ms: u32,
        layout: Layout<'a>,
    ) -> Result<Self, Error> {
        Ok(Self {
            tracker: Tracker::new(id, floor_bp, stale_after_ms)?,
            layout,
            previous: None,
            raw: Context::default(),
            confirmed: Context::default(),
        })
    }
    pub fn observe(
        &mut self,
        f: &FrameDescriptor,
        pixels: &[u8],
        text: Option<&Analysis>,
    ) -> Result<(), Error> {
        let continuous = if let Some((old, _)) = &self.tracker.last {
            f.check_order(old).map_err(Error::Order)?;
            let gap = f.monotonic_ns - old.monotonic_ns;
            gap > 0
                && gap < self.tracker.stale_ns
                && f.frame_id - old.frame_id == 1
                && (f.width, f.height) == (old.width, old.height)
        } else {
            false
        };
        let floor = self.tracker.floor_bp;
        let mut next = self.layout.candidate(*f, pixels, text, floor);
        let raw = Context {
            shared_cooldown: self.layout.shared.read(*f, pixels, floor).map(|p| p.0),
            resources_available: self.layout.resources.read(*f, pixels, floor).map(|p| p.0),
            cast: self.layout.cast.read(*f, pixels, floor).map(|p| p.0),
        };
        let confirmed = next
            .as_mut()
            .zip(self.previous)
            .filter(|_| continuous)
            .and_then(|(new, old)| new.confirm(old));
        self.tracker.observe(
            f,
            confirmed.unwrap_or(Observation {
                state: State::Unknown,
                confidence_bp: None,
                remaining_ms: None,
            }),
        )?;
        self.confirmed = if continuous {
            raw.confirm(self.raw)
        } else {
            Context::default()
        };
        self.raw = raw;
        self.previous = next;
        Ok(())
    }
    pub fn snapshot(&self, now_ns: u64) -> Result<Reading<'_>, Error> {
        let mut local = self.tracker.snapshot(now_ns)?;
        // Repeated rounded displays must not push the original deadline forward.
        if let (Some(ms), Some(window)) = (
            local.estimated_remaining_ms,
            self.previous.and_then(|c| c.deadline),
        ) {
            let left = window
                .end
                .saturating_sub(u128::from(now_ns))
                .div_ceil(u128::from(NS_PER_MS));
            if left == 0 {
                local.current = State::Unknown;
                local.estimated_remaining_ms = None;
            } else {
                local.estimated_remaining_ms = Some(left.min(u128::from(ms)) as u32);
            }
        }
        let context = if local.freshness == Freshness::Fresh {
            self.confirmed
        } else {
            Context::default()
        };
        Ok(Reading { local, context })
    }
}
#[cfg(test)]
#[path = "recognition_tests.rs"]
mod tests;
