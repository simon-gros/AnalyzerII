//! C ABI over `analyzer-core` (P01.04). The C declarations are in
//! `include/analyzer/analyzer_core.h`; the contract is in docs/ABI.md.
//!
//! Every exported function catches panics: a panic never unwinds into the caller, the call
//! returns `ANALYZER_ERR_PANIC`, and the session involved is poisoned.

use analyzer_core::events::{EndReason, SessionMode};
use analyzer_core::frame::FrameDescriptor;
use analyzer_core::session::{AnalysisSession, SessionConfig, SessionError};
use std::ffi::c_char;
use std::panic::{AssertUnwindSafe, catch_unwind};

mod profile;

pub const ANALYZER_ABI_VERSION: u32 = 1;

pub type AnalyzerStatus = i32;
pub const ANALYZER_OK: AnalyzerStatus = 0;
pub const ANALYZER_NO_EVENT: AnalyzerStatus = 1;
pub const ANALYZER_ERR_NULL_ARGUMENT: AnalyzerStatus = -1;
pub const ANALYZER_ERR_INVALID_ARGUMENT: AnalyzerStatus = -2;
pub const ANALYZER_ERR_VERSION_MISMATCH: AnalyzerStatus = -3;
pub const ANALYZER_ERR_INVALID_FRAME: AnalyzerStatus = -4;
pub const ANALYZER_ERR_OUT_OF_ORDER: AnalyzerStatus = -5;
pub const ANALYZER_ERR_BUFFER_TOO_SMALL: AnalyzerStatus = -6;
pub const ANALYZER_ERR_QUEUE_FULL: AnalyzerStatus = -7;
pub const ANALYZER_ERR_INVALID_STATE: AnalyzerStatus = -8;
pub const ANALYZER_ERR_PANIC: AnalyzerStatus = -9;

/// Mirrors `analyzer_frame_desc` (40 bytes, no padding).
#[repr(C)]
#[derive(Clone, Copy, Debug)]
pub struct AnalyzerFrameDesc {
    pub struct_size: u32,
    pub format: u32,
    pub frame_id: u64,
    pub monotonic_ns: u64,
    pub width: u32,
    pub height: u32,
    pub stride_bytes: u32,
    pub reserved: u32,
}

const _: () = assert!(std::mem::size_of::<AnalyzerFrameDesc>() == 40);

/// Opaque to C. Owned by the caller between `create` and `destroy`.
pub struct AnalyzerSession {
    inner: AnalysisSession,
    poisoned: bool,
}

fn guarded(f: impl FnOnce() -> AnalyzerStatus) -> AnalyzerStatus {
    catch_unwind(AssertUnwindSafe(f)).unwrap_or(ANALYZER_ERR_PANIC)
}

/// Runs `f` on a live session; poisons the session if `f` panics.
///
/// # Safety
/// `session` must be null or a pointer returned by `analyzer_session_create` that has not
/// been destroyed, with no other call using it concurrently.
unsafe fn with_session(
    session: *mut AnalyzerSession,
    f: impl FnOnce(&mut AnalysisSession) -> AnalyzerStatus,
) -> AnalyzerStatus {
    if session.is_null() {
        return ANALYZER_ERR_NULL_ARGUMENT;
    }
    // SAFETY: guaranteed by the caller (see above).
    let s = unsafe { &mut *session };
    if s.poisoned {
        return ANALYZER_ERR_INVALID_STATE;
    }
    let status = guarded(|| f(&mut s.inner));
    if status == ANALYZER_ERR_PANIC {
        s.poisoned = true;
    }
    status
}

/// # Safety
/// `ptr` must be null only if `len` is 0; otherwise it must point to `len` readable bytes.
unsafe fn bytes<'a>(ptr: *const u8, len: usize) -> Option<&'a [u8]> {
    if len == 0 {
        Some(&[])
    } else if ptr.is_null() {
        None
    } else {
        // SAFETY: guaranteed by the caller.
        Some(unsafe { std::slice::from_raw_parts(ptr, len) })
    }
}

