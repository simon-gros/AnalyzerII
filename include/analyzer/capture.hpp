#pragma once
// Capture backend abstraction (P02.01). See docs/CAPTURE.md.
#include "analyzer/frame.hpp"
#include "analyzer/replay.hpp"
#include <cstddef>
#include <cstdint>
#include <expected>
#include <filesystem>
#include <optional>
#include <string_view>

namespace analyzer {

enum class CaptureError : std::uint32_t {
    unavailable = 1,      // backend cannot work on this host
    target_gone,          // the window (or replay) no longer exists
    target_minimized,     // nothing to capture until restored
    empty_client,         // client area is 0 x 0
    region_out_of_bounds, // region not entirely inside the client area
    capture_failed,       // the platform call or decoding failed
    end_of_stream,        // replay has no more frames
    untrusted_frame,      // coverage, geometry or pixel checks failed
};

[[nodiscard]] std::string_view to_string(CaptureError error) noexcept;

struct ClientSize {
    std::uint32_t width = 0;  // physical pixels
    std::uint32_t height = 0; // physical pixels
};

// Read-only source of frames from one target. Regions are client-relative physical pixels and
// must lie inside the client area; backends never clip. Every returned frame satisfies the
// frame contract, and frame ids increase across successive grabs of new content.
// One thread at a time per backend.
class CaptureBackend {
public:
    virtual ~CaptureBackend() = default;
    [[nodiscard]] virtual std::string_view name() const noexcept = 0;
    [[nodiscard]] virtual std::expected<ClientSize, CaptureError> client_size() = 0;
    [[nodiscard]] virtual std::expected<OwnedFrame, CaptureError> grab(const Region& region) = 0;

    // The whole client area.
    [[nodiscard]] std::expected<OwnedFrame, CaptureError> grab_client();
};

// Replay through the capture interface: the current replay frame acts as the client area.
// advance() moves to the next frame; grabs of the same position return the same frame id.
class ReplayCaptureBackend final : public CaptureBackend {
public:
    [[nodiscard]] static std::expected<ReplayCaptureBackend, ManifestIssue> open(const std::filesystem::path& directory);

    [[nodiscard]] std::string_view name() const noexcept override { return "replay"; }
    [[nodiscard]] std::expected<ClientSize, CaptureError> client_size() override;
    [[nodiscard]] std::expected<OwnedFrame, CaptureError> grab(const Region& region) override;

    // Moves to the next frame; false (and end_of_stream from then on) after the last one.
    bool advance();
    [[nodiscard]] std::size_t position() const noexcept { return index_; }
    [[nodiscard]] std::size_t size() const noexcept { return source_.size(); }

private:
    explicit ReplayCaptureBackend(ReplaySource source) : source_(std::move(source)) {}
    [[nodiscard]] std::expected<const OwnedFrame*, CaptureError> current();

    ReplaySource source_;
    std::size_t index_ = 0;
    std::optional<OwnedFrame> loaded_;
    std::size_t loaded_index_ = static_cast<std::size_t>(-1);
};

// Monotonic time in nanoseconds (QueryPerformanceCounter); never wall-clock time.
[[nodiscard]] std::uint64_t monotonic_now_ns() noexcept;

} // namespace analyzer