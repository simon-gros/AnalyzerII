#pragma once
// Windows.Graphics.Capture backend (P02.02). See docs/CAPTURE.md.
#include "analyzer/capture.hpp"
#include "analyzer/windows.hpp"
#include <cstdint>
#include <expected>
#include <memory>

namespace analyzer {

class WgcCaptureBackend final : public CaptureBackend {
public:
    struct Options {
        std::uint32_t frame_timeout_ms = 1000; // wait for a first or size-matching frame
        bool hide_border = false;              // keep the Windows capture indicator by default
        bool capture_cursor = false;
    };

    struct Stats {
        std::uint64_t frames_received = 0;    // distinct frames delivered by Windows
        std::uint64_t pool_recreations = 0;   // after the window changed size
        std::uint64_t device_recreations = 0; // after device loss (or reset_device)
        std::uint64_t close_timeouts = 0;     // session closes abandoned after the shutdown bound
    };

    // Whether Windows.Graphics.Capture is available on this host.
    [[nodiscard]] static bool supported() noexcept;

    // Open, use and destroy on a single thread. Requires per-monitor DPI awareness.
    [[nodiscard]] static std::expected<std::unique_ptr<WgcCaptureBackend>, CaptureError> open(WindowHandle window,
                                                                                             Options options);
    [[nodiscard]] static std::expected<std::unique_ptr<WgcCaptureBackend>, CaptureError> open(WindowHandle window) {
        return open(window, Options{});
    }

    ~WgcCaptureBackend() override;
    WgcCaptureBackend(const WgcCaptureBackend&) = delete;
    WgcCaptureBackend& operator=(const WgcCaptureBackend&) = delete;

    [[nodiscard]] std::string_view name() const noexcept override { return "wgc"; }
    [[nodiscard]] std::expected<ClientSize, CaptureError> client_size() override;
    // Copies a client region from the newest frame. If the window has not changed since the
    // previous grab, the same frame (same frame_id and timestamp) is returned.
    [[nodiscard]] std::expected<OwnedFrame, CaptureError> grab(const Region& region) override;

    // Rebuilds the D3D11 device and capture session, as done automatically after device loss.
    [[nodiscard]] bool reset_device();
    [[nodiscard]] Stats stats() const noexcept;

private:
    struct Impl;
    explicit WgcCaptureBackend(std::unique_ptr<Impl> impl);
    std::unique_ptr<Impl> impl_;
};

} // namespace analyzer