#pragma once
// Offline replay (P01.03). See docs/REPLAY.md.
#include "analyzer/bmp.hpp"
#include "analyzer/frame.hpp"
#include <cstddef>
#include <cstdint>
#include <expected>
#include <filesystem>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace analyzer {

inline constexpr std::string_view kReplayManifestHeader = "# analyzer-replay v1";
inline constexpr std::string_view kReplayManifestName = "replay.tsv";

struct ReplayEntry {
    std::uint64_t frame_id = 0;
    std::uint64_t monotonic_ns = 0;
    std::string file; // plain file name inside the replay directory
};

enum class ManifestError : std::uint32_t {
    io_error = 1,
    bad_header,
    malformed_line,
    bad_file_name,
    frame_id_not_increasing,
    timestamp_regressed,
    empty,
};

struct ManifestIssue {
    ManifestError error{};
    std::size_t line = 0; // 1-based; 0 when not tied to a line
};

[[nodiscard]] std::string_view to_string(ManifestError error) noexcept;

// Parses manifest text. Lines: "<frame_id>\t<monotonic_ns>\t<file>". Lines starting with '#'
// after the header and empty lines are ignored. Order rules follow docs/FRAME_CONTRACT.md.
[[nodiscard]] std::expected<std::vector<ReplayEntry>, ManifestIssue> parse_manifest(std::string_view text);

// A file name is accepted only if it names a file directly inside the replay directory.
[[nodiscard]] bool is_plain_file_name(std::string_view name) noexcept;

struct ReplayFrame {
    FrameDescriptor descriptor;
    std::vector<std::byte> pixels; // BGRA8, stride descriptor.stride_bytes
};

enum class ReplayError : std::uint32_t {
    io_error = 1,
    file_too_large,
    decode_failed,
    invalid_frame,
    index_out_of_range,
};

struct ReplayIssue {
    ReplayError error{};
    std::optional<BmpError> bmp; // set for decode_failed
};

[[nodiscard]] std::string_view to_string(ReplayError error) noexcept;

// Replay directory: replay.tsv plus the BMP files it lists. Frames are decoded on demand,
// so memory use does not grow with the length of the replay.
class ReplaySource {
public:
    [[nodiscard]] static std::expected<ReplaySource, ManifestIssue> open(const std::filesystem::path& directory);

    [[nodiscard]] const std::vector<ReplayEntry>& entries() const noexcept { return entries_; }
    [[nodiscard]] std::size_t size() const noexcept { return entries_.size(); }
    [[nodiscard]] std::expected<ReplayFrame, ReplayIssue> load(std::size_t index) const;

private:
    ReplaySource(std::filesystem::path directory, std::vector<ReplayEntry> entries)
        : directory_(std::move(directory)), entries_(std::move(entries)) {}

    std::filesystem::path directory_;
    std::vector<ReplayEntry> entries_;
};

enum class PlaybackState : std::uint32_t { paused = 0, playing, ended };

[[nodiscard]] std::string_view to_string(PlaybackState state) noexcept;

// Deterministic playback over frame timestamps. The virtual clock moves only when the caller
// calls advance(); nothing depends on wall time. Every frame is delivered exactly once, in order.
class ReplayPlayer {
public:
    explicit ReplayPlayer(std::vector<std::uint64_t> timestamps_ns);

    void play() noexcept;
    void pause() noexcept;
    // Back to the first frame, paused, clock at the first timestamp.
    void rewind() noexcept;
    // Moves the virtual clock forward while playing; ignored when paused or ended. Saturates.
    void advance(std::uint64_t delta_ns) noexcept;
    // While playing: the next frame whose timestamp is not after the virtual clock, if any.
    [[nodiscard]] std::optional<std::size_t> next_due() noexcept;
    // Pauses and returns the next frame regardless of time, moving the clock to its timestamp.
    [[nodiscard]] std::optional<std::size_t> step() noexcept;

    [[nodiscard]] PlaybackState state() const noexcept { return state_; }
    [[nodiscard]] std::uint64_t clock_ns() const noexcept { return clock_ns_; }
    [[nodiscard]] std::size_t position() const noexcept { return next_; }

private:
    std::size_t deliver() noexcept;

    std::vector<std::uint64_t> timestamps_;
    std::size_t next_ = 0;
    std::uint64_t clock_ns_ = 0;
    PlaybackState state_ = PlaybackState::paused;
};

// 64-bit FNV-1a, used for deterministic frame digests in tests and the replay tool.
[[nodiscard]] std::uint64_t fnv1a64(std::span<const std::byte> data) noexcept;

} // namespace analyzer