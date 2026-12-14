#include "analyzer/replay.hpp"
#include <charconv>
#include <fstream>
#include <limits>
#include <system_error>
#include <utility>

namespace analyzer {
namespace {

// Largest BMP accepted: a maximum-size frame plus generous room for headers.
constexpr std::uint64_t kMaxReplayFileBytes = kMaxFrameBytes + 65536;
constexpr std::size_t kMaxFileNameBytes = 255;

std::optional<std::uint64_t> parse_u64(std::string_view text) {
    std::uint64_t value = 0;
    const auto* end = text.data() + text.size();
    const auto result = std::from_chars(text.data(), end, value);
    if (text.empty() || result.ec != std::errc{} || result.ptr != end) return std::nullopt;
    return value;
}

} // namespace

std::string_view to_string(ManifestError error) noexcept {
    switch (error) {
    case ManifestError::io_error: return "io_error";
    case ManifestError::bad_header: return "bad_header";
    case ManifestError::malformed_line: return "malformed_line";
    case ManifestError::bad_file_name: return "bad_file_name";
    case ManifestError::frame_id_not_increasing: return "frame_id_not_increasing";
    case ManifestError::timestamp_regressed: return "timestamp_regressed";
    case ManifestError::empty: return "empty";
    }
    return "unknown";
}

std::string_view to_string(ReplayError error) noexcept {
    switch (error) {
    case ReplayError::io_error: return "io_error";
    case ReplayError::file_too_large: return "file_too_large";
    case ReplayError::decode_failed: return "decode_failed";
    case ReplayError::invalid_frame: return "invalid_frame";
    case ReplayError::index_out_of_range: return "index_out_of_range";
    }
    return "unknown";
}

std::string_view to_string(PlaybackState state) noexcept {
    switch (state) {
    case PlaybackState::paused: return "paused";
    case PlaybackState::playing: return "playing";
    case PlaybackState::ended: return "ended";
    }
    return "unknown";
}

bool is_plain_file_name(std::string_view name) noexcept {
    if (name.empty() || name.size() > kMaxFileNameBytes || name == "." || name == "..") return false;
    for (const char c : name) {
        const auto u = static_cast<unsigned char>(c);
        if (u < 0x20 || u == 0x7F) return false;
        switch (c) {
        case '/': case '\\': case ':': case '*': case '?': case '"': case '<': case '>': case '|': return false;
        default: break;
        }
    }
    // Windows ignores trailing dots and spaces, which would let two names refer to one file.
    return name.back() != '.' && name.back() != ' ';
}

std::expected<std::vector<ReplayEntry>, ManifestIssue> parse_manifest(std::string_view text) {
    std::vector<ReplayEntry> entries;
    std::size_t line_no = 0;
    bool header_seen = false;
    while (!text.empty()) {
        const auto newline = text.find('\n');
        std::string_view line = text.substr(0, newline);
        text = newline == std::string_view::npos ? std::string_view{} : text.substr(newline + 1);
        ++line_no;
        if (!line.empty() && line.back() == '\r') line.remove_suffix(1);
        if (!header_seen) {
            if (line != kReplayManifestHeader) return std::unexpected(ManifestIssue{ManifestError::bad_header, line_no});
            header_seen = true;
            continue;
        }
        if (line.empty() || line.front() == '#') continue;

        const auto tab1 = line.find('\t');
        const auto tab2 = tab1 == std::string_view::npos ? tab1 : line.find('\t', tab1 + 1);
        if (tab2 == std::string_view::npos || line.find('\t', tab2 + 1) != std::string_view::npos)
            return std::unexpected(ManifestIssue{ManifestError::malformed_line, line_no});
        const auto frame_id = parse_u64(line.substr(0, tab1));
        const auto monotonic_ns = parse_u64(line.substr(tab1 + 1, tab2 - tab1 - 1));
        const std::string_view file = line.substr(tab2 + 1);
        if (!frame_id || !monotonic_ns) return std::unexpected(ManifestIssue{ManifestError::malformed_line, line_no});
        if (!is_plain_file_name(file)) return std::unexpected(ManifestIssue{ManifestError::bad_file_name, line_no});

        if (!entries.empty()) {
            FrameDescriptor previous{};
            previous.frame_id = entries.back().frame_id;
            previous.monotonic_ns = entries.back().monotonic_ns;
            FrameDescriptor next{};
            next.frame_id = *frame_id;
            next.monotonic_ns = *monotonic_ns;
            switch (check_order(previous, next)) {
            case OrderError::ok: break;
            case OrderError::frame_id_not_increasing:
                return std::unexpected(ManifestIssue{ManifestError::frame_id_not_increasing, line_no});
            case OrderError::timestamp_regressed:
                return std::unexpected(ManifestIssue{ManifestError::timestamp_regressed, line_no});
            }
        }
        entries.push_back(ReplayEntry{*frame_id, *monotonic_ns, std::string(file)});
    }
    if (!header_seen) return std::unexpected(ManifestIssue{ManifestError::bad_header, 1});
    if (entries.empty()) return std::unexpected(ManifestIssue{ManifestError::empty, 0});
    return entries;
}

std::expected<ReplaySource, ManifestIssue> ReplaySource::open(const std::filesystem::path& directory) {
    std::ifstream in(directory / kReplayManifestName, std::ios::binary);
    if (!in) return std::unexpected(ManifestIssue{ManifestError::io_error, 0});
    const std::string text((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
    if (in.bad()) return std::unexpected(ManifestIssue{ManifestError::io_error, 0});
    auto entries = parse_manifest(text);
    if (!entries) return std::unexpected(entries.error());
    return ReplaySource(directory, std::move(*entries));
}

std::expected<ReplayFrame, ReplayIssue> ReplaySource::load(std::size_t index) const {
    if (index >= entries_.size()) return std::unexpected(ReplayIssue{ReplayError::index_out_of_range, {}});
    const ReplayEntry& entry = entries_[index];
    const auto path = directory_ / entry.file;

    std::error_code ec;
    const auto size = std::filesystem::file_size(path, ec);
    if (ec) return std::unexpected(ReplayIssue{ReplayError::io_error, {}});
    if (size > kMaxReplayFileBytes) return std::unexpected(ReplayIssue{ReplayError::file_too_large, {}});

    std::vector<std::byte> bytes(static_cast<std::size_t>(size));
    std::ifstream in(path, std::ios::binary);
    if (!in.read(reinterpret_cast<char*>(bytes.data()), static_cast<std::streamsize>(bytes.size())))
        return std::unexpected(ReplayIssue{ReplayError::io_error, {}});

    auto image = decode_bmp(bytes);
    if (!image) return std::unexpected(ReplayIssue{ReplayError::decode_failed, image.error()});

    ReplayFrame frame;
    frame.descriptor.frame_id = entry.frame_id;
    frame.descriptor.monotonic_ns = entry.monotonic_ns;
    frame.descriptor.width = image->width;
    frame.descriptor.height = image->height;
    frame.descriptor.stride_bytes = image->width * kBytesPerPixelBgra8;
    frame.descriptor.format = kPixelFormatBgra8;
    frame.pixels = std::move(image->pixels);
    if (validate_frame(frame.descriptor, frame.pixels.size()) != FrameError::ok)
        return std::unexpected(ReplayIssue{ReplayError::invalid_frame, {}});
    return frame;
}

ReplayPlayer::ReplayPlayer(std::vector<std::uint64_t> timestamps_ns) : timestamps_(std::move(timestamps_ns)) {
    rewind();
}

void ReplayPlayer::rewind() noexcept {
    next_ = 0;
    clock_ns_ = timestamps_.empty() ? 0 : timestamps_.front();
    state_ = timestamps_.empty() ? PlaybackState::ended : PlaybackState::paused;
}

void ReplayPlayer::play() noexcept {
    if (state_ == PlaybackState::paused) state_ = PlaybackState::playing;
}

void ReplayPlayer::pause() noexcept {
    if (state_ == PlaybackState::playing) state_ = PlaybackState::paused;
}

void ReplayPlayer::advance(std::uint64_t delta_ns) noexcept {
    if (state_ != PlaybackState::playing) return;
    clock_ns_ = delta_ns > std::numeric_limits<std::uint64_t>::max() - clock_ns_
        ? std::numeric_limits<std::uint64_t>::max()
        : clock_ns_ + delta_ns;
}

std::size_t ReplayPlayer::deliver() noexcept {
    const std::size_t index = next_++;
    if (next_ == timestamps_.size()) state_ = PlaybackState::ended;
    return index;
}

std::optional<std::size_t> ReplayPlayer::next_due() noexcept {
    if (state_ != PlaybackState::playing || timestamps_[next_] > clock_ns_) return std::nullopt;
    return deliver();
}

std::optional<std::size_t> ReplayPlayer::step() noexcept {
    if (state_ == PlaybackState::ended) return std::nullopt;
    state_ = PlaybackState::paused;
    if (timestamps_[next_] > clock_ns_) clock_ns_ = timestamps_[next_];
    return deliver();
}

std::uint64_t fnv1a64(std::span<const std::byte> data) noexcept {
    std::uint64_t hash = 0xcbf29ce484222325ull;
    for (const std::byte b : data) {
        hash ^= std::to_integer<std::uint64_t>(b);
        hash *= 0x100000001b3ull;
    }
    return hash;
}

} // namespace analyzer