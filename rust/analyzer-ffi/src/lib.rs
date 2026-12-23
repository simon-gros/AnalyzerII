//! C ABI over `analyzer-core` (P01.04). The C declarations are in
//! `include/analyzer/analyzer_core.h`; the contract is in docs/ABI.md.
//!
//! Every exported function catches panics: a panic never unwinds into the caller, the call
//! returns `ANALYZER_ERR_PANIC`, and the session involved is poisoned.

use analyzer_core::events::{EndReason, SessionMode};
use analyzer_core::frame::FrameDescriptor;
use analyzer_core::progression::{
    CoveredSpan, RollingRate, TimedGain, XpPosition, bar_pace, confirms_bar_rise, rolling_rate,
};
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

#[derive(serde::Deserialize)]
#[serde(deny_unknown_fields)]
struct BarRequest {
    profile: String,
    detector: String,
    target: analyzer_core::profile::Target,
    x: i32,
    y: i32,
    width: u32,
    height: u32,
}

/// Measure a single tightly packed, identified BGRA strip. No session or retained pointers.
/// # Safety
/// Request and pixels must be readable for their respective lengths. out_bp must be
/// writable, aligned and not alias either input. Only read it on ANALYZER_OK.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_bar_measure(
    abi_version: u32,
    request: *const u8,
    request_len: usize,
    frame_id: u64,
    monotonic_ns: u64,
    pixels: *const u8,
    pixels_len: usize,
    out_bp: *mut u16,
) -> AnalyzerStatus {
    let mut mode = 0;
    // SAFETY: identical input and bp contracts; mode is a separate local output.
    unsafe {
        analyzer_bar_sample(
            abi_version,
            request,
            request_len,
            frame_id,
            monotonic_ns,
            pixels,
            pixels_len,
            out_bp,
            &mut mode,
        )
    }
}

/// As analyzer_bar_measure, with an explicit mode: 0 generic, 1 rested XP, 2 normal XP.
/// # Safety
/// Same contract as analyzer_bar_measure; out_mode must be writable and disjoint from all other buffers.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_bar_sample(
    abi_version: u32,
    request: *const u8,
    request_len: usize,
    frame_id: u64,
    monotonic_ns: u64,
    pixels: *const u8,
    pixels_len: usize,
    out_bp: *mut u16,
    out_mode: *mut u8,
) -> AnalyzerStatus {
    guarded(|| {
        if abi_version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if out_mode.is_null() || out_bp.is_null() || request.is_null() || pixels.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if request_len > 4 << 20 || pixels_len > 4096 * 32 * 4 {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        // SAFETY: caller provides both bounded input slices for this call.
        let (Some(data), Some(bgra)) =
            (unsafe { (bytes(request, request_len), bytes(pixels, pixels_len)) })
        else {
            return ANALYZER_ERR_NULL_ARGUMENT;
        };
        let Ok(r) = serde_json::from_slice::<BarRequest>(data) else {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        };
        if !(1..=4096).contains(&r.width)
            || !(1..=32).contains(&r.height)
            || pixels_len != (r.width * r.height * 4) as usize
            || frame_id == 0
            || monotonic_ns == 0
        {
            return ANALYZER_ERR_INVALID_FRAME;
        }
        let Ok(profile) = analyzer_core::profile::Profile::parse(r.profile.as_bytes()) else {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        };
        let Ok(plan) = AnalyzerBarPlan::compile(&r, &profile) else {
            return ANALYZER_NO_EVENT;
        };
        // SAFETY: caller provides disjoint outputs.
        unsafe { plan.read(frame_id, monotonic_ns, bgra, out_bp, out_mode) }
    })
}

pub struct AnalyzerBarPlan {
    width: u32,
    height: u32,
    plan: analyzer_core::profile::BarPlan,
}

impl AnalyzerBarPlan {
    fn compile(
        r: &BarRequest,
        profile: &analyzer_core::profile::Profile,
    ) -> Result<Self, AnalyzerStatus> {
        let plan = profile
            .prepare_bar(&r.detector, r.target, (r.x, r.y), (r.width, r.height))
            .ok_or(ANALYZER_NO_EVENT)?;
        Ok(Self {
            width: r.width,
            height: r.height,
            plan,
        })
    }

    unsafe fn read(
        &self,
        frame_id: u64,
        monotonic_ns: u64,
        bgra: &[u8],
        out_bp: *mut u16,
        out_mode: *mut u8,
    ) -> AnalyzerStatus {
        let frame = FrameDescriptor {
            frame_id,
            monotonic_ns,
            width: self.width,
            height: self.height,
            stride_bytes: self.width * 4,
            format: analyzer_core::frame::PIXEL_FORMAT_BGRA8,
        };
        let Some((bp, rested)) = self.plan.sample(frame, bgra) else {
            return ANALYZER_NO_EVENT;
        };
        // SAFETY: caller supplies exclusive writable outputs.
        unsafe {
            out_bp.write(bp);
            out_mode.write(match rested {
                None => 0,
                Some(true) => 1,
                Some(false) => 2,
            });
        }
        ANALYZER_OK
    }
}

/// # Safety
/// Request readable for request_len bytes. out must be writable and disjoint.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_bar_prepare(
    version: u32,
    request: *const u8,
    request_len: usize,
    out: *mut *mut AnalyzerBarPlan,
) -> AnalyzerStatus {
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if request.is_null() || out.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if request_len > 4 << 20 {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        // SAFETY: the request is borrowed only during preparation.
        let data = unsafe { std::slice::from_raw_parts(request, request_len) };
        let Ok(r) = serde_json::from_slice::<BarRequest>(data) else {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        };
        if !(1..=4096).contains(&r.width) || !(1..=32).contains(&r.height) {
            return ANALYZER_ERR_INVALID_FRAME;
        }
        let Ok(profile) = analyzer_core::profile::Profile::parse(r.profile.as_bytes()) else {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        };
        let Ok(plan) = AnalyzerBarPlan::compile(&r, &profile) else {
            return ANALYZER_NO_EVENT;
        };
        // SAFETY: transfer sole ownership through caller's output on success only.
        unsafe {
            out.write(Box::into_raw(Box::new(plan)));
        }
        ANALYZER_OK
    })
}

