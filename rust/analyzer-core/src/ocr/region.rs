//! Region analysis v1. Keep the provider's raw strings transient unless explicitly requested.
use super::{Bounds, Line, OcrError, Provider, Reading, read};
use crate::frame::{FrameDescriptor, MAX_FRAME_DIMENSION, Region};

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub enum DecimalMark {
    #[default]
    Dot,
    Comma,
}

/// Exact decimal: coefficient / 10^scale. No float rounding or implicit OCR repairs.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Number {
    pub coefficient: i64,
    pub scale: u8,
}

#[derive(Clone, Copy, Debug, Default)]
pub struct NumberFormat {
    pub decimal: DecimalMark,
    /// Allow the opposite punctuation only in complete groups of three.
    pub grouped: bool,
}

impl NumberFormat {
    pub fn parse(self, input: &str) -> Option<Number> {
        let input = input.trim();
        let (negative, body) = match input.as_bytes().first()? {
            b'-' => (true, &input[1..]),
            b'+' => (false, &input[1..]),
            _ => (false, input),
        };
        let (point, separator) = match self.decimal {
            DecimalMark::Dot => ('.', ','),
            DecimalMark::Comma => (',', '.'),
        };
        let (integer, fraction) = match body.split_once(point) {
            Some((_, "")) => return None,
            Some(parts) => parts,
            None => (body, ""),
        };
        if integer.is_empty() || fraction.len() > 18 {
            return None;
        }
        if integer.contains(separator) {
            let mut groups = integer.split(separator);
            if !self.grouped
                || !(1..=3).contains(&groups.next()?.len())
                || groups.any(|g| g.len() != 3)
            {
                return None;
            }
        }
        let mut coefficient = 0i64;
        for byte in integer
            .bytes()
            .filter(|&b| b != separator as u8)
            .chain(fraction.bytes())
        {
            if !byte.is_ascii_digit() {
                return None;
            }
            let digit = i64::from(byte - b'0');
            coefficient =
                coefficient
                    .checked_mul(10)?
                    .checked_add(if negative { -digit } else { digit })?;
        }
        Some(Number {
            coefficient,
            scale: fraction.len() as u8,
        })
    }
}

#[derive(Clone, Copy, Debug)]
pub struct Settings<'a> {
    /// Requested provider language tag, e.g. en-US or mul for a multilingual model.
    pub language: Option<&'a str>,
    /// Integer pixel replication for small raster UI glyphs. 1..=4.
    pub scale: u8,
    /// Input black and white points, applied independently to B, G and R.
    pub levels: (u8, u8),
    pub numbers: NumberFormat,
    pub keep_text: bool,
}
impl Default for Settings<'_> {
    fn default() -> Self {
        Self {
            language: None,
            scale: 1,
            levels: (0, 255),
            numbers: NumberFormat::default(),
            keep_text: false,
        }
    }
}

pub struct Fragment {
    /// Original physical client coordinates, even after crop and enlargement.
    pub bounds: Option<Bounds>,
    pub confidence: Option<f32>,
    pub number: Option<Number>,
    pub text: Option<String>,
}

pub struct Analysis {
    pub frame_id: u64,
    pub monotonic_ns: u64,
    pub region: Region,
    pub provider: &'static str,
    pub language: String,
    pub rows: Vec<Vec<Fragment>>,
}

impl Analysis {
    /// Single-value fields must not silently combine columns or ignore competing readings.
    pub fn single_number(&self) -> Option<Number> {
        let [row] = self.rows.as_slice() else {
            return None;
        };
        let [fragment] = row.as_slice() else {
            return None;
        };
        fragment.number
    }
}

pub fn analyze(
    provider: &mut dyn Provider,
    frame: &FrameDescriptor,
    pixels: &[u8],
    region: Region,
    settings: Settings<'_>,
) -> Result<Analysis, OcrError> {
    if settings
        .language
        .is_some_and(|tag| tag.is_empty() || !tag.eq_ignore_ascii_case(provider.language()))
    {
        return Err(OcrError::UnsupportedLanguage);
    }
    let (black, white) = settings.levels;
    if black >= white || !(1..=4).contains(&settings.scale) {
        return Err(OcrError::InvalidSettings);
    }
    let reading = if settings.scale == 1 && settings.levels == (0, 255) {
        read(provider, frame, pixels, region)?
    } else {
        transformed(provider, frame, pixels, region, settings)?
    };
    Ok(group(reading, region, settings))
}