fn session_error_status(e: SessionError) -> AnalyzerStatus {
    match e {
        SessionError::InvalidConfig | SessionError::FrameIdTooLarge => {
            ANALYZER_ERR_INVALID_ARGUMENT
        }
        SessionError::InvalidFrame(_) => ANALYZER_ERR_INVALID_FRAME,
        SessionError::OutOfOrder(_) | SessionError::TimeRegressed => ANALYZER_ERR_OUT_OF_ORDER,
        SessionError::QueueFull => ANALYZER_ERR_QUEUE_FULL,
        SessionError::Finished | SessionError::Internal => ANALYZER_ERR_INVALID_STATE,
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn analyzer_abi_version() -> u32 {
    ANALYZER_ABI_VERSION
}

/// Returns a static, NUL-terminated name for `status`; never null.
#[unsafe(no_mangle)]
pub extern "C" fn analyzer_status_name(status: AnalyzerStatus) -> *const c_char {
    let name: &'static [u8] = match status {
        ANALYZER_OK => b"ok\0",
        ANALYZER_NO_EVENT => b"no_event\0",
        ANALYZER_ERR_NULL_ARGUMENT => b"null_argument\0",
        ANALYZER_ERR_INVALID_ARGUMENT => b"invalid_argument\0",
        ANALYZER_ERR_VERSION_MISMATCH => b"version_mismatch\0",
        ANALYZER_ERR_INVALID_FRAME => b"invalid_frame\0",
        ANALYZER_ERR_OUT_OF_ORDER => b"out_of_order\0",
        ANALYZER_ERR_BUFFER_TOO_SMALL => b"buffer_too_small\0",
        ANALYZER_ERR_QUEUE_FULL => b"queue_full\0",
        ANALYZER_ERR_INVALID_STATE => b"invalid_state\0",
        ANALYZER_ERR_PANIC => b"panic\0",
        _ => b"unknown\0",
    };
    name.as_ptr().cast()
}

/// Creates a session and queues its `session.started` event.
///
/// # Safety
/// `out_session` must be null or writable. Each string pointer must be null only if its
/// length is 0, and otherwise point to that many readable bytes of UTF-8.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_session_create(
    abi_version: u32,
    session_id: *const c_char,
    session_id_len: usize,
    profile_id: *const c_char,
    profile_id_len: usize,
    mode: u32,
    start_monotonic_ns: u64,
    out_session: *mut *mut AnalyzerSession,
) -> AnalyzerStatus {
    guarded(|| {
        if out_session.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        // SAFETY: checked non-null; writable per the contract.
        unsafe { *out_session = std::ptr::null_mut() };
        if abi_version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        // SAFETY: per the contract.
        let (Some(sid), Some(pid)) = (
            unsafe { bytes(session_id.cast(), session_id_len) },
            unsafe { bytes(profile_id.cast(), profile_id_len) },
        ) else {
            return ANALYZER_ERR_NULL_ARGUMENT;
        };
        let (Ok(sid), Ok(pid)) = (std::str::from_utf8(sid), std::str::from_utf8(pid)) else {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        };
        let mode = match mode {
            0 => SessionMode::Live,
            1 => SessionMode::Replay,
            2 => SessionMode::Synthetic,
            _ => return ANALYZER_ERR_INVALID_ARGUMENT,
        };
        match AnalysisSession::new(SessionConfig {
            session_id: sid.to_owned(),
            profile_id: pid.to_owned(),
            mode,
            start_monotonic_ns,
        }) {
            Ok(inner) => {
                let handle = Box::into_raw(Box::new(AnalyzerSession {
                    inner,
                    poisoned: false,
                }));
                // SAFETY: checked non-null above.
                unsafe { *out_session = handle };
                ANALYZER_OK
            }
            Err(e) => session_error_status(e),
        }
    })
}

/// Destroys a session and any unread events. Null is ignored.
///
/// # Safety
/// `session` must be null or a live handle from `analyzer_session_create`; it must not be
/// used afterwards.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_session_destroy(session: *mut AnalyzerSession) {
    if !session.is_null() {
        // SAFETY: per the contract, `session` came from Box::into_raw and is destroyed once.
        let boxed = unsafe { Box::from_raw(session) };
        // Dropping cannot unwind into the caller.
        let _ = catch_unwind(AssertUnwindSafe(move || drop(boxed)));
    }
}