/// # Safety
/// plan must remain live throughout; pixel and output contracts match analyzer_bar_sample.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_bar_read(
    plan: *const AnalyzerBarPlan,
    frame_id: u64,
    monotonic_ns: u64,
    pixels: *const u8,
    pixels_len: usize,
    out_bp: *mut u16,
    out_mode: *mut u8,
) -> AnalyzerStatus {
    guarded(|| {
        if plan.is_null() || pixels.is_null() || out_bp.is_null() || out_mode.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        // SAFETY: caller holds the immutable plan until return.
        let plan = unsafe { &*plan };
        if frame_id == 0
            || monotonic_ns == 0
            || pixels_len != (plan.width * plan.height * 4) as usize
        {
            return ANALYZER_ERR_INVALID_FRAME;
        }
        // SAFETY: length validated above, caller guarantees readable pixels and disjoint outputs.
        unsafe {
            plan.read(
                frame_id,
                monotonic_ns,
                std::slice::from_raw_parts(pixels, pixels_len),
                out_bp,
                out_mode,
            )
        }
    })
}

/// # Safety
/// Null or a unique prepared handle, exactly once, after all reads finish.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_bar_release(plan: *mut AnalyzerBarPlan) -> AnalyzerStatus {
    guarded(|| {
        if !plan.is_null() {
            // SAFETY: reclaim the original allocation after its final borrow.
            unsafe {
                drop(Box::from_raw(plan));
            }
        }
        ANALYZER_OK
    })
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

/// One fishing chat step (pure): tracker state and one frame's chat lines in, new state and
/// events out. Same size negotiation as profile resolution.
/// # Safety
/// Request readable for request_len bytes; out_len writable; buffer writable for
/// buffer_len bytes or null for a zero-length size query. Buffers must not alias.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_fishing_step(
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
            |bytes| analyzer_core::fishing::step(bytes).ok_or(()),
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

/// # Safety
/// points must reference four aligned, initialized, immutable positions for this call.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_xp_bar_rise(
    version: u32,
    points: *const XpPosition,
    lifetime_ns: u64,
) -> AnalyzerStatus {
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if points.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        // SAFETY: the caller supplies the fixed-size window above.
        let window = unsafe { &*points.cast::<[XpPosition; 4]>() };
        if confirms_bar_rise(window, lifetime_ns) {
            ANALYZER_OK
        } else {
            ANALYZER_NO_EVENT
        }
    })
}

/// Writes NaN for each unavailable value. ANALYZER_OK means a rate exists.
///
/// # Safety
/// rate and eta must be valid, aligned, writable f64 pointers for this call.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_xp_bar_pace(
    version: u32,
    gained_bp: u32,
    active_ns: u64,
    current_bp: u32,
    warmup_ns: u64,
    rate: *mut f64,
    eta: *mut f64,
) -> AnalyzerStatus {
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if rate.is_null() || eta.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        let (r, e) = bar_pace(gained_bp, active_ns, current_bp, warmup_ns);
        // SAFETY: both pointers were checked above and are writable per the contract.
        unsafe {
            *rate = r.unwrap_or(f64::NAN);
            *eta = e.unwrap_or(f64::NAN);
        }
        if r.is_some() {
            ANALYZER_OK
        } else {
            ANALYZER_NO_EVENT
        }
    })
}

