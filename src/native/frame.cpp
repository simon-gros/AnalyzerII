#include "analyzer/frame.hpp"
#include <cstring>

namespace analyzer {

std::string_view to_string(FrameError error) noexcept {
    switch (error) {
    case FrameError::ok: return "ok";
    case FrameError::unsupported_format: return "unsupported_format";
    case FrameError::empty_dimensions: return "empty_dimensions";
    case FrameError::dimensions_too_large: return "dimensions_too_large";
    case FrameError::stride_too_small: return "stride_too_small";
    case FrameError::stride_misaligned: return "stride_misaligned";
    case FrameError::frame_too_large: return "frame_too_large";
    case FrameError::buffer_too_small: return "buffer_too_small";
    }
    return "unknown";
}

std::string_view to_string(RegionError error) noexcept {
    switch (error) {
    case RegionError::ok: return "ok";
    case RegionError::negative_origin: return "negative_origin";
    case RegionError::empty_size: return "empty_size";
    case RegionError::out_of_bounds: return "out_of_bounds";
    }
    return "unknown";
}

std::string_view to_string(OrderError error) noexcept {
    switch (error) {
    case OrderError::ok: return "ok";
    case OrderError::frame_id_not_increasing: return "frame_id_not_increasing";
    case OrderError::timestamp_regressed: return "timestamp_regressed";
    }
    return "unknown";
}

std::uint64_t required_bytes(const FrameDescriptor& frame) noexcept {
    // Both factors are 32-bit, so the 64-bit product cannot overflow.
    return std::uint64_t{frame.stride_bytes} * frame.height;
}

FrameError validate_frame(const FrameDescriptor& frame, std::uint64_t buffer_bytes) noexcept {
    if (frame.format != kPixelFormatBgra8) return FrameError::unsupported_format;
    if (frame.width == 0 || frame.height == 0) return FrameError::empty_dimensions;
    if (frame.width > kMaxFrameDimension || frame.height > kMaxFrameDimension)
        return FrameError::dimensions_too_large;
    if (frame.stride_bytes < std::uint64_t{frame.width} * kBytesPerPixelBgra8) return FrameError::stride_too_small;
    if (frame.stride_bytes % kBytesPerPixelBgra8 != 0) return FrameError::stride_misaligned;
    const std::uint64_t required = required_bytes(frame);
    if (required > kMaxFrameBytes) return FrameError::frame_too_large;
    if (buffer_bytes < required) return FrameError::buffer_too_small;
    return FrameError::ok;
}

RegionError validate_region(const Region& region, std::uint32_t frame_width, std::uint32_t frame_height) noexcept {
    if (region.x < 0 || region.y < 0) return RegionError::negative_origin;
    if (region.width <= 0 || region.height <= 0) return RegionError::empty_size;
    // Widen before adding so that large values cannot overflow.
    const std::int64_t right = std::int64_t{region.x} + region.width;
    const std::int64_t bottom = std::int64_t{region.y} + region.height;
    if (right > std::int64_t{frame_width} || bottom > std::int64_t{frame_height}) return RegionError::out_of_bounds;
    return RegionError::ok;
}

OrderError check_order(const FrameDescriptor& previous, const FrameDescriptor& next) noexcept {
    if (next.frame_id <= previous.frame_id) return OrderError::frame_id_not_increasing;
    if (next.monotonic_ns < previous.monotonic_ns) return OrderError::timestamp_regressed;
    return OrderError::ok;
}

std::optional<RegionView> view_region(const FrameDescriptor& frame, std::span<const std::byte> pixels,
                                      const Region& region) noexcept {
    if (validate_frame(frame, pixels.size()) != FrameError::ok) return std::nullopt;
    if (validate_region(region, frame.width, frame.height) != RegionError::ok) return std::nullopt;
    // Offsets are bounded by kMaxFrameBytes after validation.
    const std::uint64_t offset = std::uint64_t(region.y) * frame.stride_bytes + std::uint64_t(region.x) * kBytesPerPixelBgra8;
    return RegionView{pixels.data() + offset, static_cast<std::uint32_t>(region.width),
                      static_cast<std::uint32_t>(region.height), frame.stride_bytes};
}

std::optional<OwnedFrame> copy_region(const FrameDescriptor& frame, std::span<const std::byte> pixels,
                                      const Region& region) {
    const auto view = view_region(frame, pixels, region);
    if (!view) return std::nullopt;
    OwnedFrame out;
    out.descriptor = frame;
    out.descriptor.width = view->width;
    out.descriptor.height = view->height;
    out.descriptor.stride_bytes = view->width * kBytesPerPixelBgra8;
    const std::size_t row = out.descriptor.stride_bytes;
    out.pixels.resize(row * view->height);
    for (std::uint32_t y = 0; y < view->height; ++y)
        std::memcpy(out.pixels.data() + y * row, view->data + std::size_t{y} * view->stride_bytes, row);
    return out;
}

} // namespace analyzer