/// Submits one frame. The pixels are only read during the call.
///
/// # Safety
/// `session` as for `analyzer_session_destroy`; `desc` null or readable for at least
/// `desc->struct_size` bytes; `pixels` null only if `pixels_len` is 0, otherwise readable
/// for `pixels_len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_session_submit_frame(
    session: *mut AnalyzerSession,
    desc: *const AnalyzerFrameDesc,
    pixels: *const u8,
    pixels_len: usize,
) -> AnalyzerStatus {
    // SAFETY: per the contract.
    unsafe {
        with_session(session, |s| {
            if desc.is_null() {
                return ANALYZER_ERR_NULL_ARGUMENT;
            }
            // Read the size first: older or newer callers may pass a different layout.
            let struct_size = std::ptr::read_unaligned(desc.cast::<u32>());
            if (struct_size as usize) < std::mem::size_of::<AnalyzerFrameDesc>() {
                return ANALYZER_ERR_INVALID_ARGUMENT;
            }
            let d = std::ptr::read_unaligned(desc);
            if d.reserved != 0 {
                return ANALYZER_ERR_INVALID_ARGUMENT;
            }
            let Some(pixels) = bytes(pixels, pixels_len) else {
                return ANALYZER_ERR_NULL_ARGUMENT;
            };
            let frame = FrameDescriptor {
                frame_id: d.frame_id,
                monotonic_ns: d.monotonic_ns,
                width: d.width,
                height: d.height,
                stride_bytes: d.stride_bytes,
                format: d.format,
            };
            match s.submit_frame(&frame, pixels) {
                Ok(()) => ANALYZER_OK,
                Err(e) => session_error_status(e),
            }
        })
    }
}

/// Queues `session.ended`. Afterwards only `analyzer_session_next_event` and
/// `analyzer_session_destroy` are useful.
///
/// # Safety
/// `session` as for `analyzer_session_destroy`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_session_finish(
    session: *mut AnalyzerSession,
    reason: u32,
    monotonic_ns: u64,
) -> AnalyzerStatus {
    // SAFETY: per the contract.
    unsafe {
        with_session(session, |s| {
            let reason = match reason {
                0 => EndReason::Stopped,
                1 => EndReason::EndOfStream,
                2 => EndReason::SourceLost,
                3 => EndReason::Error,
                _ => return ANALYZER_ERR_INVALID_ARGUMENT,
            };
            match s.finish(reason, monotonic_ns) {
                Ok(()) => ANALYZER_OK,
                Err(e) => session_error_status(e),
            }
        })
    }
}

/// Copies the next event (one NDJSON line, UTF-8, no newline, no NUL) into `buffer`.
/// Size negotiation: if `buffer_len` is too small, nothing is consumed, `*out_len` is set to
/// the required size and `ANALYZER_ERR_BUFFER_TOO_SMALL` is returned. With no event queued,
/// `*out_len` is 0 and `ANALYZER_NO_EVENT` is returned.
///
/// # Safety
/// `session` as for `analyzer_session_destroy`; `out_len` writable; `buffer` null only if
/// `buffer_len` is 0, otherwise writable for `buffer_len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_session_next_event(
    session: *mut AnalyzerSession,
    buffer: *mut c_char,
    buffer_len: usize,
    out_len: *mut usize,
) -> AnalyzerStatus {
    // SAFETY: per the contract.
    unsafe {
        with_session(session, |s| {
            if out_len.is_null() || (buffer.is_null() && buffer_len != 0) {
                return ANALYZER_ERR_NULL_ARGUMENT;
            }
            let Some(line) = s.peek_event() else {
                *out_len = 0;
                return ANALYZER_NO_EVENT;
            };
            *out_len = line.len();
            if buffer_len < line.len() {
                return ANALYZER_ERR_BUFFER_TOO_SMALL;
            }
            std::ptr::copy_nonoverlapping(line.as_ptr(), buffer.cast::<u8>(), line.len());
            s.pop_event();
            ANALYZER_OK
        })
    }
}