/// P32.01 floating award lines in one BGRA region. Writes up to `capacity` lines and the count.
/// INVALID_FRAME for a bad view, INVALID_ARGUMENT for colour/glyph values, QUEUE_FULL when the
/// colour matches too many blobs or lines, BUFFER_TOO_SMALL when more lines than `capacity`.
///
/// # Safety
/// pixels must point to len readable bytes; lines to capacity writable values; count must be writable.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn analyzer_award_lines(
    version: u32,
    pixels: *const u8,
    len: usize,
    width: u32,
    height: u32,
    stride: u32,
    rgb: u32,
    tolerance: u32,
    glyph_height: u32,
    lines: *mut analyzer_core::award::AwardLine,
    capacity: usize,
    count: *mut usize,
) -> AnalyzerStatus {
    use analyzer_core::award::{Error, TextColor, find_lines};
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if pixels.is_null() || count.is_null() || (lines.is_null() && capacity != 0) {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if rgb > 0xff_ffff || tolerance > 255 {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        // SAFETY: len readable bytes per the contract.
        let data = unsafe { std::slice::from_raw_parts(pixels, len) };
        let color = TextColor {
            rgb: [(rgb >> 16) as u8, (rgb >> 8) as u8, rgb as u8],
            tolerance: tolerance as u8,
        };
        match find_lines(data, width, height, stride, color, glyph_height) {
            Err(Error::InvalidView) => ANALYZER_ERR_INVALID_FRAME,
            Err(Error::InvalidGlyphHeight) => ANALYZER_ERR_INVALID_ARGUMENT,
            Err(Error::WorkLimit) => ANALYZER_ERR_QUEUE_FULL,
            Ok(found) => {
                // SAFETY: count was checked above.
                unsafe { *count = found.len() };
                if found.len() > capacity {
                    return ANALYZER_ERR_BUFFER_TOO_SMALL;
                }
                for (i, line) in found.into_iter().enumerate() {
                    // SAFETY: i < capacity writable values.
                    unsafe { *lines.add(i) = line };
                }
                ANALYZER_OK
            }
        }
    })
}

/// P32.02 advance caller-owned award tracks (exactly MAX_TRACKS = 8) by one analysed frame.
/// Events: at most 8 + sighting_count; capacity below that is BUFFER_TOO_SMALL before any change.
/// OUT_OF_ORDER, INVALID_ARGUMENT (rules) and QUEUE_FULL (too many lines) leave tracks unchanged.
///
/// # Safety
/// tracks must point to 8 writable tracks; sightings to sighting_count values; events to
/// capacity writable values; count must be writable.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn analyzer_award_advance(
    version: u32,
    tracks: *mut analyzer_core::award::AwardTrack,
    frame: u64,
    now_ns: u64,
    sightings: *const analyzer_core::award::AwardSighting,
    sighting_count: usize,
    glyph_height: u32,
    max_life_ns: u64,
    confirm_reads: u32,
    events: *mut analyzer_core::award::AwardEvent,
    capacity: usize,
    count: *mut usize,
) -> AnalyzerStatus {
    // SAFETY: the caller's contract is forwarded unchanged.
    unsafe {
        advance_tracks(
            version,
            tracks,
            (frame, now_ns),
            sightings,
            sighting_count,
            (glyph_height, max_life_ns, confirm_reads, false),
            events,
            capacity,
            count,
        )
    }
}

/// As analyzer_award_advance for floating numbers (damage, healing): a read that disagrees with a
/// track's value starts a new number, and there is no camera hand-off. Same tracks and events;
/// end them with analyzer_award_finish.
///
/// # Safety
/// Same contract as analyzer_award_advance.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn analyzer_number_advance(
    version: u32,
    tracks: *mut analyzer_core::award::AwardTrack,
    frame: u64,
    now_ns: u64,
    sightings: *const analyzer_core::award::AwardSighting,
    sighting_count: usize,
    glyph_height: u32,
    max_life_ns: u64,
    confirm_reads: u32,
    events: *mut analyzer_core::award::AwardEvent,
    capacity: usize,
    count: *mut usize,
) -> AnalyzerStatus {
    // SAFETY: the caller's contract is forwarded unchanged.
    unsafe {
        advance_tracks(
            version,
            tracks,
            (frame, now_ns),
            sightings,
            sighting_count,
            (glyph_height, max_life_ns, confirm_reads, true),
            events,
            capacity,
            count,
        )
    }
}

/// # Safety
/// As analyzer_award_advance.
#[allow(clippy::too_many_arguments)]
unsafe fn advance_tracks(
    version: u32,
    tracks: *mut analyzer_core::award::AwardTrack,
    (frame, now_ns): (u64, u64),
    sightings: *const analyzer_core::award::AwardSighting,
    sighting_count: usize,
    (glyph_height, max_life_ns, confirm_reads, value_gate): (u32, u64, u32, bool),
    events: *mut analyzer_core::award::AwardEvent,
    capacity: usize,
    count: *mut usize,
) -> AnalyzerStatus {
    use analyzer_core::award::{MAX_TRACKS, TrackError, TrackRules, advance};
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if tracks.is_null()
            || count.is_null()
            || events.is_null()
            || (sightings.is_null() && sighting_count != 0)
        {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if sighting_count > 64 {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        if capacity < MAX_TRACKS + sighting_count {
            return ANALYZER_ERR_BUFFER_TOO_SMALL;
        }
        // SAFETY: 8 writable tracks per the contract.
        let state =
            unsafe { &mut *(tracks as *mut [analyzer_core::award::AwardTrack; MAX_TRACKS]) };
        let seen = if sighting_count == 0 {
            &[][..]
        } else {
            // SAFETY: sighting_count readable values per the contract.
            unsafe { std::slice::from_raw_parts(sightings, sighting_count) }
        };
        let rules = TrackRules {
            glyph_height,
            max_life_ns,
            confirm_reads,
            value_gate,
        };
        let mut out = Vec::new();
        match advance(state, frame, now_ns, seen, rules, &mut out) {
            Err(TrackError::OutOfOrder) => ANALYZER_ERR_OUT_OF_ORDER,
            Err(TrackError::InvalidRules) => ANALYZER_ERR_INVALID_ARGUMENT,
            Err(TrackError::TooManyTracks) => ANALYZER_ERR_QUEUE_FULL,
            Ok(()) => {
                for (i, e) in out.iter().enumerate() {
                    // SAFETY: out.len() <= 8 + sighting_count <= capacity.
                    unsafe { *events.add(i) = *e };
                }
                // SAFETY: count was checked above.
                unsafe { *count = out.len() };
                ANALYZER_OK
            }
        }
    })
}

