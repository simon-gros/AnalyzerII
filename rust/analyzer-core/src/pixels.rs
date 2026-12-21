//! Pixel evidence v1. Deterministic, synchronous, borrowed BGRA8; no OCR runtime needed.
use crate::{
    frame::{FrameDescriptor, Region, RegionView},
    ocr::region::{Analysis, Number},
};

pub const VERSION: u32 = 1;
const MAX_COMPARISONS: u64 = 16_777_216;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Error {
    InvalidView,
    InvalidMask,
    InvalidTemplate,
    InvalidThreshold,
    WorkLimit,
    Occluded,
    MissingText,
    MismatchedSource,
    Disagreement,
}

#[derive(Debug, Clone, Copy)]
pub struct Color {
    pub rgb: [u8; 3],
    pub tolerance: u8,
}
impl Color {
    fn matches(self, bgra: &[u8]) -> bool {
        self.rgb
            .iter()
            .zip(bgra[..3].iter().rev())
            .all(|(&a, &b)| a.abs_diff(b) <= self.tolerance)
    }
}

/// Stable reference pixels in client coordinates. All must match.
#[derive(Clone, Copy)]
pub struct Anchor {
    pub x: i32,
    pub y: i32,
    pub expected: Color,
}

/// Only constructed after validating a nonempty set of visibility anchors.
pub struct Visible<'a> {
    frame: FrameDescriptor,
    pixels: &'a [u8],
}
impl<'a> Visible<'a> {
    pub fn check(
        frame: FrameDescriptor,
        pixels: &'a [u8],
        anchors: &[Anchor],
    ) -> Result<Self, Error> {
        if anchors.is_empty() {
            return Err(Error::InvalidMask);
        }
        let source = Self { frame, pixels };
        for a in anchors {
            let view = source.view(Region {
                x: a.x,
                y: a.y,
                width: 1,
                height: 1,
            })?;
            if !a.expected.matches(view.data) {
                return Err(Error::Occluded);
            }
        }
        Ok(source)
    }
    fn view(&self, r: Region) -> Result<RegionView<'a>, Error> {
        self.frame
            .view_region(self.pixels, &r)
            .ok_or(Error::InvalidView)
    }

    /// Measure a contiguous fill prefix. A masked boundary, a detached island, or no
    /// positive evidence cannot establish a unique endpoint. Never guess zero from absence.
    pub(crate) fn fill_end_bp(
        &self,
        r: Region,
        color: Color,
        dividers: &[u16],
        reverse: bool,
    ) -> Result<Option<u16>, Error> {
        let v = self.view(r)?;
        if v.height != 1 {
            return Err(Error::InvalidView);
        }
        let width = v.width as usize;
        let mut end = 0;
        let mut first_empty = width;
        for offset in 0..width {
            let x = if reverse { width - 1 - offset } else { offset };
            if dividers.binary_search(&(x as u16)).is_ok() {
                continue;
            }
            if color.matches(&v.data[x * 4..][..4]) {
                if first_empty != width {
                    return Err(Error::Disagreement);
                }
                end = offset + 1;
            } else if first_empty == width {
                first_empty = offset;
            }
        }
        if end == 0 {
            return Ok(None);
        }
        if end != first_empty {
            return Err(Error::Disagreement);
        }
        let bp = (end * 10000 / width) as u16;
        // A positive sub-basis-point reading must not be published as empty.
        if bp == 0 {
            return Err(Error::Disagreement);
        }
        Ok(Some(bp))
    }

    /// Fraction of selected pixels matching the color. Optional row-major shape excludes background.
    pub fn coverage(
        &self,
        r: Region,
        color: Color,
        shape: Option<&[bool]>,
    ) -> Result<Coverage, Error> {
        let v = self.view(r)?;
        let width = v.width as usize;
        if shape.is_some_and(|s| s.len() != width * v.height as usize) {
            return Err(Error::InvalidMask);
        }
        let mut matched = 0;
        let mut total = 0;
        for (y, row) in v.data.chunks(v.stride_bytes as usize).enumerate() {
            for (x, p) in row[..width * 4].chunks_exact(4).enumerate() {
                if shape.is_some_and(|s| !s[y * width + x]) {
                    continue;
                }
                total += 1;
                matched += u32::from(color.matches(p));
            }
        }
        if total == 0 {
            return Err(Error::InvalidMask);
        }
        Ok(Coverage {
            frame_id: self.frame.frame_id,
            monotonic_ns: self.frame.monotonic_ns,
            matched,
            total,
        })
    }

    /// Scan a small calibrated ROI. None in the template is a wildcard.
    pub fn icon(
        &self,
        r: Region,
        t: Template<'_>,
        absent_max: u16,
        present_min: u16,
    ) -> Result<Icon, Error> {
        if absent_max >= present_min || present_min > 10000 {
            return Err(Error::InvalidThreshold);
        }
        let v = self.view(r)?;
        if t.width == 0
            || t.height == 0
            || t.width > v.width
            || t.height > v.height
            || t.cells.len() != (t.width * t.height) as usize
        {
            return Err(Error::InvalidTemplate);
        }
        let nx = v.width - t.width + 1;
        let ny = v.height - t.height + 1;
        if u64::from(nx) * u64::from(ny) * t.cells.len() as u64 > MAX_COMPARISONS {
            return Err(Error::WorkLimit);
        }
        let count = t.cells.iter().flatten().count() as u64;
        if count == 0 {
            return Err(Error::InvalidTemplate);
        }
        let mut best = 0;
        let mut location = None;
        for y in 0..ny {
            for x in 0..nx {
                let mut hits = 0u64;
                for (dy, row) in t.cells.chunks_exact(t.width as usize).enumerate() {
                    let start = (y as usize + dy) * v.stride_bytes as usize + x as usize * 4;
                    for (expected, pixel) in row.iter().zip(v.data[start..].chunks_exact(4)) {
                        hits += u64::from(expected.is_some_and(|c| c.matches(pixel)));
                    }
                }
                if hits > best {
                    best = hits;
                    location = Some(Region {
                        x: r.x + x as i32,
                        y: r.y + y as i32,
                        width: t.width as i32,
                        height: t.height as i32,
                    });
                } else if hits == best {
                    location = None;
                }
            }
        }
        let scaled = best * 10000;
        let present = if scaled >= u64::from(present_min) * count {
            Some(true)
        } else if scaled <= u64::from(absent_max) * count {
            Some(false)
        } else {
            None
        };
        Ok(Icon {
            present,
            score_bp: (scaled / count) as u16,
            location: location.filter(|_| present == Some(true)),
        })
    }
}

