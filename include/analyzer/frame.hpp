#pragma once
// Frame and region contract (P01.01). See docs/FRAME_CONTRACT.md.
#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>
#include <string_view>
#include <vector>

namespace analyzer {

inline constexpr std::uint32_t kFrameContractVersion = 1;
inline constexpr std::uint32_t kPixelFormatBgra8 = 1;
inline constexpr std::uint32_t kBytesPerPixelBgra8 = 4;
inline constexpr std::uint32_t kMaxFrameDimension = 16384;
inline constexpr std::uint64_t kMaxFrameBytes = std::uint64_t{1} << 30;

// Describes one captured frame. Plain value type; the pixel buffer is owned by the producer
// and passed separately. Pixels are physical client pixels, rows top-down.
struct FrameDescriptor {
    std::uint64_t frame_id = 0;     // strictly increasing per source
    std::uint64_t monotonic_ns = 0; // capture time on a monotonic clock, never wall time
    std::uint32_t width = 0;        // pixels
    std::uint32_t height = 0;       // pixels
    std::uint32_t stride_bytes = 0; // bytes from the start of one row to the next
    std::uint32_t format = kPixelFormatBgra8;
};

// Rectangle in frame pixel coordinates. Signed so that invalid values from configuration or
// arithmetic stay visible and are rejected instead of wrapping.
struct Region {
    std::int32_t x = 0;
    std::int32_t y = 0;
    std::int32_t width = 0;
    std::int32_t height = 0;
};

enum class FrameError : std::uint32_t {
    ok = 0,
    unsupported_format,
    empty_dimensions,
    dimensions_too_large,
    stride_too_small,
    stride_misaligned,
    frame_too_large,
    buffer_too_small,
};

enum class RegionError : std::uint32_t {
    ok = 0,
    negative_origin,
    empty_size,
    out_of_bounds,
};

enum class OrderError : std::uint32_t {
    ok = 0,
    frame_id_not_increasing,
    timestamp_regressed,
};

// Borrowed view of a region's pixels; valid only while the source buffer is.
struct RegionView {
    const std::byte* data = nullptr;
    std::uint32_t width = 0;
    std::uint32_t height = 0;
    std::uint32_t stride_bytes = 0;
};

[[nodiscard]] std::string_view to_string(FrameError error) noexcept;
[[nodiscard]] std::string_view to_string(RegionError error) noexcept;
[[nodiscard]] std::string_view to_string(OrderError error) noexcept;

// Bytes a valid frame occupies: stride_bytes * height (the last row includes its padding).
[[nodiscard]] std::uint64_t required_bytes(const FrameDescriptor& frame) noexcept;

// Checks the descriptor and that buffer_bytes holds the whole frame. Larger buffers are allowed.
[[nodiscard]] FrameError validate_frame(const FrameDescriptor& frame, std::uint64_t buffer_bytes) noexcept;

// Checks that the region lies entirely inside a frame of the given size.
[[nodiscard]] RegionError validate_region(const Region& region, std::uint32_t frame_width,
                                          std::uint32_t frame_height) noexcept;

// Checks that next may follow previous from the same source.
[[nodiscard]] OrderError check_order(const FrameDescriptor& previous, const FrameDescriptor& next) noexcept;

// Returns a view only when both the frame and the region validate.
[[nodiscard]] std::optional<RegionView> view_region(const FrameDescriptor& frame, std::span<const std::byte> pixels,
                                                    const Region& region) noexcept;

// A frame together with its pixels (BGRA8, stride descriptor.stride_bytes).
struct OwnedFrame {
    FrameDescriptor descriptor;
    std::vector<std::byte> pixels;
};

// Copies a region into a new tightly packed frame (stride = width * 4) with the same id and
// timestamp. Returns nullopt unless both the frame and the region are valid; never clips.
[[nodiscard]] std::optional<OwnedFrame> copy_region(const FrameDescriptor& frame, std::span<const std::byte> pixels,
                                                    const Region& region);

} // namespace analyzer