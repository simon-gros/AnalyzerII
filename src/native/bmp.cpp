#include "analyzer/bmp.hpp"
#include "analyzer/frame.hpp"

namespace analyzer {
namespace {

constexpr std::uint32_t kBiRgb = 0;
constexpr std::uint32_t kBiBitfields = 3;
constexpr std::uint64_t kFileHeaderBytes = 14;

std::uint32_t u16(std::span<const std::byte> b, std::size_t at) {
    return std::to_integer<std::uint32_t>(b[at]) | (std::to_integer<std::uint32_t>(b[at + 1]) << 8);
}

std::uint32_t u32(std::span<const std::byte> b, std::size_t at) {
    return u16(b, at) | (u16(b, at + 2) << 16);
}

std::int32_t i32(std::span<const std::byte> b, std::size_t at) {
    return static_cast<std::int32_t>(u32(b, at));
}

} // namespace

std::string_view to_string(BmpError error) noexcept {
    switch (error) {
    case BmpError::truncated: return "truncated";
    case BmpError::bad_signature: return "bad_signature";
    case BmpError::unsupported_header: return "unsupported_header";
    case BmpError::unsupported_format: return "unsupported_format";
    case BmpError::invalid_dimensions: return "invalid_dimensions";
    case BmpError::too_large: return "too_large";
    case BmpError::bad_offset: return "bad_offset";
    }
    return "unknown";
}

std::expected<Image, BmpError> decode_bmp(std::span<const std::byte> file) {
    if (file.size() < 2) return std::unexpected(BmpError::truncated);
    if (file[0] != std::byte{'B'} || file[1] != std::byte{'M'}) return std::unexpected(BmpError::bad_signature);
    if (file.size() < kFileHeaderBytes + 4) return std::unexpected(BmpError::truncated);
    const std::uint64_t pixel_offset = u32(file, 10);
    const std::uint64_t header_size = u32(file, 14);
    if (header_size != 40 && header_size != 108 && header_size != 124)
        return std::unexpected(BmpError::unsupported_header);
    if (file.size() < kFileHeaderBytes + header_size) return std::unexpected(BmpError::truncated);

    const std::int64_t width = i32(file, 18);
    const std::int64_t raw_height = i32(file, 22);
    const std::uint32_t planes = u16(file, 26);
    const std::uint32_t bits = u16(file, 28);
    const std::uint32_t compression = u32(file, 30);

    if (planes != 1) return std::unexpected(BmpError::unsupported_format);
    if (bits != 24 && bits != 32) return std::unexpected(BmpError::unsupported_format);

    // Masks follow a 40-byte header for BI_BITFIELDS; larger headers contain them.
    std::uint64_t masks_end = kFileHeaderBytes + header_size;
    bool alpha_from_file = false;
    if (compression == kBiBitfields) {
        if (bits != 32) return std::unexpected(BmpError::unsupported_format);
        std::size_t masks_at = static_cast<std::size_t>(kFileHeaderBytes + 40);
        if (header_size == 40) {
            masks_end += 12;
            if (file.size() < masks_end) return std::unexpected(BmpError::truncated);
        }
        const std::uint32_t red = u32(file, masks_at);
        const std::uint32_t green = u32(file, masks_at + 4);
        const std::uint32_t blue = u32(file, masks_at + 8);
        const std::uint32_t alpha = header_size == 40 ? 0 : u32(file, masks_at + 12);
        if (red != 0x00FF0000u || green != 0x0000FF00u || blue != 0x000000FFu || (alpha != 0 && alpha != 0xFF000000u))
            return std::unexpected(BmpError::unsupported_format);
        alpha_from_file = alpha != 0;
    } else if (compression != kBiRgb) {
        return std::unexpected(BmpError::unsupported_format);
    }

    // Widened to 64 bits, so INT32_MIN cannot overflow when negated.
    const bool top_down = raw_height < 0;
    const std::int64_t height = top_down ? -raw_height : raw_height;
    if (width <= 0 || height <= 0) return std::unexpected(BmpError::invalid_dimensions);
    if (width > kMaxFrameDimension || height > kMaxFrameDimension) return std::unexpected(BmpError::too_large);

    const std::uint64_t w = static_cast<std::uint64_t>(width);
    const std::uint64_t h = static_cast<std::uint64_t>(height);
    const std::uint64_t source_stride = (w * bits + 31) / 32 * 4;
    if (pixel_offset < masks_end) return std::unexpected(BmpError::bad_offset);
    if (pixel_offset > file.size() || file.size() - pixel_offset < source_stride * h)
        return std::unexpected(BmpError::truncated);

    Image image;
    image.width = static_cast<std::uint32_t>(w);
    image.height = static_cast<std::uint32_t>(h);
    image.pixels.resize(static_cast<std::size_t>(w * h * kBytesPerPixelBgra8));
    const std::size_t bytes_per_pixel = bits / 8;
    for (std::uint64_t y = 0; y < h; ++y) {
        const std::uint64_t source_row = top_down ? y : h - 1 - y;
        const std::byte* src = file.data() + pixel_offset + source_row * source_stride;
        std::byte* dst = image.pixels.data() + y * w * kBytesPerPixelBgra8;
        for (std::uint64_t x = 0; x < w; ++x, src += bytes_per_pixel, dst += 4) {
            dst[0] = src[0];
            dst[1] = src[1];
            dst[2] = src[2];
            dst[3] = alpha_from_file ? src[3] : std::byte{0xFF};
        }
    }
    return image;
}

} // namespace analyzer