/// Floating numbers of one colour in one BGRA region (see analyzer_award_lines for statuses).
///
/// # Safety
/// pixels must point to len readable bytes; lines to capacity writable values; count must be writable.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn analyzer_number_lines(
    version: u32,
    pixels: *const u8,
    len: usize,
    width: u32,
    height: u32,
    stride: u32,
    rgb: u32,
    tolerance: u32,
    glyph_height: u32,
    lines: *mut analyzer_core::award::NumberLine,
    capacity: usize,
    count: *mut usize,
) -> AnalyzerStatus {
    use analyzer_core::award::{Error, TextColor, find_numbers};
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if pixels.is_null() || count.is_null() || (lines.is_null() && capacity != 0) {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if rgb > 0xff_ffff || tolerance > 255 {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        // SAFETY: len readable bytes per the contract.
        let data = unsafe { std::slice::from_raw_parts(pixels, len) };
        let color = TextColor {
            rgb: [(rgb >> 16) as u8, (rgb >> 8) as u8, rgb as u8],
            tolerance: tolerance as u8,
        };
        match find_numbers(data, width, height, stride, color, glyph_height) {
            Err(Error::InvalidView) => ANALYZER_ERR_INVALID_FRAME,
            Err(Error::InvalidGlyphHeight) => ANALYZER_ERR_INVALID_ARGUMENT,
            Err(Error::WorkLimit) => ANALYZER_ERR_QUEUE_FULL,
            Ok(found) => {
                // SAFETY: count was checked above.
                unsafe { *count = found.len() };
                if found.len() > capacity {
                    return ANALYZER_ERR_BUFFER_TOO_SMALL;
                }
                for (i, line) in found.into_iter().enumerate() {
                    // SAFETY: i < capacity writable values.
                    unsafe { *lines.add(i) = line };
                }
                ANALYZER_OK
            }
        }
    })
}

#[derive(serde::Deserialize)]
#[serde(deny_unknown_fields)]
struct HudRequest {
    profile: String,
    detectors: Vec<String>,
    target: analyzer_core::profile::Target,
    x: i32,
    y: i32,
    width: u32,
    height: u32,
}

pub struct AnalyzerHudPlan {
    width: u32,
    height: u32,
    plan: analyzer_core::profile::HudPlan,
}

/// One HUD reading. kind: 0 unknown, 1 fill (value = basis points), 2 no fill, 3 state (value =
/// state index), 4 no state. coverage_bp: the winning or best state's coverage.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct AnalyzerHudReading {
    pub kind: u32,
    pub value: u32,
    pub coverage_bp: u32,
}

/// Prepare named bar and state detectors for one crop. NO_EVENT when any detector is not an
/// enabled, calibrated bar or state that lies with its anchors inside the crop.
///
/// # Safety
/// Request readable for request_len bytes. out must be writable and disjoint.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_hud_prepare(
    version: u32,
    request: *const u8,
    request_len: usize,
    out: *mut *mut AnalyzerHudPlan,
) -> AnalyzerStatus {
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if request.is_null() || out.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if request_len > 4 << 20 {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        // SAFETY: the request is borrowed only during preparation.
        let data = unsafe { std::slice::from_raw_parts(request, request_len) };
        let Ok(r) = serde_json::from_slice::<HudRequest>(data) else {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        };
        if !(1..=4096).contains(&r.width) || !(1..=2160).contains(&r.height) {
            return ANALYZER_ERR_INVALID_FRAME;
        }
        let Ok(profile) = analyzer_core::profile::Profile::parse(r.profile.as_bytes()) else {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        };
        let ids: Vec<&str> = r.detectors.iter().map(String::as_str).collect();
        let Some(plan) = profile.prepare_hud(&ids, r.target, (r.x, r.y), (r.width, r.height))
        else {
            return ANALYZER_NO_EVENT;
        };
        // SAFETY: transfer sole ownership through caller's output on success only.
        unsafe {
            out.write(Box::into_raw(Box::new(AnalyzerHudPlan {
                width: r.width,
                height: r.height,
                plan,
            })));
        }
        ANALYZER_OK
    })
}

