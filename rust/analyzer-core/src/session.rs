//! Analysis session (P01.04): turns validated frames into contract events (docs/EVENTS.md).
//! Safe Rust; the C ABI in `analyzer-ffi` is a thin wrapper around this type.

use crate::events::{
    Body, EndReason, Envelope, Event, MAX_SAFE_INTEGER, Observation, ObservedValue, Provenance,
    Quality, SessionMode, is_id,
};
use crate::frame::{FrameDescriptor, FrameError, OrderError};
use std::collections::VecDeque;

/// Events waiting to be read. One slot is always kept free for `session.ended`.
pub const MAX_QUEUED_EVENTS: usize = 1024;
const NS_PER_MS: u64 = 1_000_000;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum SessionError {
    InvalidConfig,
    InvalidFrame(FrameError),
    OutOfOrder(OrderError),
    /// A time earlier than the session start or the last event.
    TimeRegressed,
    /// Frame id above 2^53-1, which events cannot carry.
    FrameIdTooLarge,
    /// Read events before submitting more.
    QueueFull,
    Finished,
    /// An event failed its own contract check; indicates a bug.
    Internal,
}

#[derive(Clone, Debug)]
pub struct SessionConfig {
    pub session_id: String,
    pub profile_id: String,
    pub mode: SessionMode,
    pub start_monotonic_ns: u64,
}

#[derive(Debug)]
pub struct AnalysisSession {
    session_id: String,
    next_sequence: u64,
    last_frame: Option<FrameDescriptor>,
    last_ns: u64,
    queue: VecDeque<String>,
    finished: bool,
}

/// Rec. 601 luma in integer arithmetic, so every implementation gets the same value:
/// `(77 R + 150 G + 29 B + 128) >> 8` per pixel, summed over the frame.
pub fn luma_sum(frame: &FrameDescriptor, pixels: &[u8]) -> u64 {
    let stride = frame.stride_bytes as usize;
    let row_bytes = frame.width as usize * 4;
    (0..frame.height as usize)
        .map(|y| &pixels[y * stride..y * stride + row_bytes])
        .flat_map(|row| row.chunks_exact(4))
        .map(|p| (77 * u64::from(p[2]) + 150 * u64::from(p[1]) + 29 * u64::from(p[0]) + 128) >> 8)
        .sum()
}

impl AnalysisSession {
    pub fn new(config: SessionConfig) -> Result<Self, SessionError> {
        if !is_id(&config.session_id) || !is_id(&config.profile_id) {
            return Err(SessionError::InvalidConfig);
        }
        let mut session = Self {
            session_id: config.session_id,
            next_sequence: 1,
            last_frame: None,
            last_ns: config.start_monotonic_ns,
            queue: VecDeque::new(),
            finished: false,
        };
        session.push(
            config.start_monotonic_ns,
            Body::SessionStarted {
                profile_id: config.profile_id,
                mode: config.mode,
            },
        )?;
        Ok(session)
    }

    /// Validates the frame against the frame contract and the previous frame, then queues
    /// its observations. `pixels` is only read during the call.
    pub fn submit_frame(
        &mut self,
        frame: &FrameDescriptor,
        pixels: &[u8],
    ) -> Result<(), SessionError> {
        if self.finished {
            return Err(SessionError::Finished);
        }
        frame
            .validate(pixels.len() as u64)
            .map_err(SessionError::InvalidFrame)?;
        if let Some(previous) = &self.last_frame {
            frame
                .check_order(previous)
                .map_err(SessionError::OutOfOrder)?;
        }
        if frame.monotonic_ns < self.last_ns {
            return Err(SessionError::TimeRegressed);
        }
        if frame.frame_id > MAX_SAFE_INTEGER {
            return Err(SessionError::FrameIdTooLarge);
        }
        if self.queue.len() >= MAX_QUEUED_EVENTS - 1 {
            return Err(SessionError::QueueFull);
        }
        let pixel_count = u64::from(frame.width) * u64::from(frame.height);
        let mean = luma_sum(frame, pixels) as f64 / pixel_count as f64;
        let ms = frame.monotonic_ns / NS_PER_MS;
        self.push(
            frame.monotonic_ns,
            Body::Observation(Box::new(Observation {
                frame_id: Some(frame.frame_id),
                source: "pixel".into(),
                entity_id: "capture".into(),
                signal_id: "frame.mean_luma".into(),
                value: Some(ObservedValue::Number(mean)),
                unit: Some("luma".into()),
                confidence: 1.0,
                quality: Quality::Valid,
                observed_at_ms: ms,
                expires_at_ms: None,
                provenance: Provenance {
                    detector: "frame_stats".into(),
                    detector_version: 1,
                    region: None,
                },
            })),
        )?;
        self.last_frame = Some(*frame);
        Ok(())
    }

