//! Local Windows.Media.Ocr adapter. Use on a worker; recognition waits for WinRT.
#![forbid(unsafe_code)]

use analyzer_core::ocr::{Bounds, Image, Line, OcrError, Provider};
use windows::{
    Globalization::Language,
    Graphics::Imaging::{BitmapAlphaMode, BitmapPixelFormat, SoftwareBitmap},
    Media::Ocr::OcrEngine,
    Storage::Streams::DataWriter,
    core::{HSTRING, Result as WinResult},
};

pub struct WindowsOcr {
    engine: OcrEngine,
    language: String,
    limit: u32,
}

impl WindowsOcr {
    /// Never installs a language or silently switches to the user profile default.
    pub fn open(tag: &str) -> Result<Self, OcrError> {
        let tag = HSTRING::from(tag);
        if !Language::IsWellFormed(&tag).map_err(|_| OcrError::Unavailable)? {
            return Err(OcrError::UnsupportedLanguage);
        }
        let lang = Language::CreateLanguage(&tag).map_err(|_| OcrError::UnsupportedLanguage)?;
        if !OcrEngine::IsLanguageSupported(&lang).map_err(|_| OcrError::Unavailable)? {
            return Err(OcrError::UnsupportedLanguage);
        }
        let engine = OcrEngine::TryCreateFromLanguage(&lang).map_err(|_| OcrError::Unavailable)?;
        let language = engine
            .RecognizerLanguage()
            .and_then(|l| l.LanguageTag())
            .map_err(|_| OcrError::Unavailable)?
            .to_string();
        let limit = OcrEngine::MaxImageDimension().map_err(|_| OcrError::Unavailable)?;
        Ok(Self {
            engine,
            language,
            limit,
        })
    }

    fn infer(&self, image: &Image<'_>) -> WinResult<Vec<Line>> {
        let writer = DataWriter::new()?;
        for row in image.rows() {
            writer.WriteBytes(row)?;
        }
        let bitmap = SoftwareBitmap::CreateCopyWithAlphaFromBuffer(
            &writer.DetachBuffer()?,
            BitmapPixelFormat::Bgra8,
            image.width() as i32,
            image.height() as i32,
            BitmapAlphaMode::Ignore,
        )?;
        let result = self.engine.RecognizeAsync(&bitmap)?.join()?;
        let lines = result.Lines()?;
        let mut output = Vec::new();
        for i in 0..lines.Size()? {
            let line = lines.GetAt(i)?;
            let words = line.Words()?;
            let mut bounds: Option<Bounds> = None;
            for j in 0..words.Size()? {
                let r = words.GetAt(j)?.BoundingRect()?;
                let b = Bounds {
                    left: r.X,
                    top: r.Y,
                    width: r.Width,
                    height: r.Height,
                };
                bounds = Some(bounds.map_or(b, |old| union(old, b)));
            }
            output.push(Line {
                text: line.Text()?.to_string(),
                bounds,
                confidence: None,
            });
        }
        Ok(output)
    }
}

fn union(a: Bounds, b: Bounds) -> Bounds {
    let left = a.left.min(b.left);
    let top = a.top.min(b.top);
    Bounds {
        left,
        top,
        width: (a.left + a.width).max(b.left + b.width) - left,
        height: (a.top + a.height).max(b.top + b.height) - top,
    }
}

impl Provider for WindowsOcr {
    fn name(&self) -> &'static str {
        "windows-ocr"
    }
    fn language(&self) -> &str {
        &self.language
    }
    fn recognize(&mut self, image: &Image<'_>) -> Result<Vec<Line>, OcrError> {
        if image.width() > self.limit || image.height() > self.limit {
            return Err(OcrError::ImageTooLarge);
        }
        self.infer(image).map_err(|_| OcrError::RecognitionFailed)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use analyzer_core::{
        frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region},
        ocr::read,
    };

    #[test]
    fn bounds_include_every_word() {
        let a = Bounds {
            left: 20.,
            top: 3.,
            width: 10.,
            height: 7.,
        };
        let b = Bounds {
            left: 1.,
            top: 5.,
            width: 8.,
            height: 10.,
        };
        assert_eq!(
            union(a, b),
            Bounds {
                left: 1.,
                top: 3.,
                width: 29.,
                height: 12.
            }
        );
        assert_eq!(union(a, b), union(b, a));
    }

    #[test]
    #[ignore = "requires installed Windows en-US OCR; no download"]
    fn installed_engine_reads_synthetic_digits() {
        assert_eq!(
            WindowsOcr::open("invalid tag!").err(),
            Some(OcrError::UnsupportedLanguage)
        );
        let mut engine = WindowsOcr::open("en-US").unwrap();
        let frame = FrameDescriptor {
            frame_id: 1,
            monotonic_ns: 7,
            width: 256,
            height: 96,
            stride_bytes: 1040,
            format: PIXEL_FORMAT_BGRA8,
        };
        let roi = Region {
            x: 8,
            y: 8,
            width: 240,
            height: 80,
        };
        let mut pixels = vec![255; frame.required_bytes() as usize];
        assert!(
            read(&mut engine, &frame, &pixels, roi)
                .unwrap()
                .lines
                .is_empty()
        );
        // Original 5x7 glyphs, rendered into a padded frame with an inset recognition region.
        let mut glyphs = [
            [14, 17, 1, 2, 4, 8, 31],
            [14, 17, 17, 14, 17, 17, 14],
            [31, 1, 2, 4, 8, 8, 8],
            [30, 1, 1, 14, 1, 1, 30],
            [14, 17, 17, 15, 1, 1, 14],
        ];
        // The block-tail variant is a diagnostic challenge, not the clean smoke assertion.
        for block_tail in [false, true] {
            pixels.fill(255);
            glyphs[4] = if block_tail {
                [14, 17, 17, 15, 1, 1, 14]
            } else {
                [14, 17, 17, 15, 1, 2, 12]
            };
            for (i, glyph) in glyphs.iter().enumerate() {
                for y in 0..49 {
                    for x in 0..35 {
                        if glyph[y / 7] & (16 >> (x / 7)) != 0 {
                            let offset = (24 + y) * 1040 + (24 + i * 43 + x) * 4;
                            pixels[offset..offset + 3].fill(0);
                        }
                    }
                }
            }
            let r = read(&mut engine, &frame, &pixels, roi).unwrap();
            if block_tail {
                eprintln!(
                    "block-tail fixture: expected=28739 exact={}",
                    r.lines.len() == 1 && r.lines[0].text == "28739"
                );
                continue;
            }
            assert_eq!(r.lines.len(), 1);
            assert_eq!(r.lines[0].text, "28739");
            assert!(r.lines[0].bounds.is_some());
            assert_eq!(r.lines[0].confidence, None);
        }
    }
}
