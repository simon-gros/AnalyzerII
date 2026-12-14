//! Retry a hardware/runtime failure once, never a blank or low-confidence reading.
use crate::{Device, Medium, OpenError};
use analyzer_core::ocr::{Image, Line, OcrError, Provider};
use std::path::Path;

type Engine = Box<dyn Provider>;
type CpuFactory = Box<dyn FnOnce() -> Result<Engine, OpenError>>;

pub(crate) struct Recovering {
    active: Engine,
    cpu: Option<CpuFactory>,
    on_cpu: bool,
}

pub(crate) fn open(root: &Path) -> Result<(Recovering, Option<OpenError>), OpenError> {
    let cache = root.to_owned();
    let cpu: CpuFactory = Box::new(move || Ok(Box::new(Medium::open(&cache, Device::Cpu)?)));
    start(
        Medium::open(root, Device::DirectMlWithCpuFallback).map(|p| Box::new(p) as Engine),
        cpu,
    )
}

fn start(
    primary: Result<Engine, OpenError>,
    cpu: CpuFactory,
) -> Result<(Recovering, Option<OpenError>), OpenError> {
    match primary {
        Ok(active) => Ok((
            Recovering {
                active,
                cpu: Some(cpu),
                on_cpu: false,
            },
            None,
        )),
        Err(OpenError::Runtime) => Ok((
            Recovering {
                active: cpu()?,
                cpu: None,
                on_cpu: true,
            },
            Some(OpenError::Runtime),
        )),
        Err(error) => Err(error),
    }
}

impl Provider for Recovering {
    fn name(&self) -> &'static str {
        if self.on_cpu {
            "pp-ocrv6-medium-cpu"
        } else {
            self.active.name()
        }
    }
    fn language(&self) -> &str {
        self.active.language()
    }
    fn recognize(&mut self, image: &Image<'_>) -> Result<Vec<Line>, OcrError> {
        let result = self.active.recognize(image);
        if !matches!(result, Err(OcrError::RecognitionFailed)) {
            return result;
        }
        let Some(open_cpu) = self.cpu.take() else {
            return result;
        };
        self.active = open_cpu().map_err(|_| OcrError::Unavailable)?;
        self.on_cpu = true;
        self.active.recognize(image)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use analyzer_core::{
        frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region},
        ocr::read,
    };
    struct Fake(Option<OcrError>);
    impl Provider for Fake {
        fn name(&self) -> &'static str {
            "primary"
        }
        fn language(&self) -> &str {
            "mul"
        }
        fn recognize(&mut self, _: &Image<'_>) -> Result<Vec<Line>, OcrError> {
            self.0.map_or_else(|| Ok(vec![]), Err)
        }
    }
    fn run(engine: &mut Recovering) -> Result<&'static str, OcrError> {
        let frame = FrameDescriptor {
            width: 1,
            height: 1,
            stride_bytes: 4,
            format: PIXEL_FORMAT_BGRA8,
            ..Default::default()
        };
        read(
            engine,
            &frame,
            &[0; 4],
            Region {
                x: 0,
                y: 0,
                width: 1,
                height: 1,
            },
        )
        .map(|r| r.provider)
    }
    #[test]
    fn startup_runtime_failure_uses_cpu_but_integrity_failure_does_not() {
        let (mut engine, reason) = start(
            Err(OpenError::Runtime),
            Box::new(|| Ok(Box::new(Fake(None)))),
        )
        .unwrap();
        assert_eq!(reason, Some(OpenError::Runtime));
        assert_eq!(run(&mut engine), Ok("pp-ocrv6-medium-cpu"));
        let error = OpenError::Integrity("model");
        assert_eq!(
            start(Err(error), Box::new(|| panic!("must not load"))).err(),
            Some(error)
        );
    }
    #[test]
    fn inference_failure_switches_once_and_stays_on_cpu() {
        let (mut engine, _) = start(
            Ok(Box::new(Fake(Some(OcrError::RecognitionFailed)))),
            Box::new(|| Ok(Box::new(Fake(None)))),
        )
        .unwrap();
        for _ in 0..2 {
            assert_eq!(run(&mut engine), Ok("pp-ocrv6-medium-cpu"));
        }
        assert!(engine.cpu.is_none());
    }
    #[test]
    fn failed_cpu_open_is_bounded_and_does_not_consume_the_frame() {
        let (mut engine, _) = start(
            Ok(Box::new(Fake(Some(OcrError::RecognitionFailed)))),
            Box::new(|| Err(OpenError::Runtime)),
        )
        .unwrap();
        let frame = FrameDescriptor {
            width: 1,
            height: 1,
            stride_bytes: 4,
            format: PIXEL_FORMAT_BGRA8,
            ..Default::default()
        };
        let region = Region {
            x: 0,
            y: 0,
            width: 1,
            height: 1,
        };
        let pixels = [12, 34, 56, 255];
        assert_eq!(
            read(&mut engine, &frame, &pixels, region).err(),
            Some(OcrError::Unavailable)
        );
        assert_eq!(frame.view_region(&pixels, &region).unwrap().data, &pixels);
        assert_eq!(run(&mut engine), Err(OcrError::RecognitionFailed));
        assert!(engine.cpu.is_none());
    }
    #[test]
    fn no_retries_for_blank_or_invalid_output() {
        for error in [
            None,
            Some(OcrError::InvalidOutput),
            Some(OcrError::ImageTooLarge),
        ] {
            let (mut engine, _) = start(
                Ok(Box::new(Fake(error))),
                Box::new(|| panic!("unexpected CPU retry")),
            )
            .unwrap();
            assert_eq!(run(&mut engine).err(), error);
        }
    }
}