/// Read every prepared detector from one tightly packed crop, in preparation order.
///
/// # Safety
/// plan must remain live; pixels readable for pixels_len; readings writable for capacity values;
/// count writable. Buffers must not alias.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn analyzer_hud_read(
    plan: *const AnalyzerHudPlan,
    frame_id: u64,
    monotonic_ns: u64,
    pixels: *const u8,
    pixels_len: usize,
    readings: *mut AnalyzerHudReading,
    capacity: usize,
    count: *mut usize,
) -> AnalyzerStatus {
    use analyzer_core::profile::HudValue;
    guarded(|| {
        if plan.is_null() || pixels.is_null() || readings.is_null() || count.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        // SAFETY: caller holds the immutable plan until return.
        let plan = unsafe { &*plan };
        if frame_id == 0
            || monotonic_ns == 0
            || pixels_len != (plan.width as usize) * (plan.height as usize) * 4
        {
            return ANALYZER_ERR_INVALID_FRAME;
        }
        if capacity < plan.plan.len() {
            return ANALYZER_ERR_BUFFER_TOO_SMALL;
        }
        // SAFETY: length validated above.
        let bgra = unsafe { std::slice::from_raw_parts(pixels, pixels_len) };
        let frame = FrameDescriptor {
            frame_id,
            monotonic_ns,
            width: plan.width,
            height: plan.height,
            stride_bytes: plan.width * 4,
            format: analyzer_core::frame::PIXEL_FORMAT_BGRA8,
        };
        let Some(found) = plan.plan.sample(frame, bgra) else {
            return ANALYZER_ERR_INVALID_FRAME;
        };
        for (i, r) in found.iter().enumerate() {
            let (kind, value) = match r.value {
                HudValue::Unknown => (0, 0),
                HudValue::Fill(Some(bp)) => (1, u32::from(bp)),
                HudValue::Fill(None) => (2, 0),
                HudValue::State(Some(s)) => (3, u32::from(s)),
                HudValue::State(None) => (4, 0),
            };
            // SAFETY: i < plan.len() <= capacity writable values.
            unsafe {
                *readings.add(i) = AnalyzerHudReading {
                    kind,
                    value,
                    coverage_bp: u32::from(r.coverage_bp),
                }
            };
        }
        // SAFETY: count was checked above.
        unsafe { *count = found.len() };
        ANALYZER_OK
    })
}

/// # Safety
/// Null or a unique prepared handle, exactly once, after all reads finish.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_hud_release(plan: *mut AnalyzerHudPlan) -> AnalyzerStatus {
    guarded(|| {
        if !plan.is_null() {
            // SAFETY: unique ownership returned by analyzer_hud_prepare.
            drop(unsafe { Box::from_raw(plan) });
        }
        ANALYZER_OK
    })
}

/// End all 8 award tracks; unconfirmed ones become unreadable events (capacity at least 8).
///
/// # Safety
/// tracks must point to 8 writable tracks; events to capacity writable values; count writable.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_award_finish(
    version: u32,
    tracks: *mut analyzer_core::award::AwardTrack,
    events: *mut analyzer_core::award::AwardEvent,
    capacity: usize,
    count: *mut usize,
) -> AnalyzerStatus {
    use analyzer_core::award::{MAX_TRACKS, finish};
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if tracks.is_null() || events.is_null() || count.is_null() {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if capacity < MAX_TRACKS {
            return ANALYZER_ERR_BUFFER_TOO_SMALL;
        }
        // SAFETY: 8 writable tracks per the contract.
        let state =
            unsafe { &mut *(tracks as *mut [analyzer_core::award::AwardTrack; MAX_TRACKS]) };
        let mut out = Vec::new();
        finish(state, &mut out);
        for (i, e) in out.iter().enumerate() {
            // SAFETY: at most 8 events, capacity >= 8.
            unsafe { *events.add(i) = *e };
        }
        // SAFETY: count was checked above.
        unsafe { *count = out.len() };
        ANALYZER_OK
    })
}

#[cfg(test)]
mod award_ffi_tests {
    use super::*;
    use analyzer_core::award::{AwardEvent, AwardLine, AwardSighting, AwardTrack, TextBox};

