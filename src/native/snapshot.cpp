#include "analyzer/snapshot.hpp"
#include <charconv>
#include <cmath>

namespace analyzer {
std::optional<double> parse_measurement(std::string_view text) {
    if (text.empty()) return std::nullopt;
    double value{};
    const auto* end = text.data() + text.size();
    const auto result = std::from_chars(text.data(), end, value);
    if (result.ec != std::errc{} || result.ptr != end || !std::isfinite(value))
        return std::nullopt;
    return value;
}
}
