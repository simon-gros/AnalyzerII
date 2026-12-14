#include "analyzer/capture.hpp"

#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

namespace analyzer {

std::string_view to_string(CaptureError error) noexcept {
    switch (error) {
    case CaptureError::unavailable: return "unavailable";
    case CaptureError::target_gone: return "target_gone";
    case CaptureError::target_minimized: return "target_minimized";
    case CaptureError::empty_client: return "empty_client";
    case CaptureError::region_out_of_bounds: return "region_out_of_bounds";
    case CaptureError::capture_failed: return "capture_failed";
    case CaptureError::end_of_stream: return "end_of_stream";
    case CaptureError::untrusted_frame: return "untrusted_frame";
    }
    return "unknown";
}

std::expected<OwnedFrame, CaptureError> CaptureBackend::grab_client() {
    const auto size = client_size();
    if (!size) return std::unexpected(size.error());
    if (size->width == 0 || size->height == 0) return std::unexpected(CaptureError::empty_client);
    if (size->width > kMaxFrameDimension || size->height > kMaxFrameDimension)
        return std::unexpected(CaptureError::capture_failed);
    return grab(Region{0, 0, static_cast<std::int32_t>(size->width), static_cast<std::int32_t>(size->height)});
}

std::expected<ReplayCaptureBackend, ManifestIssue> ReplayCaptureBackend::open(const std::filesystem::path& directory) {
    auto source = ReplaySource::open(directory);
    if (!source) return std::unexpected(source.error());
    return ReplayCaptureBackend(std::move(*source));
}

std::expected<const OwnedFrame*, CaptureError> ReplayCaptureBackend::current() {
    if (index_ >= source_.size()) return std::unexpected(CaptureError::end_of_stream);
    if (loaded_index_ != index_) {
        auto frame = source_.load(index_);
        if (!frame) return std::unexpected(CaptureError::capture_failed);
        loaded_ = std::move(*frame);
        loaded_index_ = index_;
    }
    return &*loaded_;
}

std::expected<ClientSize, CaptureError> ReplayCaptureBackend::client_size() {
    const auto frame = current();
    if (!frame) return std::unexpected(frame.error());
    return ClientSize{(*frame)->descriptor.width, (*frame)->descriptor.height};
}

std::expected<OwnedFrame, CaptureError> ReplayCaptureBackend::grab(const Region& region) {
    const auto frame = current();
    if (!frame) return std::unexpected(frame.error());
    const auto& d = (*frame)->descriptor;
    if (validate_region(region, d.width, d.height) != RegionError::ok)
        return std::unexpected(CaptureError::region_out_of_bounds);
    auto copy = copy_region(d, (*frame)->pixels, region);
    if (!copy) return std::unexpected(CaptureError::capture_failed);
    return std::move(*copy);
}

bool ReplayCaptureBackend::advance() {
    if (index_ < source_.size()) ++index_;
    return index_ < source_.size();
}

std::uint64_t monotonic_now_ns() noexcept {
    static const std::uint64_t frequency = [] {
        LARGE_INTEGER f{};
        QueryPerformanceFrequency(&f); // cannot fail on Windows XP and later
        return static_cast<std::uint64_t>(f.QuadPart);
    }();
    LARGE_INTEGER c{};
    QueryPerformanceCounter(&c);
    const auto counter = static_cast<std::uint64_t>(c.QuadPart);
    // Split to avoid overflowing counter * 1e9.
    return counter / frequency * 1'000'000'000ull + counter % frequency * 1'000'000'000ull / frequency;
}

} // namespace analyzer