    #[test]
    fn award_abi_layouts_and_round_trip() {
        assert_eq!(std::mem::size_of::<TextBox>(), 16);
        assert_eq!(std::mem::size_of::<AwardLine>(), 40);
        assert_eq!(std::mem::size_of::<AwardTrack>(), 56);
        assert_eq!(std::mem::size_of::<AwardSighting>(), 24);
        assert_eq!(std::mem::size_of::<AwardEvent>(), 24);
        // Draw "XP: 7" stand-ins at glyph height 20 on a 120 x 40 canvas.
        let (w, h) = (120u32, 40u32);
        let mut px = vec![0u8; (w * h * 4) as usize];
        let mut rect = |x: u32, y: u32, rw: u32, rh: u32| {
            for yy in y..y + rh {
                for xx in x..x + rw {
                    let i = ((yy * w + xx) * 4) as usize;
                    px[i..i + 4].copy_from_slice(&[112, 0, 128, 255]);
                }
            }
        };
        rect(4, 10, 18, 20);
        rect(24, 10, 14, 20);
        rect(41, 13, 4, 4);
        rect(41, 24, 4, 4);
        rect(50, 10, 15, 21);
        let mut lines = [AwardLine::default(); 2];
        let mut n = 0usize;
        // SAFETY: live buffers for every call.
        unsafe {
            let call = |v, cap, lines: *mut AwardLine, n: *mut usize| {
                analyzer_award_lines(
                    v,
                    px.as_ptr(),
                    px.len(),
                    w,
                    h,
                    w * 4,
                    0x80_0070,
                    24,
                    20,
                    lines,
                    cap,
                    n,
                )
            };
            assert_eq!(
                call(2, 2, lines.as_mut_ptr(), &mut n),
                ANALYZER_ERR_VERSION_MISMATCH
            );
            assert_eq!(
                call(1, 2, lines.as_mut_ptr(), std::ptr::null_mut()),
                ANALYZER_ERR_NULL_ARGUMENT
            );
            assert_eq!(
                call(1, 0, std::ptr::null_mut(), &mut n),
                ANALYZER_ERR_BUFFER_TOO_SMALL
            );
            assert_eq!(n, 1);
            assert_eq!(
                analyzer_award_lines(
                    1,
                    px.as_ptr(),
                    10,
                    w,
                    h,
                    w * 4,
                    0x80_0070,
                    24,
                    20,
                    lines.as_mut_ptr(),
                    2,
                    &mut n
                ),
                ANALYZER_ERR_INVALID_FRAME
            );
            assert_eq!(call(1, 2, lines.as_mut_ptr(), &mut n), ANALYZER_OK);
        }
        assert_eq!((n, lines[0].complete, lines[0].digit_count), (1, 1, 1));

        let mut tracks = [AwardTrack::default(); 8];
        let mut events = [AwardEvent::default(); 9];
        let seen = [AwardSighting {
            line: lines[0].line,
            value: 7,
            has_value: 1,
        }];
        // SAFETY: as above.
        unsafe {
            let step =
                |t: *mut AwardTrack, f: u64, e: *mut AwardEvent, cap: usize, n: *mut usize| {
                    analyzer_award_advance(
                        1,
                        t,
                        f,
                        f * 500_000_000,
                        seen.as_ptr(),
                        1,
                        20,
                        5_000_000_000,
                        2,
                        e,
                        cap,
                        n,
                    )
                };
            assert_eq!(
                step(tracks.as_mut_ptr(), 1, events.as_mut_ptr(), 8, &mut n),
                ANALYZER_ERR_BUFFER_TOO_SMALL
            );
            assert_eq!(
                step(tracks.as_mut_ptr(), 1, events.as_mut_ptr(), 9, &mut n),
                ANALYZER_OK
            );
            assert_eq!(n, 0);
            assert_eq!(
                step(tracks.as_mut_ptr(), 1, events.as_mut_ptr(), 9, &mut n),
                ANALYZER_ERR_OUT_OF_ORDER
            );
            assert_eq!(
                step(tracks.as_mut_ptr(), 2, events.as_mut_ptr(), 9, &mut n),
                ANALYZER_OK
            );
            assert_eq!(
                (
                    n,
                    events[0].value,
                    events[0].readable,
                    events[0].first_frame
                ),
                (1, 7, 1, 1)
            );
            assert_eq!(
                analyzer_award_finish(1, tracks.as_mut_ptr(), events.as_mut_ptr(), 9, &mut n),
                ANALYZER_OK
            );
            assert_eq!(n, 0, "an emitted award is not repeated at finish");
        }
        assert!(tracks.iter().all(|t| *t == AwardTrack::default()));
    }
}

/// Upper bound on spans or gains per rolling-rate call.
pub const ANALYZER_ROLLING_MAX_ITEMS: usize = 1 << 16;

/// P16.03 rolling rate over (max(now - window, since), now]. Writes the rate on ANALYZER_OK;
/// NO_EVENT when coverage is below warm-up or the input is inconsistent (out untouched).
/// spans/gains may be null only with a zero length.
///
/// # Safety
/// spans and gains must point to their stated number of valid, aligned values; out must be writable.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn analyzer_rolling_rate(
    version: u32,
    spans: *const CoveredSpan,
    span_count: usize,
    gains: *const TimedGain,
    gain_count: usize,
    now_ns: u64,
    window_ns: u64,
    warmup_ns: u64,
    since_ns: u64,
    out: *mut RollingRate,
) -> AnalyzerStatus {
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if out.is_null()
            || (spans.is_null() && span_count != 0)
            || (gains.is_null() && gain_count != 0)
        {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if span_count > ANALYZER_ROLLING_MAX_ITEMS || gain_count > ANALYZER_ROLLING_MAX_ITEMS {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        // SAFETY: non-null with the stated lengths per the contract.
        let spans = if span_count == 0 {
            &[][..]
        } else {
            unsafe { std::slice::from_raw_parts(spans, span_count) }
        };
        // SAFETY: as above.
        let gains = if gain_count == 0 {
            &[][..]
        } else {
            unsafe { std::slice::from_raw_parts(gains, gain_count) }
        };
        match rolling_rate(spans, gains, now_ns, window_ns, warmup_ns, since_ns) {
            Some(rate) => {
                // SAFETY: out was checked above and is writable per the contract.
                unsafe { *out = rate };
                ANALYZER_OK
            }
            None => ANALYZER_NO_EVENT,
        }
    })
}

