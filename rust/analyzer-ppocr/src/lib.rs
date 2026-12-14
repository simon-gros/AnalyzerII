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
use sha2::{Digest, Sha256};
use std::{fs::File, io, path::Path};

// oar-ocr-core 0.11.2 registry. Pin both models and the matching vocabulary.
const FILES: [(&str, u64, &str); 3] = [
    (
        "pp-ocrv6_medium_det.onnx",
        62032837,
        "eb13b44b25bb36f89528b68720af8a61d9cf381176107f465db1757b65d086e1",
    ),
    (
        "pp-ocrv6_medium_rec.onnx",
        76554979,
        "9c09abf0957f7968c7586464b7397b84ad2387a0497a351af40e9acc71b673ba",
    ),
    (
        "ppocrv6_dict.txt",
        74947,
        "b5f2bfe2bdd9448429e3e82b51c789775d9b42f2403d082b00662eb77e401c5d",
    ),
];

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

pub fn verify(root: &Path) -> Result<(), OpenError> {
    for (name, size, expected) in FILES {
        let mut file = File::open(root.join(name)).map_err(|_| OpenError::Missing(name))?;
        let meta = file.metadata().map_err(|_| OpenError::Missing(name))?;
        if !meta.is_file() || meta.len() != size {
            return Err(OpenError::Integrity(name));
        }
        let mut hash = Sha256::new();
        io::copy(&mut file, &mut hash).map_err(|_| OpenError::Missing(name))?;
        if format!("{:x}", hash.finalize()) != expected {
            return Err(OpenError::Integrity(name));
        }
    }
    Ok(())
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

/// The selected provider remains fixed for the session. A fallback is always observable.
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
    match Medium::open(root, Device::DirectMlWithCpuFallback) {
        Ok(engine) => Ok(Selection {
            provider: Box::new(engine),
            fallback_reason: None,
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
