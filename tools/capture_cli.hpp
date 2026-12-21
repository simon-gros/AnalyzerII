#pragma once
#include <filesystem>
#include <span>
#include <string_view>

namespace analyzer::cli {
// Only the explicit bar-strip command may exceed the ordinary preview width.
constexpr bool within_crop_budget(int command, int width, int height) noexcept {
    if (width <= 0 || height <= 0) return false;
    if (command == 's') return width <= 4096 && height <= 32;
    return (command == 'i' || command == 't' || command == 'r') && width <= 1920 && height <= 1080;
}

// Arguments exclude argv[0]. An empty root resolves to the current user's LocalAppData.
int capture(std::span<const std::wstring_view> args, const std::filesystem::path& root = {});
} // namespace analyzer::cli