fn transformed(
    provider: &mut dyn Provider,
    frame: &FrameDescriptor,
    pixels: &[u8],
    region: Region,
    settings: Settings<'_>,
) -> Result<Reading, OcrError> {
    frame
        .validate(pixels.len() as u64)
        .map_err(OcrError::Frame)?;
    region
        .validate(frame.width, frame.height)
        .map_err(OcrError::Region)?;
    let view = frame
        .view_region(pixels, &region)
        .ok_or(OcrError::InvalidOutput)?;
    let scale = u32::from(settings.scale);
    let width = view.width * scale;
    let height = view.height * scale;
    let bytes = u64::from(width) * u64::from(height) * 4;
    if width > MAX_FRAME_DIMENSION || height > MAX_FRAME_DIMENSION || bytes > 128 * 1024 * 1024 {
        return Err(OcrError::ImageTooLarge);
    }
    let (black, white) = settings.levels;
    let range = u32::from(white - black);
    let lut: [u8; 256] = std::array::from_fn(|i| {
        let v = (i as u8).clamp(black, white) - black;
        ((u32::from(v) * 255 + range / 2) / range) as u8
    });
    let mut buffer = Vec::new();
    buffer
        .try_reserve_exact(bytes as usize)
        .map_err(|_| OcrError::ImageTooLarge)?;
    for row in super::Image(view).rows() {
        let start = buffer.len();
        for p in row.chunks_exact(4) {
            let pixel = [
                lut[p[0] as usize],
                lut[p[1] as usize],
                lut[p[2] as usize],
                p[3],
            ];
            for _ in 0..scale {
                buffer.extend_from_slice(&pixel);
            }
        }
        let end = buffer.len();
        for _ in 1..scale {
            buffer.extend_from_within(start..end);
        }
    }
    let enlarged = FrameDescriptor {
        width,
        height,
        stride_bytes: width * 4,
        ..*frame
    };
    read(
        provider,
        &enlarged,
        &buffer,
        Region {
            x: 0,
            y: 0,
            width: width as i32,
            height: height as i32,
        },
    )
}

fn group(mut reading: Reading, region: Region, settings: Settings<'_>) -> Analysis {
    // Use fixed row anchors so a tall overlapping fragment cannot bridge two lines.
    reading.lines.sort_by(|a, b| match (a.bounds, b.bounds) {
        (Some(a), Some(b)) => a.top.total_cmp(&b.top).then(a.left.total_cmp(&b.left)),
        _ => b.bounds.is_some().cmp(&a.bounds.is_some()),
    });
    let mut rows: Vec<Vec<Fragment>> = Vec::new();
    let factor = f32::from(settings.scale);
    for Line {
        text,
        bounds,
        confidence,
    } in reading.lines
    {
        let bounds = bounds.map(|b| Bounds {
            left: region.x as f32 + b.left / factor,
            top: region.y as f32 + b.top / factor,
            width: b.width / factor,
            height: b.height / factor,
        });
        let fragment = Fragment {
            number: settings.numbers.parse(&text),
            text: settings.keep_text.then_some(text),
            bounds,
            confidence,
        };
        let matching = rows.last_mut().filter(|row| {
            let Some((a, b)) = row[0].bounds.zip(bounds) else {
                return false;
            };
            let overlap = (a.top + a.height).min(b.top + b.height) - a.top.max(b.top);
            overlap >= 0.5 * a.height.max(b.height)
        });
        match matching {
            Some(row) => row.push(fragment),
            None => rows.push(vec![fragment]),
        }
    }
    for row in &mut rows {
        row.sort_by(|a, b| {
            a.bounds
                .zip(b.bounds)
                .map_or(std::cmp::Ordering::Equal, |(a, b)| {
                    a.left.total_cmp(&b.left)
                })
        });
    }
    Analysis {
        frame_id: reading.frame_id,
        monotonic_ns: reading.monotonic_ns,
        region,
        provider: reading.provider,
        language: reading.language,
        rows,
    }
}

#[cfg(test)]
mod tests;
