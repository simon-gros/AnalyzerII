#pragma once
// Read-only discovery of selectable top-level windows (P02.01). See docs/CAPTURE.md.
#include <cstdint>
#include <expected>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace analyzer {

using WindowHandle = std::uintptr_t; // HWND

struct WindowInfo {
    WindowHandle handle = 0;
    std::uint32_t process_id = 0;
    std::string executable; // file name only, UTF-8; empty if the process cannot be queried
    std::string class_name; // UTF-8
    std::string title;      // UTF-8
    std::uint32_t client_width = 0;  // physical pixels
    std::uint32_t client_height = 0; // physical pixels
    std::uint32_t dpi = 96;          // 96 = 100% scaling
    bool minimized = false;
};

// Empty fields match anything. executable and class_name must match exactly, title_contains is a
// substring; ASCII letters compare case-insensitively, everything else exactly.
struct WindowQuery {
    std::string executable;
    std::string class_name;
    std::string title_contains;
};

enum class SelectError : std::uint32_t {
    not_found = 1, // no matching window that is restored and has a client area
    ambiguous,     // more than one: refine the query instead of guessing
};

[[nodiscard]] std::string_view to_string(SelectError error) noexcept;

// Makes the process per-monitor DPI aware (v2) so that window sizes are physical pixels.
// Call before measuring any window. Returns true if per-monitor v2 is in effect.
bool enable_per_monitor_dpi_awareness() noexcept;

[[nodiscard]] bool matches(const WindowInfo& window, const WindowQuery& query) noexcept;

// The single matching window that is not minimized and has a non-empty client area.
[[nodiscard]] std::expected<WindowInfo, SelectError> select_window(std::span<const WindowInfo> windows,
                                                                  const WindowQuery& query);

// Visible, uncloaked, unowned top-level windows with a non-empty title, in z-order.
[[nodiscard]] std::vector<WindowInfo> list_windows();

// Current information for one window, or nullopt if it no longer exists.
[[nodiscard]] std::optional<WindowInfo> describe_window(WindowHandle handle);

// Recheck visibility and ownership without enumerating unrelated windows.
[[nodiscard]] bool is_selectable_window(WindowHandle handle) noexcept;

} // namespace analyzer