    /// Queues `session.ended`. Afterwards only reading events is possible.
    pub fn finish(&mut self, reason: EndReason, monotonic_ns: u64) -> Result<(), SessionError> {
        if self.finished {
            return Err(SessionError::Finished);
        }
        if monotonic_ns < self.last_ns {
            return Err(SessionError::TimeRegressed);
        }
        self.push(monotonic_ns, Body::SessionEnded { reason })?;
        self.finished = true;
        Ok(())
    }

    pub fn peek_event(&self) -> Option<&str> {
        self.queue.front().map(String::as_str)
    }

    pub fn pop_event(&mut self) -> Option<String> {
        self.queue.pop_front()
    }

    pub fn queued_events(&self) -> usize {
        self.queue.len()
    }

    pub fn is_finished(&self) -> bool {
        self.finished
    }

    fn push(&mut self, monotonic_ns: u64, body: Body) -> Result<(), SessionError> {
        let event = Event {
            envelope: Envelope {
                event_type: match body {
                    Body::SessionStarted { .. } => "session.started",
                    Body::SessionEnded { .. } => "session.ended",
                    _ => "observation",
                }
                .into(),
                sequence: self.next_sequence,
                session_id: self.session_id.clone(),
                monotonic_ms: monotonic_ns / NS_PER_MS,
                correlation_id: None,
            },
            body,
        };
        let line = event.to_json_line().map_err(|_| SessionError::Internal)?;
        self.queue.push_back(line);
        self.next_sequence += 1;
        self.last_ns = monotonic_ns;
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::events::{StreamStatus, validate_stream};
    use crate::frame::PIXEL_FORMAT_BGRA8;

    fn config() -> SessionConfig {
        SessionConfig {
            session_id: "s-1".into(),
            profile_id: "demo".into(),
            mode: SessionMode::Synthetic,
            start_monotonic_ns: 0,
        }
    }

    fn frame(id: u64, ns: u64) -> FrameDescriptor {
        FrameDescriptor {
            frame_id: id,
            monotonic_ns: ns,
            width: 2,
            height: 1,
            stride_bytes: 12,
            format: PIXEL_FORMAT_BGRA8,
        }
    }

    // Two pixels plus 4 bytes of row padding that must not be counted.
    const PIXELS: [u8; 12] = [0, 0, 255, 255, 255, 255, 255, 255, 9, 9, 9, 9];

    fn drain(s: &mut AnalysisSession) -> String {
        let mut out = String::new();
        while let Some(line) = s.pop_event() {
            out.push_str(&line);
            out.push('\n');
        }
        out
    }

    #[test]
    fn luma_uses_integer_weights_and_skips_padding() {
        // red: (77*255 + 128) >> 8 = 77; white: (256*255 + 128) >> 8 = 255
        assert_eq!(luma_sum(&frame(1, 0), &PIXELS), 77 + 255);
    }

    #[test]
    fn produces_a_valid_stream() {
        let mut s = AnalysisSession::new(config()).unwrap();
        s.submit_frame(&frame(1, 5_000_000), &PIXELS).unwrap();
        s.submit_frame(&frame(3, 5_000_000), &PIXELS).unwrap();
        s.finish(EndReason::EndOfStream, 9_000_000).unwrap();
        let stream = drain(&mut s);
        assert_eq!(validate_stream(stream.as_bytes()), Ok(StreamStatus::Ended));
        assert!(stream.contains(r#""value":166.0"#), "{stream}");
        assert_eq!(stream.lines().count(), 4);
    }

    #[test]
    fn rejects_bad_input_without_changing_state() {
        let mut s = AnalysisSession::new(config()).unwrap();
        let mut bad = frame(1, 0);
        bad.stride_bytes = 4;
        assert_eq!(
            s.submit_frame(&bad, &PIXELS),
            Err(SessionError::InvalidFrame(FrameError::StrideTooSmall))
        );
        assert_eq!(
            s.submit_frame(&frame(1, 0), &PIXELS[..11]),
            Err(SessionError::InvalidFrame(FrameError::BufferTooSmall))
        );
        s.submit_frame(&frame(2, 10), &PIXELS).unwrap();
        assert_eq!(
            s.submit_frame(&frame(2, 20), &PIXELS),
            Err(SessionError::OutOfOrder(OrderError::FrameIdNotIncreasing))
        );
        assert_eq!(
            s.submit_frame(&frame(3, 9), &PIXELS),
            Err(SessionError::OutOfOrder(OrderError::TimestampRegressed))
        );
        assert_eq!(
            s.submit_frame(&frame(MAX_SAFE_INTEGER + 1, 20), &PIXELS),
            Err(SessionError::FrameIdTooLarge)
        );
        assert_eq!(
            s.finish(EndReason::Stopped, 9),
            Err(SessionError::TimeRegressed)
        );
        s.finish(EndReason::Stopped, 10).unwrap();
        assert_eq!(
            s.submit_frame(&frame(4, 30), &PIXELS),
            Err(SessionError::Finished)
        );
        assert_eq!(
            s.finish(EndReason::Stopped, 30),
            Err(SessionError::Finished)
        );
        assert_eq!(
            validate_stream(drain(&mut s).as_bytes()),
            Ok(StreamStatus::Ended)
        );
    }

    #[test]
    fn frames_before_the_session_start_are_rejected() {
        let mut s = AnalysisSession::new(SessionConfig {
            start_monotonic_ns: 100,
            ..config()
        })
        .unwrap();
        assert_eq!(
            s.submit_frame(&frame(1, 99), &PIXELS),
            Err(SessionError::TimeRegressed)
        );
    }

    #[test]
    fn queue_is_bounded_and_keeps_room_for_the_end() {
        let mut s = AnalysisSession::new(config()).unwrap();
        let mut id = 1;
        while s.submit_frame(&frame(id, id), &PIXELS).is_ok() {
            id += 1;
        }
        assert_eq!(
            s.submit_frame(&frame(id, id), &PIXELS),
            Err(SessionError::QueueFull)
        );
        assert_eq!(s.queued_events(), MAX_QUEUED_EVENTS - 1);
        s.finish(EndReason::Stopped, id).unwrap();
        assert_eq!(s.queued_events(), MAX_QUEUED_EVENTS);
        assert_eq!(
            validate_stream(drain(&mut s).as_bytes()),
            Ok(StreamStatus::Ended)
        );
    }

    #[test]
    fn rejects_invalid_ids() {
        for (session_id, profile_id) in [("", "demo"), ("s 1", "demo"), ("s-1", "")] {
            let result = AnalysisSession::new(SessionConfig {
                session_id: session_id.into(),
                profile_id: profile_id.into(),
                ..config()
            });
            assert_eq!(result.err(), Some(SessionError::InvalidConfig));
        }
    }
}