#[cfg(test)]
mod rolling_ffi_tests {
    use super::*;

    #[test]
    fn rolling_rate_through_the_abi() {
        assert_eq!(std::mem::size_of::<CoveredSpan>(), 16);
        assert_eq!(std::mem::size_of::<TimedGain>(), 16);
        assert_eq!(std::mem::size_of::<RollingRate>(), 40);
        let spans = [CoveredSpan {
            start_ns: 0,
            end_ns: 60_000_000_000,
        }];
        let gains = [TimedGain {
            at_ns: 30_000_000_000,
            amount: 25,
        }];
        let mut out = RollingRate::default();
        // SAFETY: live arrays and output for each call.
        unsafe {
            let call = |v, s: *const CoveredSpan, n, out: *mut RollingRate| {
                analyzer_rolling_rate(
                    v,
                    s,
                    n,
                    gains.as_ptr(),
                    1,
                    60_000_000_000,
                    60_000_000_000,
                    10_000_000_000,
                    0,
                    out,
                )
            };
            assert_eq!(
                call(2, spans.as_ptr(), 1, &mut out),
                ANALYZER_ERR_VERSION_MISMATCH
            );
            assert_eq!(
                call(1, std::ptr::null(), 1, &mut out),
                ANALYZER_ERR_NULL_ARGUMENT
            );
            assert_eq!(
                call(1, spans.as_ptr(), 1, std::ptr::null_mut()),
                ANALYZER_ERR_NULL_ARGUMENT
            );
            assert_eq!(
                call(1, spans.as_ptr(), ANALYZER_ROLLING_MAX_ITEMS + 1, &mut out),
                ANALYZER_ERR_INVALID_ARGUMENT
            );
            assert_eq!(call(1, std::ptr::null(), 0, &mut out), ANALYZER_NO_EVENT);
            assert_eq!(out, RollingRate::default());
            assert_eq!(call(1, spans.as_ptr(), 1, &mut out), ANALYZER_OK);
        }
        assert_eq!(
            (out.gained, out.active_per_hour, out.elapsed_per_hour),
            (25, 1500.0, 1500.0)
        );
    }
}

/// Upper bound on entries per reconcile call; the managed ledger is bounded below this.
pub const ANALYZER_LEDGER_MAX_ENTRIES: usize = 1 << 20;

/// Reconcile a ledger slice for one signal (source 0 = all sources). Writes the summary
/// on ANALYZER_OK. entries may be null only when len is 0.
///
/// # Safety
/// entries must point to len valid, aligned LedgerEntry values; out must be writable.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn analyzer_ledger_reconcile(
    version: u32,
    entries: *const analyzer_core::ledger::LedgerEntry,
    len: usize,
    signal: u32,
    source: u64,
    out: *mut analyzer_core::ledger::LedgerSummary,
) -> AnalyzerStatus {
    guarded(|| {
        if version != ANALYZER_ABI_VERSION {
            return ANALYZER_ERR_VERSION_MISMATCH;
        }
        if out.is_null() || (entries.is_null() && len != 0) {
            return ANALYZER_ERR_NULL_ARGUMENT;
        }
        if len > ANALYZER_LEDGER_MAX_ENTRIES {
            return ANALYZER_ERR_INVALID_ARGUMENT;
        }
        let slice = if len == 0 {
            &[][..]
        } else {
            // SAFETY: non-null and len elements per the contract.
            unsafe { std::slice::from_raw_parts(entries, len) }
        };
        let summary = analyzer_core::ledger::reconcile(slice, signal, source);
        // SAFETY: out was checked above and is writable per the contract.
        unsafe { *out = summary };
        ANALYZER_OK
    })
}

#[cfg(test)]
mod ledger_ffi_tests {
    use super::*;
    use analyzer_core::ledger::{LEDGER_GAIN, LedgerEntry, LedgerSummary};

    #[test]
    fn reconciles_through_the_abi() {
        assert_eq!(std::mem::size_of::<LedgerEntry>(), 40);
        assert_eq!(std::mem::size_of::<LedgerSummary>(), 56);
        let e = [LedgerEntry {
            source: 1,
            sequence: 4,
            capture_ns: 9,
            amount: 92,
            signal: 1,
            kind: LEDGER_GAIN,
        }; 2];
        let mut out = LedgerSummary::default();
        // SAFETY: live array and output for each call.
        unsafe {
            assert_eq!(
                analyzer_ledger_reconcile(2, e.as_ptr(), 2, 1, 0, &mut out),
                ANALYZER_ERR_VERSION_MISMATCH
            );
            assert_eq!(
                analyzer_ledger_reconcile(1, std::ptr::null(), 1, 1, 0, &mut out),
                ANALYZER_ERR_NULL_ARGUMENT
            );
            assert_eq!(
                analyzer_ledger_reconcile(1, e.as_ptr(), 2, 1, 0, std::ptr::null_mut()),
                ANALYZER_ERR_NULL_ARGUMENT
            );
            assert_eq!(
                analyzer_ledger_reconcile(1, std::ptr::null(), 0, 1, 0, &mut out),
                ANALYZER_OK
            );
            assert_eq!(out, LedgerSummary::default());
            assert_eq!(
                analyzer_ledger_reconcile(1, e.as_ptr(), 2, 1, 0, &mut out),
                ANALYZER_OK
            );
        }
        assert_eq!((out.events, out.duplicates, out.total), (1, 1, 92));
    }
}
#[cfg(test)]
mod bar_tests {
    use super::*;

