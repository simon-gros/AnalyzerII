//! Versioned, synchronous OCR boundary. No capture, logging or model loading here.
use crate::frame::{FrameDescriptor, FrameError, Region, RegionError, RegionView};

pub mod field;
pub mod region;
pub mod service;

pub const OCR_CONTRACT_VERSION: u32 = 1;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum OcrError {
    Frame(FrameError),
    Region(RegionError),
    Unavailable,
    UnsupportedLanguage,
    InvalidSettings,
    ImageTooLarge,
    RecognitionFailed,
    InvalidOutput,
}

/// Validated input. Providers see only active BGRA pixels, never adjacent columns or padding.
pub struct Image<'a>(RegionView<'a>);

impl Image<'_> {
    pub fn width(&self) -> u32 {
        self.0.width
    }
    pub fn height(&self) -> u32 {
        self.0.height
    }
    pub fn rows(&self) -> impl Iterator<Item = &[u8]> {
        self.0
            .data
            .chunks(self.0.stride_bytes as usize)
            .map(|row| &row[..self.width() as usize * 4])
    }
}

/// Bounds in physical pixels relative to the requested image, not the desktop.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Bounds {
    pub left: f32,
    pub top: f32,
    pub width: f32,
    pub height: f32,
}

/// Transient provider output. Deliberately no Debug or Serialize for recognized text.
pub struct Line {
    pub text: String,
    pub bounds: Option<Bounds>,
    pub confidence: Option<f32>,
}

impl Line {
    fn valid(&self, image: &Image<'_>) -> bool {
        !self.text.trim().is_empty()
            && self.confidence.is_none_or(|c| (0.0..=1.0).contains(&c))
            && self.bounds.is_none_or(|b| {
                b.left >= 0.0
                    && b.top >= 0.0
                    && b.width > 0.0
                    && b.height > 0.0
                    && b.left + b.width <= image.width() as f32
                    && b.top + b.height <= image.height() as f32
            })
    }
}

/// One instance per worker. No text is a successful empty vector, not an engine error.
pub trait Provider {
    fn name(&self) -> &'static str;
    fn language(&self) -> &str;
    fn recognize(&mut self, image: &Image<'_>) -> Result<Vec<Line>, OcrError>;
}

pub struct Reading {
    pub frame_id: u64,
    pub monotonic_ns: u64,
    pub region: Region,
    pub provider: &'static str,
    pub language: String,
    pub lines: Vec<Line>,
}

/// Validate before inference and reject malformed output as a whole. Nothing is persisted.
pub fn read(
    provider: &mut dyn Provider,
    frame: &FrameDescriptor,
    pixels: &[u8],
    region: Region,
) -> Result<Reading, OcrError> {
    frame
        .validate(pixels.len() as u64)
        .map_err(OcrError::Frame)?;
    region
        .validate(frame.width, frame.height)
        .map_err(OcrError::Region)?;
    let image = Image(
        frame
            .view_region(pixels, &region)
            .ok_or(OcrError::InvalidOutput)?,
    );
    let lines = provider.recognize(&image)?;
    if !lines.iter().all(|line| line.valid(&image)) {
        return Err(OcrError::InvalidOutput);
    }
    Ok(Reading {
        frame_id: frame.frame_id,
        monotonic_ns: frame.monotonic_ns,
        region,
        provider: provider.name(),
        language: provider.language().to_owned(),
        lines,
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::frame::PIXEL_FORMAT_BGRA8;
    use std::collections::VecDeque;

    const FRAME: FrameDescriptor = FrameDescriptor {
        frame_id: 17,
        monotonic_ns: 900,
        width: 3,
        height: 2,
        stride_bytes: 16,
        format: PIXEL_FORMAT_BGRA8,
    };
    const ROI: Region = Region {
        x: 1,
        y: 0,
        width: 1,
        height: 2,
    };
    const BOX: Bounds = Bounds {
        left: 0.,
        top: 0.,
        width: 1.,
        height: 2.,
    };
    struct Fake(VecDeque<Result<Vec<Line>, OcrError>>);
    impl Provider for Fake {
        fn name(&self) -> &'static str {
            "test-only"
        }
        fn language(&self) -> &str {
            "en-US"
        }
        fn recognize(&mut self, image: &Image<'_>) -> Result<Vec<Line>, OcrError> {
            assert_eq!(
                image.rows().collect::<Vec<_>>(),
                [&[4, 5, 6, 7], &[20, 21, 22, 23]]
            );
            self.0.pop_front().expect("unexpected inference")
        }
    }
    fn pixels() -> Vec<u8> {
        (0..32).collect()
    }
    fn line() -> Line {
        Line {
            text: "0".into(),
            bounds: Some(BOX),
            confidence: None,
        }
    }

    #[test]
    fn cropped_rows_and_provenance() {
        let mut fake = Fake([Ok(vec![line()])].into());
        let r = read(&mut fake, &FRAME, &pixels(), ROI).unwrap();
        assert_eq!((r.frame_id, r.monotonic_ns, r.region), (17, 900, ROI));
        assert_eq!((r.provider, r.language.as_str()), ("test-only", "en-US"));
        assert_eq!(r.lines[0].text, "0");
        assert_eq!(r.lines[0].confidence, None);
        assert_eq!(r.lines[0].bounds, Some(BOX));
    }
    #[test]
    fn invalid_inputs_never_call_provider() {
        let mut fake = Fake(VecDeque::new());
        assert_eq!(
            read(&mut fake, &FRAME, &[0; 31], ROI).err(),
            Some(OcrError::Frame(FrameError::BufferTooSmall))
        );
        assert_eq!(
            read(&mut fake, &FRAME, &pixels(), Region { x: 3, ..ROI }).err(),
            Some(OcrError::Region(RegionError::OutOfBounds))
        );
    }
    #[test]
    fn failure_blank_and_zero_are_distinct() {
        let mut fake = Fake([Err(OcrError::Unavailable), Ok(vec![]), Ok(vec![line()])].into());
        let mut next = || read(&mut fake, &FRAME, &pixels(), ROI);
        assert_eq!(next().err(), Some(OcrError::Unavailable));
        assert!(next().unwrap().lines.is_empty());
        assert_eq!(next().unwrap().lines[0].text, "0");
    }
    #[test]
    fn reject_invalid_lines_even_after_valid_one() {
        for bad in [
            Line {
                confidence: Some(f32::NAN),
                ..line()
            },
            Line {
                confidence: Some(1.1),
                ..line()
            },
            Line {
                text: "  ".into(),
                ..line()
            },
            Line {
                bounds: Some(Bounds { left: 1., ..BOX }),
                ..line()
            },
            Line {
                bounds: Some(Bounds {
                    height: f32::INFINITY,
                    ..BOX
                }),
                ..line()
            },
        ] {
            let mut fake = Fake([Ok(vec![line(), bad])].into());
            assert_eq!(
                read(&mut fake, &FRAME, &pixels(), ROI).err(),
                Some(OcrError::InvalidOutput)
            );
        }
    }
}
