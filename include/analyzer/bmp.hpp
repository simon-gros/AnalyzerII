#pragma once
// Strict BMP decoder for replay fixtures (P01.03). See docs/REPLAY.md.
#include <cstddef>
#include <cstdint>
#include <expected>
#include <span>
#include <string_view>
#include <vector>

namespace analyzer {

enum class BmpError : std::uint32_t {
    truncated = 1,
    bad_signature,
    unsupported_header,
    unsupported_format,
    invalid_dimensions,
    too_large,
    bad_offset,
};

[[nodiscard]] std::string_view to_string(BmpError error) noexcept;

// Decoded image: BGRA8, rows top-down, stride width * 4.
struct Image {
    std::uint32_t width = 0;
    std::uint32_t height = 0;
    std::vector<std::byte> pixels;
};

// Accepts uncompressed 24-bit and 32-bit images (BI_RGB) and 32-bit BI_BITFIELDS with the
// standard BGRA masks, with a 40-, 108- or 124-byte info header, stored bottom-up or top-down.
// For 32-bit BI_RGB and for bit fields without an alpha mask, alpha is set to 255.
// Width and height are limited to kMaxFrameDimension. Never reads outside `file`.
[[nodiscard]] std::expected<Image, BmpError> decode_bmp(std::span<const std::byte> file);

} // namespace analyzer