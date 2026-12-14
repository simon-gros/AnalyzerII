# Frame and region contract

Status: version 1 (P01.01). Implemented in C++ (`include/analyzer/frame.hpp`, `src/native/frame.cpp`) and Rust (`rust/analyzer-core/src/frame.rs`). Both are tested against the same cases in `tests/fixtures/frame_contract.tsv`; change the fixture first when the contract changes, and bump the version for incompatible changes.

## Frame descriptor

| Field | Type | Unit / meaning |
| --- | --- | --- |
| `frame_id` | u64 | Identifier, strictly increasing per source. |
| `monotonic_ns` | u64 | Capture time in nanoseconds on a monotonic clock (for example QueryPerformanceCounter). Never wall-clock time; only comparable within one source. |
| `width`, `height` | u32 | Frame size in physical client pixels (DPI-unscaled). |
| `stride_bytes` | u32 | Bytes from the start of one row to the start of the next. May include padding. |
| `format` | u32 | Pixel format code. Only `1` = BGRA8 (8 bits per channel, byte order B, G, R, A) is defined. |

Rows are stored top-down. A frame occupies `stride_bytes * height` bytes, including the padding of the last row. A pixel buffer may be larger than that, never smaller.

## Frame validation

Rules are checked in this order; the first failure is reported.

1. `unsupported_format`: `format` is not BGRA8.
2. `empty_dimensions`: `width` or `height` is 0.
3. `dimensions_too_large`: `width` or `height` exceeds 16384 (the Direct3D 11 texture limit).
4. `stride_too_small`: `stride_bytes` < `width * 4`.
5. `stride_misaligned`: `stride_bytes` is not a multiple of 4.
6. `frame_too_large`: `stride_bytes * height` exceeds 1 GiB.
7. `buffer_too_small`: the buffer holds fewer than `stride_bytes * height` bytes (truncated frame).

All size arithmetic is done in 64 bits from 32-bit inputs, so it cannot overflow.

## Regions

A region is `x`, `y`, `width`, `height` in frame pixel coordinates, origin at the top-left. The fields are signed 32-bit so that negative values from configuration or arithmetic are rejected rather than wrapped. Checked in this order:

1. `negative_origin`: `x` or `y` < 0.
2. `empty_size`: `width` or `height` <= 0.
3. `out_of_bounds`: `x + width` > frame width or `y + height` > frame height (computed in 64 bits).

A region is valid only when it lies entirely inside the frame; there is no implicit clipping. Callers that want clipping must do it explicitly and record that the region was clipped.

## Frame order

For consecutive frames from one source:

1. `frame_id_not_increasing`: the new `frame_id` is not greater than the previous one (repeats and resets are rejected).
2. `timestamp_regressed`: the new `monotonic_ns` is less than the previous one. Equal timestamps are allowed.

A source that restarts must start a new stream instead of reusing earlier identifiers.

## Region views

`view_region` returns a borrowed view of a region's pixels only when both the frame (against the actual buffer length) and the region are valid. In C++ the view holds a pointer to the region's first pixel, its size and the frame stride. In Rust it holds a slice from the region's first pixel to its last. Views do not own memory and are valid only while the source buffer is.

## Ownership and threading

The descriptor and region are plain values. The pixel buffer belongs to the producer (capture backend or replay source) and is passed alongside the descriptor. All functions are pure, allocation-free and safe to call concurrently on shared read-only data. None of them throw or panic on any input.