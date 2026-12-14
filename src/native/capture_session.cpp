#include "analyzer/capture_session.hpp"
#include "analyzer/gdi.hpp"
#include "analyzer/wgc.hpp"
#include <utility>

namespace analyzer {
namespace {
CaptureSession::OpenResult open_live(WindowHandle hwnd, LiveSource source) {
    switch (source) {
    case LiveSource::wgc: return WgcCaptureBackend::open(hwnd);
    case LiveSource::gdi: return std::make_unique<GdiCaptureBackend>(hwnd, GdiSource::print_window);
    case LiveSource::desktop: return std::make_unique<GdiCaptureBackend>(hwnd, GdiSource::desktop);
    }
    return std::unexpected(CaptureError::unavailable);
}
} // namespace

CaptureSession::CaptureSession() : CaptureSession(open_live) {}
CaptureSession::CaptureSession(Factory factory) : factory_(std::move(factory)) {}

void CaptureSession::release() noexcept {
    backend_.reset();
    backend_id_.reset();
}

void CaptureSession::stop() noexcept {
    release();
    state_ = CaptureState::idle;
    query_ = {};
    cancel_ = {};
    target_ = 0;
    pid_ = 0;
    retries_ = 0;
    sequence_ = last_ns_ = 0;
    error_.reset();
    selection_error_.reset();
}

bool CaptureSession::start(WindowQuery query, LiveSource source, std::stop_token cancel) {
    stop();
    if (!factory_ || cancel.stop_requested() || query.executable.empty() || query.class_name.empty()) return false;
    query_ = std::move(query);
    source_ = source;
    cancel_ = std::move(cancel);
    state_ = CaptureState::selecting;
    return true;
}

bool CaptureSession::cancelled() {
    if (!cancel_.stop_requested()) return false;
    stop();
    return true;
}

void CaptureSession::retry(Clock::time_point now) {
    release();
    if (retries_ >= 5) {
        state_ = CaptureState::exhausted;
        return;
    }
    due_ = now + std::chrono::milliseconds(250u << retries_);
    ++retries_;
    state_ = CaptureState::retry_wait;
}

bool CaptureSession::check_target(Clock::time_point now) {
    const auto window = describe_window(target_);
    if (!window || window->process_id != pid_) {
        target_ = 0;
        error_ = CaptureError::target_gone;
        retry(now);
        return false;
    }
    // A title change or temporarily inaccessible metadata is not proof of closure.
    if (!matches(*window, query_) || !is_selectable_window(target_)) {
        error_ = CaptureError::untrusted_frame;
        release();
        state_ = CaptureState::paused;
        return false;
    }
    if (window->minimized || !window->client_width || !window->client_height) {
        error_ = window->minimized ? CaptureError::target_minimized : CaptureError::empty_client;
        release(); // keep identity, not the last GPU frame
        state_ = CaptureState::paused;
        return false;
    }
    return true;
}

std::optional<OwnedFrame> CaptureSession::poll(Clock::time_point now) {
    if (cancelled() || state_ == CaptureState::idle || state_ == CaptureState::exhausted ||
        (state_ == CaptureState::retry_wait && now < due_)) return {};
    error_.reset();
    selection_error_.reset();
    if (!target_) {
        // Unlike interactive selection, count minimized matches too: never substitute a
        // restored sibling when the intended window may simply be minimized.
        for (const auto& w : list_windows()) {
            if (!matches(w, query_)) continue;
            if (target_) {
                target_ = 0;
                selection_error_ = SelectError::ambiguous;
                break;
            }
            target_ = w.handle;
            pid_ = w.process_id;
        }
        if (!target_) {
            if (!selection_error_) selection_error_ = SelectError::not_found;
            retry(now);
            return {};
        }
    }
    if (!check_target(now) || cancelled()) return {};
    if (!backend_) {
        auto opened = factory_(target_, source_);
        if (cancelled()) return {};
        if (!opened || !*opened) {
            error_ = opened ? CaptureError::unavailable : opened.error();
            retry(now);
            return {};
        }
        if (!check_target(now)) return {};
        backend_ = std::move(*opened);
    }
    auto frame = backend_->grab_client();
    if (cancelled() || !check_target(now)) return {};
    if (!frame) {
        error_ = frame.error();
        // Keep the pin while the OS still reports the same window and process.
        retry(now);
        return {};
    }
    auto& d = frame->descriptor;
    if (validate_frame(d, frame->pixels.size()) != FrameError::ok || d.monotonic_ns < last_ns_ ||
        (backend_id_ && d.frame_id < *backend_id_)) {
        error_ = CaptureError::untrusted_frame;
        retry(now);
        return {};
    }
    if (backend_id_ == d.frame_id) return {}; // unchanged WGC frame
    backend_id_ = d.frame_id;
    last_ns_ = d.monotonic_ns;
    d.frame_id = ++sequence_;
    retries_ = 0;
    state_ = CaptureState::active;
    return std::move(*frame);
}
} // namespace analyzer
