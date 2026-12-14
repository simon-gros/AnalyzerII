#include "analyzer/snapshot.hpp"
#include <algorithm>
#include <charconv>
#include <cmath>
#include <cstdint>

namespace analyzer {
namespace {
// For a syntactically valid literal whose conversion is out of range, report whether
// its magnitude is below one (underflow) rather than above the double range (overflow).
bool magnitude_below_one(std::string_view text) {
    std::size_t i = 0;
    if (i < text.size() && text[i] == '-') ++i;
    std::int64_t integer_digits = 0;
    std::int64_t digit_index = 0;
    std::int64_t first_nonzero = -1;
    bool after_point = false;
    for (; i < text.size(); ++i) {
        const char c = text[i];
        if (c == '.') {
            after_point = true;
            continue;
        }
        if (c < '0' || c > '9') break;
        if (!after_point) ++integer_digits;
        if (first_nonzero < 0 && c != '0') first_nonzero = digit_index;
        ++digit_index;
    }
    std::int64_t exponent = 0;
    bool negative_exponent = false;
    if (i < text.size() && (text[i] == 'e' || text[i] == 'E')) {
        ++i;
        if (i < text.size() && (text[i] == '+' || text[i] == '-')) negative_exponent = text[i++] == '-';
        for (; i < text.size(); ++i)
            exponent = std::min<std::int64_t>(exponent * 10 + (text[i] - '0'), 1'000'000'000);
    }
    if (first_nonzero < 0) return false;
    const std::int64_t order = integer_digits - 1 - first_nonzero + (negative_exponent ? -exponent : exponent);
    return order < 0;
}
} // namespace

std::optional<double> parse_measurement(std::string_view text) {
    // from_chars rejects a leading '+'; accept exactly one, as Rust and .NET do.
    if (!text.empty() && text.front() == '+') {
        text.remove_prefix(1);
        if (!text.empty() && text.front() == '-') return std::nullopt;
    }
    if (text.empty()) return std::nullopt;
    double value{};
    const auto* end = text.data() + text.size();
    const auto result = std::from_chars(text.data(), end, value);
    if (result.ptr != end) return std::nullopt;
    if (result.ec == std::errc::result_out_of_range) {
        // Overflow is not finite; underflow rounds to signed zero, matching Rust and .NET.
        if (!magnitude_below_one(text)) return std::nullopt;
        return text.front() == '-' ? -0.0 : 0.0;
    }
    if (result.ec != std::errc{} || !std::isfinite(value)) return std::nullopt;
    return value;
}
} // namespace analyzer