#pragma once
#include <optional>
#include <string_view>

namespace analyzer {
[[nodiscard]] std::optional<double> parse_measurement(std::string_view text);
}
