#include "analyzer/windows.hpp"

#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <dwmapi.h>

#include <filesystem>

namespace analyzer {
namespace {

std::string to_utf8(std::wstring_view w) {
    if (w.empty()) return {};
    const int n = WideCharToMultiByte(CP_UTF8, 0, w.data(), static_cast<int>(w.size()), nullptr, 0, nullptr, nullptr);
    if (n <= 0) return {};
    std::string s(static_cast<std::size_t>(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.data(), static_cast<int>(w.size()), s.data(), n, nullptr, nullptr);
    return s;
}

char fold(char c) noexcept { return c >= 'A' && c <= 'Z' ? static_cast<char>(c - 'A' + 'a') : c; }

bool equal_folded(std::string_view a, std::string_view b) noexcept {
    if (a.size() != b.size()) return false;
    for (std::size_t i = 0; i < a.size(); ++i)
        if (fold(a[i]) != fold(b[i])) return false;
    return true;
}

bool contains_folded(std::string_view haystack, std::string_view needle) noexcept {
    if (needle.size() > haystack.size()) return false;
    for (std::size_t i = 0; i + needle.size() <= haystack.size(); ++i)
        if (equal_folded(haystack.substr(i, needle.size()), needle)) return true;
    return false;
}

std::string executable_name(DWORD pid) {
    // Read-only query of the image path, used only to match a window selector.
    HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!process) return {};
    std::wstring path(32768, L'\0');
    DWORD length = static_cast<DWORD>(path.size());
    std::string name;
    if (QueryFullProcessImageNameW(process, 0, path.data(), &length)) {
        path.resize(length);
        name = to_utf8(std::filesystem::path(path).filename().wstring());
    }
    CloseHandle(process);
    return name;
}

bool cloaked(HWND h) noexcept {
    DWORD value = 0;
    return SUCCEEDED(DwmGetWindowAttribute(h, DWMWA_CLOAKED, &value, sizeof value)) && value != 0;
}

WindowInfo describe(HWND h) {
    WindowInfo w;
    w.handle = reinterpret_cast<WindowHandle>(h);
    DWORD pid = 0;
    GetWindowThreadProcessId(h, &pid);
    w.process_id = pid;
    w.executable = executable_name(pid);
    wchar_t cls[256]{};
    const int cls_len = GetClassNameW(h, cls, 256);
    w.class_name = to_utf8(std::wstring_view(cls, cls_len > 0 ? static_cast<std::size_t>(cls_len) : 0));
    std::wstring title(static_cast<std::size_t>(GetWindowTextLengthW(h)) + 1, L'\0');
    title.resize(static_cast<std::size_t>(GetWindowTextW(h, title.data(), static_cast<int>(title.size()))));
    w.title = to_utf8(title);
    w.minimized = IsIconic(h) != FALSE;
    RECT rc{};
    if (GetClientRect(h, &rc)) {
        w.client_width = static_cast<std::uint32_t>(rc.right > rc.left ? rc.right - rc.left : 0);
        w.client_height = static_cast<std::uint32_t>(rc.bottom > rc.top ? rc.bottom - rc.top : 0);
    }
    const UINT dpi = GetDpiForWindow(h);
    w.dpi = dpi != 0 ? dpi : 96;
    return w;
}

BOOL CALLBACK collect(HWND h, LPARAM param) {
    auto& out = *reinterpret_cast<std::vector<WindowInfo>*>(param);
    if (!is_selectable_window(reinterpret_cast<WindowHandle>(h))) return TRUE;
    out.push_back(describe(h));
    return TRUE;
}

} // namespace

std::string_view to_string(SelectError error) noexcept {
    switch (error) {
    case SelectError::not_found: return "not_found";
    case SelectError::ambiguous: return "ambiguous";
    }
    return "unknown";
}

bool enable_per_monitor_dpi_awareness() noexcept {
    // Fails harmlessly if awareness was already set (for example by a manifest).
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    return AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2) !=
           FALSE;
}

bool matches(const WindowInfo& window, const WindowQuery& query) noexcept {
    if (!query.executable.empty() && !equal_folded(window.executable, query.executable)) return false;
    if (!query.class_name.empty() && !equal_folded(window.class_name, query.class_name)) return false;
    if (!query.title_contains.empty() && !contains_folded(window.title, query.title_contains)) return false;
    return true;
}

std::expected<WindowInfo, SelectError> select_window(std::span<const WindowInfo> windows, const WindowQuery& query) {
    const WindowInfo* found = nullptr;
    for (const auto& w : windows) {
        if (!matches(w, query) || w.minimized || w.client_width == 0 || w.client_height == 0) continue;
        if (found) return std::unexpected(SelectError::ambiguous);
        found = &w;
    }
    if (!found) return std::unexpected(SelectError::not_found);
    return *found;
}

bool is_selectable_window(WindowHandle handle) noexcept {
    const auto h = reinterpret_cast<HWND>(handle);
    return IsWindowVisible(h) && !cloaked(h) && !GetWindow(h, GW_OWNER) && GetWindowTextLengthW(h) > 0;
}

std::vector<WindowInfo> list_windows() {
    std::vector<WindowInfo> out;
    EnumWindows(collect, reinterpret_cast<LPARAM>(&out));
    return out;
}

std::optional<WindowInfo> describe_window(WindowHandle handle) {
    const HWND h = reinterpret_cast<HWND>(handle);
    if (!IsWindow(h)) return std::nullopt;
    return describe(h);
}

} // namespace analyzer