//! Offline-only PP-OCRv6 Medium adapter. No model discovery or automatic downloads.
#![forbid(unsafe_code)]
#![cfg(feature = "medium")]

use analyzer_core::ocr::{Bounds, Image, Line, OcrError, Provider};
use image::RgbImage;
use oar_ocr::{
    core::config::{OrtExecutionProvider, OrtSessionConfig},
    domain::tasks::TextDetectionConfig,
    prelude::{OAROCR, OAROCRBuilder},
};
use std::path::Path;

pub mod cache;
use cache::FILES;
pub use cache::verify;
mod recovery;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Device {
    Cpu,
    DirectMlWithCpuFallback,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum OpenError {
    Missing(&'static str),
    Integrity(&'static str),
    Runtime,
}

pub struct Medium(OAROCR);
impl Medium {
    pub fn open(root: &Path, device: Device) -> Result<Self, OpenError> {
        verify(root)?;
        let mut config = OrtSessionConfig::new()
            .with_intra_threads(4)
            .with_inter_threads(1);
        if device == Device::DirectMlWithCpuFallback {
            config = config
                .with_memory_pattern(false)
                .with_parallel_execution(false)
                .with_execution_providers(vec![
                    OrtExecutionProvider::DirectML { device_id: Some(0) },
                    OrtExecutionProvider::CPU,
                ]);
        } else {
            config = config.with_execution_providers(vec![OrtExecutionProvider::CPU]);
        }
        let [det, rec, dict] = FILES.map(|(name, _, _)| root.join(name));
        // Match the upstream Medium preset while resolving explicit local paths only.
        OAROCRBuilder::new(det, rec, dict)
            .ort_session(config)
            .recognize_line_images(true)
            .text_detection_config(TextDetectionConfig {
                score_threshold: 0.2,
                box_threshold: 0.45,
                unclip_ratio: 1.4,
                max_candidates: 3000,
                ..Default::default()
            })
            .build()
            .map(Self)
            .map_err(|_| OpenError::Runtime)
    }
}

impl Provider for Medium {
    fn name(&self) -> &'static str {
        "pp-ocrv6-medium"
    }
    fn language(&self) -> &str {
        "mul"
    }
    fn recognize(&mut self, image: &Image<'_>) -> Result<Vec<Line>, OcrError> {
        let mut rgb = RgbImage::new(image.width(), image.height());
        for (src, dst) in image
            .rows()
            .flat_map(|row| row.as_chunks::<4>().0)
            .zip(rgb.pixels_mut())
        {
            *dst = image::Rgb([src[2], src[1], src[0]]);
        }
        let mut pages = self
            .0
            .predict(vec![rgb])
            .map_err(|_| OcrError::RecognitionFailed)?;
        if pages.len() != 1 {
            return Err(OcrError::InvalidOutput);
        }
        let mut lines = Vec::new();
        for region in pages.remove(0).text_regions {
            let Some(text) = region.text.as_deref().filter(|s| !s.trim().is_empty()) else {
                continue;
            };
            let b = region.bounding_box;
            let left = b.x_min();
            let top = b.y_min();
            lines.push(Line {
                text: text.to_owned(),
                confidence: region.confidence,
                bounds: Some(Bounds {
                    left,
                    top,
                    width: b.x_max() - left,
                    height: b.y_max() - top,
                }),
            });
        }
        Ok(lines)
    }
}

/// The preferred engine can switch once to the same model on CPU after a runtime failure.
pub struct Selection {
    pub provider: Box<dyn Provider>,
    pub fallback_reason: Option<OpenError>,
}

/// Prefer the verified Medium pair. A caller must explicitly allow a Windows language
/// fallback. Never retry an empty or uncertain reading with a different provider.
pub fn open_preferred(
    root: &Path,
    fallback_language: Option<&str>,
) -> Result<Selection, OpenError> {
    match recovery::open(root) {
        Ok((engine, fallback_reason)) => Ok(Selection {
            provider: Box::new(engine),
            fallback_reason,
        }),
        Err(reason) => {
            let tag = fallback_language.ok_or(reason)?;
            let windows = analyzer_windows_ocr::WindowsOcr::open(tag).map_err(|_| reason)?;
            Ok(Selection {
                provider: Box::new(windows),
                fallback_reason: Some(reason),
            })
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn missing_and_wrong_size_weights_are_rejected_before_inference() {
        let root = std::env::temp_dir().join(format!("analyzer-ocr-check-{}", std::process::id()));
        std::fs::create_dir(&root).unwrap();
        let name = FILES[0].0;
        assert_eq!(
            open_preferred(&root, None).err(),
            Some(OpenError::Missing(name))
        );
        std::fs::write(root.join(name), b"not a model").unwrap();
        assert_eq!(verify(&root), Err(OpenError::Integrity(name)));
        std::fs::remove_file(root.join(name)).unwrap();
        std::fs::remove_dir(root).unwrap();
    }
}