/// Resolves a profile catalog (and optional local override and target) to JSON.
/// `request` is UTF-8 JSON of at most 16 MiB; see docs/ABI.md "Profile resolution". Profile and
/// layout problems are reported in the result with `ANALYZER_OK`; a malformed request returns
/// `ANALYZER_ERR_INVALID_ARGUMENT` with `*out_len` = 0. Size negotiation as for events: when
/// `buffer_len` is too small nothing is written, `*out_len` is the required size and
/// `ANALYZER_ERR_BUFFER_TOO_SMALL` is returned. The call is pure and repeatable.
///
/// # Safety
/// `request` readable for `request_len` bytes; `out_len` writable; `buffer` null only if
/// `buffer_len` is 0, otherwise writable for `buffer_len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_profile_resolve(
    abi_version: u32,
    request: *const c_char,
    request_len: usize,
    buffer: *mut c_char,
    buffer_len: usize,
    out_len: *mut usize,
) -> AnalyzerStatus {
    // SAFETY: identical pointer contract to json_call.
    unsafe {
        json_call(
            abi_version,
            request,
            request_len,
            buffer,
            buffer_len,
            out_len,
            profile::resolve_json,
        )
    }
}

/// Evaluate an offline health replay. Same size negotiation as profile resolution.
/// # Safety
/// Request readable for request_len bytes; out_len writable; buffer writable for
/// buffer_len bytes or null for a zero-length size query. Buffers must not alias.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_health_replay(
    abi_version: u32,
    request: *const c_char,
    request_len: usize,
    buffer: *mut c_char,
    buffer_len: usize,
    out_len: *mut usize,
) -> AnalyzerStatus {
    // SAFETY: identical pointer contract to json_call.
    unsafe {
        json_call(
            abi_version,
            request,
            request_len,
            buffer,
            buffer_len,
            out_len,
            |bytes| analyzer_core::health::dashboard::evaluate(bytes).map_err(|_| ()),
        )
    }
}

/// Evaluate an offline threat replay. Same size negotiation as profile resolution.
/// # Safety
/// Request readable for request_len bytes; out_len writable; buffer writable for
/// buffer_len bytes or null for a zero-length size query. Buffers must not alias.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_threat_replay(
    abi_version: u32,
    request: *const c_char,
    request_len: usize,
    buffer: *mut c_char,
    buffer_len: usize,
    out_len: *mut usize,
) -> AnalyzerStatus {
    // SAFETY: identical pointer contract to json_call.
    unsafe {
        json_call(
            abi_version,
            request,
            request_len,
            buffer,
            buffer_len,
            out_len,
            |bytes| analyzer_core::threat::dashboard::evaluate(bytes).map_err(|_| ()),
        )
    }
}

// SAFETY: caller provides readable request and disjoint writable output and length.
unsafe fn json_call(
    abi_version: u32,
    request: *const c_char,
    request_len: usize,
    buffer: *mut c_char,
    buffer_len: usize,
    out_len: *mut usize,
    resolve: fn(&[u8]) -> Result<String, ()>,
) -> AnalyzerStatus {
    guarded(|| {
        if out_len.is_null() || request.is_null() || (buffer.is_null() && buffer_len != 0) {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if abi_version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        // SAFETY: per the contract.
        unsafe {
            *out_len = 0;
            if request_len > profile::MAX_REQUEST {
                return ANALYZER_ERR_INVALID_ARGUMENT;
            }
            let bytes = std::slice::from_raw_parts(request.cast::<u8>(), request_len);
            let Ok(result) = resolve(bytes) else {
                return ANALYZER_ERR_INVALID_ARGUMENT;
            };
            *out_len = result.len();
            if buffer_len < result.len() {
                return ANALYZER_ERR_BUFFER_TOO_SMALL;
            }
            std::ptr::copy_nonoverlapping(result.as_ptr(), buffer.cast::<u8>(), result.len());
        }
        ANALYZER_OK
    })
}

/// Test hook for panic containment: panics inside the library. Returns `ANALYZER_ERR_PANIC`
/// and, if `session` is not null, poisons it so later calls return
/// `ANALYZER_ERR_INVALID_STATE`.
///
/// # Safety
/// `session` as for `analyzer_session_destroy`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_debug_panic(session: *mut AnalyzerSession) -> AnalyzerStatus {
    if session.is_null() {
        return guarded(|| panic!("analyzer_debug_panic"));
    }
    // SAFETY: per the contract.
    unsafe { with_session(session, |_| panic!("analyzer_debug_panic")) }
}
