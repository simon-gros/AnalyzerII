#pragma once
#include "analyzer/capture.hpp"
#include "analyzer/windows.hpp"
#include <chrono>
#include <functional>
#include <memory>
#include <stop_token>

namespace analyzer {

enum class LiveSource { wgc, gdi, desktop };
enum class CaptureState { idle, selecting, active, paused, retry_wait, exhausted };

// One owner thread. Polling never sleeps for backoff. See docs/CAPTURE.md (P02.04).
class CaptureSession {
public:
    using Clock = std::chrono::steady_clock;
    using OpenResult = std::expected<std::unique_ptr<CaptureBackend>, CaptureError>;
    using Factory = std::function<OpenResult(WindowHandle, LiveSource)>;

    CaptureSession();
    explicit CaptureSession(Factory factory);
    CaptureSession(const CaptureSession&) = delete;
    CaptureSession& operator=(const CaptureSession&) = delete;

    // Explicit selection starts a new frame sequence. Invalid selection leaves the session idle.
    [[nodiscard]] bool start(WindowQuery query, LiveSource source, std::stop_token cancel = {});
    void stop() noexcept;
    [[nodiscard]] std::optional<OwnedFrame> poll(Clock::time_point now = Clock::now());
    [[nodiscard]] CaptureState state() const noexcept { return state_; }
    [[nodiscard]] WindowHandle target() const noexcept { return target_; }
    [[nodiscard]] std::optional<CaptureError> error() const noexcept { return error_; }
    [[nodiscard]] std::optional<SelectError> selection_error() const noexcept { return selection_error_; }

private:
    void release() noexcept;
    void retry(Clock::time_point now);
    bool cancelled();
    bool check_target(Clock::time_point now);

    Factory factory_;
    std::unique_ptr<CaptureBackend> backend_;
    CaptureState state_ = CaptureState::idle;
    WindowQuery query_;
    LiveSource source_ = LiveSource::wgc;
    WindowHandle target_ = 0;
    std::uint32_t pid_ = 0;
    std::stop_token cancel_;
    std::optional<CaptureError> error_;
    std::optional<SelectError> selection_error_;
    Clock::time_point due_{};
    unsigned retries_ = 0;
    std::uint64_t sequence_ = 0;
    std::uint64_t last_ns_ = 0;
    std::optional<std::uint64_t> backend_id_;
};

} // namespace analyzer
