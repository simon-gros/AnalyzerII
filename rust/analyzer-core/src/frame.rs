//! Frame and region contract (P01.01). See docs/FRAME_CONTRACT.md.
//!
//! Mirrors `include/analyzer/frame.hpp`; both implementations are checked against
//! `tests/fixtures/frame_contract.tsv`.

pub const FRAME_CONTRACT_VERSION: u32 = 1;
pub const PIXEL_FORMAT_BGRA8: u32 = 1;
pub const BYTES_PER_PIXEL_BGRA8: u32 = 4;
pub const MAX_FRAME_DIMENSION: u32 = 16_384;
pub const MAX_FRAME_BYTES: u64 = 1 << 30;

/// One captured frame. Pixels are physical client pixels, rows top-down; the buffer is
/// passed separately and owned by the producer.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct FrameDescriptor {
    /// Strictly increasing per source.
    pub frame_id: u64,
    /// Capture time on a monotonic clock, never wall time.
    pub monotonic_ns: u64,
    pub width: u32,
    pub height: u32,
    /// Bytes from the start of one row to the next.
    pub stride_bytes: u32,
    /// Raw format code; only `PIXEL_FORMAT_BGRA8` is supported.
    pub format: u32,
}

/// Rectangle in frame pixel coordinates. Signed so that invalid values from configuration
/// or arithmetic stay visible and are rejected instead of wrapping.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Region {
    pub x: i32,
    pub y: i32,
    pub width: i32,
    pub height: i32,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u32)]
pub enum FrameError {
    UnsupportedFormat = 1,
    EmptyDimensions,
    DimensionsTooLarge,
    StrideTooSmall,
    StrideMisaligned,
    FrameTooLarge,
    BufferTooSmall,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u32)]
pub enum RegionError {
    NegativeOrigin = 1,
    EmptySize,
    OutOfBounds,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u32)]
pub enum OrderError {
    FrameIdNotIncreasing = 1,
    TimestampRegressed,
}

impl FrameError {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::UnsupportedFormat => "unsupported_format",
            Self::EmptyDimensions => "empty_dimensions",
            Self::DimensionsTooLarge => "dimensions_too_large",
            Self::StrideTooSmall => "stride_too_small",
            Self::StrideMisaligned => "stride_misaligned",
            Self::FrameTooLarge => "frame_too_large",
            Self::BufferTooSmall => "buffer_too_small",
        }
    }
}

impl RegionError {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::NegativeOrigin => "negative_origin",
            Self::EmptySize => "empty_size",
            Self::OutOfBounds => "out_of_bounds",
        }
    }
}

impl OrderError {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::FrameIdNotIncreasing => "frame_id_not_increasing",
            Self::TimestampRegressed => "timestamp_regressed",
        }
    }
}

/// Borrowed view of a region's pixels.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct RegionView<'a> {
    /// From the region's first pixel to its last; rows are `stride_bytes` apart.
    pub data: &'a [u8],
    pub width: u32,
    pub height: u32,
    pub stride_bytes: u32,
}

impl FrameDescriptor {
    /// Bytes a valid frame occupies: `stride_bytes * height` (the last row includes its padding).
    pub fn required_bytes(&self) -> u64 {
        u64::from(self.stride_bytes) * u64::from(self.height)
    }

    /// Checks the descriptor and that `buffer_bytes` holds the whole frame. Larger buffers are allowed.
    pub fn validate(&self, buffer_bytes: u64) -> Result<(), FrameError> {
        if self.format != PIXEL_FORMAT_BGRA8 {
            return Err(FrameError::UnsupportedFormat);
        }
        if self.width == 0 || self.height == 0 {
            return Err(FrameError::EmptyDimensions);
        }
        if self.width > MAX_FRAME_DIMENSION || self.height > MAX_FRAME_DIMENSION {
            return Err(FrameError::DimensionsTooLarge);
        }
        if u64::from(self.stride_bytes) < u64::from(self.width) * u64::from(BYTES_PER_PIXEL_BGRA8) {
            return Err(FrameError::StrideTooSmall);
        }
        if self.stride_bytes % BYTES_PER_PIXEL_BGRA8 != 0 {
            return Err(FrameError::StrideMisaligned);
        }
        let required = self.required_bytes();
        if required > MAX_FRAME_BYTES {
            return Err(FrameError::FrameTooLarge);
        }
        if buffer_bytes < required {
            return Err(FrameError::BufferTooSmall);
        }
        Ok(())
    }

    /// Checks that `self` may follow `previous` from the same source.
    pub fn check_order(&self, previous: &FrameDescriptor) -> Result<(), OrderError> {
        if self.frame_id <= previous.frame_id {
            return Err(OrderError::FrameIdNotIncreasing);
        }
        if self.monotonic_ns < previous.monotonic_ns {
            return Err(OrderError::TimestampRegressed);
        }
        Ok(())
    }