pub struct Template<'a> {
    pub width: u32,
    pub height: u32,
    pub cells: &'a [Option<Color>],
}
#[derive(Debug, PartialEq, Eq)]
pub struct Icon {
    pub present: Option<bool>,
    pub score_bp: u16,
    /// Unique positive maximum only, in client coordinates.
    pub location: Option<Region>,
}

#[derive(Debug, PartialEq, Eq)]
pub struct Coverage {
    frame_id: u64,
    monotonic_ns: u64,
    matched: u32,
    total: u32,
}
impl Coverage {
    pub fn counts(&self) -> (u32, u32) {
        (self.matched, self.total)
    }
    pub fn basis_points(&self) -> u16 {
        (u64::from(self.matched) * 10000 / u64::from(self.total)) as u16
    }

    /// Compare a 0..100 OCR field with the fill fraction, without rounding either side.
    /// Callers must pair regions from the same capture stream and calibrated layout.
    pub fn confirm_percent(
        &self,
        text: Option<&Analysis>,
        expected: Region,
        tolerance_bp: u16,
    ) -> Result<Number, Error> {
        if tolerance_bp >= 10000 {
            return Err(Error::InvalidThreshold);
        }
        let text = text.ok_or(Error::MissingText)?;
        if (self.frame_id, self.monotonic_ns, expected)
            != (text.frame_id, text.monotonic_ns, text.region)
        {
            return Err(Error::MismatchedSource);
        }
        let value = text.single_number().ok_or(Error::MissingText)?;
        if value.scale > 18 || value.coefficient < 0 {
            return Err(Error::Disagreement);
        }
        let unit = 10u128.pow(value.scale.into());
        let n = value.coefficient as u128;
        let denom = unit * u128::from(self.total);
        if n > 100 * unit
            || (n * 100 * u128::from(self.total)).abs_diff(u128::from(self.matched) * 10000 * unit)
                > u128::from(tolerance_bp) * denom
        {
            return Err(Error::Disagreement);
        }
        Ok(value)
    }
}
#[cfg(test)]
mod tests;