    #[test]
    fn prepared_plan_owns_calibration_and_rechecks_pixels() {
        use serde_json::json;
        let mut profile: serde_json::Value =
            serde_json::from_str(include_str!("../../../profiles/defaults/starter.json")).unwrap();
        profile["regions"][0]["height"] = json!(1);
        let d = &mut profile["detectors"][0];
        d["kind"] = json!("colorCoverage");
        d["unit"] = json!("basisPoints");
        d["enabled"] = json!(true);
        d["fill"] = json!({"rgb":[255,0,0],"tolerance":0,"direction":"leftToRight","dividerColumns":[],
            "normalXp":{"rgb":[0,0,255],"tolerance":0,"rowOffset":-1}});
        let request = json!({"profile":profile.to_string(),"detector":"value.number",
            "target":profile["reference"],"x":0,"y":0,"width":72,"height":9})
        .to_string();
        let mut handle = std::ptr::null_mut();
        let original = request.clone();
        // SAFETY: all buffers are live and disjoint. The handle is released once after the final call.
        unsafe {
            assert_eq!(
                analyzer_bar_prepare(2, request.as_ptr(), request.len(), &mut handle),
                ANALYZER_ERR_VERSION_MISMATCH
            );
            assert!(handle.is_null());
            assert_eq!(
                analyzer_bar_prepare(1, request.as_ptr(), request.len(), &mut handle),
                ANALYZER_OK
            );
            drop(request);
            let mut pixels = vec![0u8; 72 * 9 * 4];
            let check = |pixels: &[u8], expected| {
                let (mut value, mut mode) = (u16::MAX, u8::MAX);
                let result = analyzer_bar_read(
                    handle,
                    1,
                    1,
                    pixels.as_ptr(),
                    pixels.len(),
                    &mut value,
                    &mut mode,
                );
                assert_eq!((result, value, mode), expected);
                let (mut value, mut mode) = (u16::MAX, u8::MAX);
                let result = analyzer_bar_sample(
                    1,
                    original.as_ptr(),
                    original.len(),
                    1,
                    1,
                    pixels.as_ptr(),
                    pixels.len(),
                    &mut value,
                    &mut mode,
                );
                assert_eq!((result, value, mode), expected);
            };
            let unknown = (ANALYZER_NO_EVENT, u16::MAX, u8::MAX);
            check(&pixels, unknown);
            for i in 8..40 {
                pixels[(8 * 72 + i) * 4 + 2] = 255;
            }
            check(&pixels, (ANALYZER_OK, 5000, 1));
            pixels[0] = 255;
            check(&pixels, unknown);
            pixels[0] = 0;
            for i in 8..40 {
                pixels[(7 * 72 + i) * 4] = 255;
            }
            check(&pixels, unknown);
            pixels[8 * 72 * 4..].fill(0);
            check(&pixels, (ANALYZER_OK, 5000, 2));
            check(
                &pixels[1..],
                (ANALYZER_ERR_INVALID_FRAME, u16::MAX, u8::MAX),
            );
            assert_eq!(analyzer_bar_release(handle), ANALYZER_OK);
        }
    }

    #[test]
    fn invalid_or_unknown_strip_never_writes_a_value() {
        let meta =
            serde_json::json!({"profile":include_str!("../../../profiles/defaults/starter.json"),
            "detector":"value.number", "target":{"width":1920,"height":1080,"uiScalePercent":100},
            "x":0,"y":0,"width":1,"height":1})
            .to_string();
        let call = |version, request: &[u8], id, stamp, pixels: &[u8]| {
            let mut out = u16::MAX;
            // SAFETY: slices live through the call; output is exclusive and aligned.
            let status = unsafe {
                analyzer_bar_measure(
                    version,
                    request.as_ptr(),
                    request.len(),
                    id,
                    stamp,
                    pixels.as_ptr(),
                    pixels.len(),
                    &mut out,
                )
            };
            assert_eq!(out, u16::MAX);
            status
        };
        let data = meta.as_bytes();
        assert_eq!(call(2, data, 1, 1, &[0; 4]), ANALYZER_ERR_VERSION_MISMATCH);
        assert_eq!(call(1, b"{}", 1, 1, &[0; 4]), ANALYZER_ERR_INVALID_ARGUMENT);
        assert_eq!(call(1, data, 0, 1, &[0; 4]), ANALYZER_ERR_INVALID_FRAME);
        assert_eq!(call(1, data, 1, 0, &[0; 4]), ANALYZER_ERR_INVALID_FRAME);
        assert_eq!(call(1, data, 1, 1, &[0; 3]), ANALYZER_ERR_INVALID_FRAME);
        assert_eq!(call(1, data, 1, 1, &[0; 4]), ANALYZER_NO_EVENT);
    }
}
