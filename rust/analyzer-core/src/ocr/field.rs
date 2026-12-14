//! Guarded single-fragment OCR shared by calibrated numeric and label readers.
use super::{
    Provider,
    region::{Settings, analyze},
};
use crate::{
    frame::{FrameDescriptor, Region},
    pixels::{Anchor, Visible},
};
#[derive(Clone, Copy)]
pub struct Field<'a> {
    pub region: Region,
    pub anchors: &'a [Anchor],
}
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Observed<T> {
    pub value: T,
    pub confidence: Option<f32>,
    pub provider: &'static str,
}

impl Field<'_> {
    pub(crate) fn text(
        self,
        f: FrameDescriptor,
        pixels: &[u8],
        provider: &mut dyn Provider,
        settings: Settings<'_>,
        floor_bp: u16,
    ) -> Option<Observed<String>> {
        Visible::check(f, pixels, self.anchors).ok()?;
        let mut a = analyze(
            provider,
            &f,
            pixels,
            self.region,
            Settings {
                keep_text: true,
                ..settings
            },
        )
        .ok()?;
        let [row] = a.rows.as_mut_slice() else {
            return None;
        };
        let [part] = row.as_mut_slice() else {
            return None;
        };
        if part.confidence.unwrap_or(0.) * 10000. < f32::from(floor_bp) {
            return None;
        }
        Some(Observed {
            value: part.text.take()?,
            confidence: part.confidence,
            provider: a.provider,
        })
    }
}