    /// Returns a view only when both the frame and the region validate.
    pub fn view_region<'a>(&self, pixels: &'a [u8], region: &Region) -> Option<RegionView<'a>> {
        self.validate(pixels.len() as u64).ok()?;
        region.validate(self.width, self.height).ok()?;
        // All values are bounded by MAX_FRAME_BYTES after validation.
        let stride = self.stride_bytes as usize;
        let bpp = BYTES_PER_PIXEL_BGRA8 as usize;
        let (x, y) = (region.x as usize, region.y as usize);
        let (w, h) = (region.width as usize, region.height as usize);
        let start = y * stride + x * bpp;
        let end = start + (h - 1) * stride + w * bpp;
        Some(RegionView {
            data: &pixels[start..end],
            width: region.width as u32,
            height: region.height as u32,
            stride_bytes: self.stride_bytes,
        })
    }
}

impl Region {
    /// Checks that the region lies entirely inside a frame of the given size.
    pub fn validate(&self, frame_width: u32, frame_height: u32) -> Result<(), RegionError> {
        if self.x < 0 || self.y < 0 {
            return Err(RegionError::NegativeOrigin);
        }
        if self.width <= 0 || self.height <= 0 {
            return Err(RegionError::EmptySize);
        }
        // Widen before adding so that large values cannot overflow.
        let right = i64::from(self.x) + i64::from(self.width);
        let bottom = i64::from(self.y) + i64::from(self.height);
        if right > i64::from(frame_width) || bottom > i64::from(frame_height) {
            return Err(RegionError::OutOfBounds);
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const CONTRACT: &str = include_str!(concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../tests/fixtures/frame_contract.tsv"
    ));

    fn name<E>(result: Result<(), E>, as_str: fn(E) -> &'static str) -> &'static str {
        result.map_or_else(as_str, |()| "ok")
    }

    #[test]
    fn matches_shared_contract() {
        let mut cases = 0;
        let mut failures = Vec::new();
        for line in CONTRACT.lines() {
            if line.is_empty() || line.starts_with('#') {
                continue;
            }
            let f: Vec<&str> = line.split('\t').collect();
            let expected = *f.last().expect("non-empty line");
            let actual = match (f[0], f.len()) {
                ("frame", 7) => {
                    let frame = FrameDescriptor {
                        frame_id: 1,
                        monotonic_ns: 0,
                        width: f[1].parse().unwrap(),
                        height: f[2].parse().unwrap(),
                        stride_bytes: f[3].parse().unwrap(),
                        format: f[4].parse().unwrap(),
                    };
                    name(frame.validate(f[5].parse().unwrap()), FrameError::as_str)
                }
                ("region", 8) => {
                    let region = Region {
                        x: f[3].parse().unwrap(),
                        y: f[4].parse().unwrap(),
                        width: f[5].parse().unwrap(),
                        height: f[6].parse().unwrap(),
                    };
                    name(
                        region.validate(f[1].parse().unwrap(), f[2].parse().unwrap()),
                        RegionError::as_str,
                    )
                }
                ("order", 6) => {
                    let previous = FrameDescriptor {
                        frame_id: f[1].parse().unwrap(),
                        monotonic_ns: f[2].parse().unwrap(),
                        ..Default::default()
                    };
                    let next = FrameDescriptor {
                        frame_id: f[3].parse().unwrap(),
                        monotonic_ns: f[4].parse().unwrap(),
                        ..Default::default()
                    };
                    name(next.check_order(&previous), OrderError::as_str)
                }
                _ => panic!("malformed fixture line: {line}"),
            };
            cases += 1;
            if actual != expected {
                failures.push(format!("{line} -> got {actual}"));
            }
        }
        assert!(cases > 0, "contract fixture contained no cases");
        assert!(
            failures.is_empty(),
            "contract mismatches:\n{}",
            failures.join("\n")
        );
    }

    #[test]
    fn region_view_points_at_the_right_pixels() {
        // 4x3 frame with 4 bytes of row padding; byte value = buffer offset.
        let frame = FrameDescriptor {
            frame_id: 7,
            monotonic_ns: 100,
            width: 4,
            height: 3,
            stride_bytes: 20,
            format: PIXEL_FORMAT_BGRA8,
        };
        let pixels: Vec<u8> = (0..frame.required_bytes() as u8).collect();
        let region = Region {
            x: 1,
            y: 2,
            width: 2,
            height: 1,
        };
        let view = frame.view_region(&pixels, &region).expect("valid region");
        assert_eq!(view.data.first(), Some(&44));
        assert_eq!(view.data.last(), Some(&51));
        assert_eq!((view.width, view.height, view.stride_bytes), (2, 1, 20));

        let tall = Region {
            x: 0,
            y: 0,
            width: 1,
            height: 3,
        };
        let view = frame.view_region(&pixels, &tall).expect("valid region");
        assert_eq!(view.data.len(), 2 * 20 + 4);

        let past_edge = Region { x: 3, ..region };
        assert_eq!(frame.view_region(&pixels, &past_edge), None);
        assert_eq!(
            frame.view_region(&pixels[..pixels.len() - 1], &tall),
            None,
            "truncated buffer"
        );
        let bad_format = FrameDescriptor { format: 0, ..frame };
        assert_eq!(bad_format.view_region(&pixels, &tall), None);
    }
}
