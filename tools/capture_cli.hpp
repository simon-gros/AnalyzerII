#pragma once
#include <filesystem>
#include <span>
#include <string_view>

namespace analyzer::cli {
// Arguments exclude argv[0]. An empty root resolves to the current user's LocalAppData.
int capture(std::span<const std::wstring_view> args, const std::filesystem::path& root = {});
} // namespace analyzer::cli
