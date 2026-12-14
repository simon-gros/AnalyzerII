// P02.01 tests: frame copies, the capture interface over replay, window matching and
// selection, the monotonic clock, and live enumeration of a window this test creates itself.
#include "analyzer/capture.hpp"
#include "analyzer/windows.hpp"

#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <cstdio>
#include <fstream>
#include <iostream>
#include <string>
#include <vector>

namespace {
using namespace analyzer;

int failures = 0;

void expect(bool condition, std::string_view what) {
    if (!condition) {
        ++failures;
        std::cerr << "FAILED: " << what << '\n';
    }
}

std::string hex(std::uint64_t v) {
    char buf[17];
    std::snprintf(buf, sizeof buf, "%016llx", static_cast<unsigned long long>(v));
    return buf;
}

void copy_region_tests() {
    // 3x2 frame with 4 bytes of row padding; byte value = buffer offset.
    const FrameDescriptor frame{9, 77, 3, 2, 16, kPixelFormatBgra8};
    std::vector<std::byte> pixels(32);
    for (std::size_t i = 0; i < pixels.size(); ++i) pixels[i] = static_cast<std::byte>(i);
    const auto copy = copy_region(frame, pixels, Region{1, 0, 2, 2});
    expect(copy.has_value(), "copy_region of a valid region");
    if (copy) {
        const auto& d = copy->descriptor;
        expect(d.frame_id == 9 && d.monotonic_ns == 77 && d.width == 2 && d.height == 2 && d.stride_bytes == 8,
               "copy keeps id and time, packs the stride");
        const std::vector<std::byte> want = {std::byte{4},  std::byte{5},  std::byte{6},  std::byte{7},
                                             std::byte{8},  std::byte{9},  std::byte{10}, std::byte{11},
                                             std::byte{20}, std::byte{21}, std::byte{22}, std::byte{23},
                                             std::byte{24}, std::byte{25}, std::byte{26}, std::byte{27}};
        expect(copy->pixels == want, "copied bytes skip padding and the first column");
        expect(validate_frame(d, copy->pixels.size()) == FrameError::ok, "copy satisfies the frame contract");
    }
    expect(!copy_region(frame, pixels, Region{2, 0, 2, 1}), "no clipping past the right edge");
    expect(!copy_region(frame, pixels, Region{-1, 0, 1, 1}), "negative origin");
    expect(!copy_region(frame, std::span(pixels).first(31), Region{0, 0, 1, 1}), "truncated source");
}

void replay_backend_tests(const std::filesystem::path& fixture) {
    auto backend = ReplayCaptureBackend::open(fixture);
    expect(backend.has_value(), "replay backend opens");
    if (!backend) return;
    CaptureBackend& capture = *backend;
    expect(capture.name() == "replay", "backend name");
    expect(backend->size() == 5, "five frames");

    std::vector<std::string> expected;
    std::ifstream in(fixture / "expected.tsv");
    for (std::string line; std::getline(in, line);)
        if (!line.empty() && line.front() != '#') expected.push_back(line);

    std::uint64_t last_id = 0;
    for (std::size_t i = 0; i < backend->size(); ++i) {
        const auto size = capture.client_size();
        const auto frame = capture.grab_client();
        expect(size.has_value() && frame.has_value(), "client size and full grab");
        if (!size || !frame) return;
        const auto& d = frame->descriptor;
        expect(d.width == size->width && d.height == size->height, "full grab covers the client area");
        expect(d.frame_id > last_id, "frame ids increase");
        last_id = d.frame_id;
        const std::string row = std::to_string(d.frame_id) + "\t" + std::to_string(d.monotonic_ns) + "\t" +
                                std::to_string(d.width) + "\t" + std::to_string(d.height) + "\t" +
                                hex(fnv1a64(frame->pixels));
        expect(i < expected.size() && expected[i].starts_with(row + "\t"), "grab_client matches expected.tsv: " + row);

        const auto again = capture.grab(Region{1, 1, 2, 1});
        expect(again && again->descriptor.frame_id == d.frame_id && again->descriptor.width == 2 &&
                   again->descriptor.height == 1,
               "a region of the same position has the same frame id");
        const auto outside = capture.grab(Region{0, 0, static_cast<std::int32_t>(size->width) + 1, 1});
        expect(!outside && outside.error() == CaptureError::region_out_of_bounds, "regions are never clipped");
        expect(backend->advance() == (i + 1 < backend->size()), "advance reports whether a frame remains");
    }
    expect(capture.grab_client().error() == CaptureError::end_of_stream, "end_of_stream after the last frame");
    expect(capture.client_size().error() == CaptureError::end_of_stream, "client size after the end");
    expect(!backend->advance(), "advance stays false");
}

WindowInfo info(std::string exe, std::string cls, std::string title, std::uint32_t w = 800, std::uint32_t h = 600,
                bool minimized = false) {
    WindowInfo i;
    i.executable = std::move(exe);
    i.class_name = std::move(cls);
    i.title = std::move(title);
    i.client_width = w;
    i.client_height = h;
    i.minimized = minimized;
    return i;
}

void selection_tests() {
    const auto game = info("Client.exe", "GameWindowClass", "Example Client - Realm 1");
    expect(matches(game, {}), "empty query matches anything");
    expect(matches(game, {"client.EXE", "", ""}), "executable is ASCII case-insensitive");
    expect(!matches(game, {"Client", "", ""}), "executable must match exactly");
    expect(matches(game, {"", "gamewindowclass", ""}), "class is case-insensitive");
    expect(matches(game, {"", "", "realm 1"}), "title substring, case-insensitive");
    expect(!matches(game, {"", "", "Realm 2"}), "title substring must occur");
    expect(!matches(game, {"Client.exe", "Other", ""}), "all fields must match");
    const auto umlaut = info("App.exe", "C", "\xC3\x84rger"); // "Ärger"
    expect(matches(umlaut, {"", "", "\xC3\x84rg"}), "non-ASCII matches exactly");
    expect(!matches(umlaut, {"", "", "\xC3\xA4rg"}), "non-ASCII is not case-folded");

    const std::vector<WindowInfo> windows = {
        game,
        info("Client.exe", "LauncherClass", "Example Launcher"),
        info("Client.exe", "GameWindowClass", "Example Client - minimized", 800, 600, true),
        info("Client.exe", "GameWindowClass", "Example Client - empty", 0, 0),
        info("Editor.exe", "Edit", "notes.txt"),
    };
    const auto one = select_window(windows, {"", "GameWindowClass", ""});
    expect(one && one->title == "Example Client - Realm 1", "minimized and empty windows are skipped");
    const auto two = select_window(windows, {"Client.exe", "", ""});
    expect(!two && two.error() == SelectError::ambiguous, "several candidates are ambiguous, not guessed");
    const auto none = select_window(windows, {"Missing.exe", "", ""});
    expect(!none && none.error() == SelectError::not_found, "no candidate");
    const auto only_minimized = select_window(windows, {"", "", "minimized"});
    expect(!only_minimized && only_minimized.error() == SelectError::not_found, "a minimized window is not selectable");
}

void clock_tests() {
    const auto a = monotonic_now_ns();
    Sleep(5);
    const auto b = monotonic_now_ns();
    expect(b > a && b - a >= 4'000'000 && b - a < 2'000'000'000, "clock advances by about the time slept");
    std::uint64_t previous = 0;
    bool monotonic = true;
    for (int i = 0; i < 100000; ++i) {
        const auto now = monotonic_now_ns();
        monotonic = monotonic && now >= previous;
        previous = now;
    }
    expect(monotonic, "clock never goes backwards");
}

// Creates a window owned by this test, measures it, and destroys it. Positioned far off-screen
// and never activated so the user's desktop is not disturbed.
void live_window_tests() {
    expect(enable_per_monitor_dpi_awareness(), "per-monitor v2 DPI awareness");

    const std::wstring cls = L"AnalyzerIITestWindow";
    WNDCLASSEXW wc{};
    wc.cbSize = sizeof wc;
    wc.lpfnWndProc = DefWindowProcW;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.lpszClassName = cls.c_str();
    RegisterClassExW(&wc);
    const std::wstring title = L"AnalyzerII capture test " + std::to_wstring(GetCurrentProcessId()) + L"-" +
                               std::to_wstring(GetTickCount64());
    HWND hwnd = CreateWindowExW(WS_EX_NOACTIVATE, cls.c_str(), title.c_str(), WS_OVERLAPPEDWINDOW, -30000, -30000, 400,
                                300, nullptr, nullptr, wc.hInstance, nullptr);
    expect(hwnd != nullptr, "test window created");
    if (!hwnd) return;
    ShowWindow(hwnd, SW_SHOWNOACTIVATE);

    // Size the client area to exactly 320 x 200 physical pixels.
    RECT window{}, client{};
    GetWindowRect(hwnd, &window);
    GetClientRect(hwnd, &client);
    const int extra_w = (window.right - window.left) - client.right;
    const int extra_h = (window.bottom - window.top) - client.bottom;
    SetWindowPos(hwnd, nullptr, 0, 0, 320 + extra_w, 200 + extra_h, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);

    std::string title_utf8; // the title is ASCII, so each UTF-16 unit is one byte
    for (const wchar_t c : title) title_utf8.push_back(static_cast<char>(c));
    const auto windows = list_windows();
    const auto selected = select_window(windows, {"", "AnalyzerIITestWindow", title_utf8});
    expect(selected.has_value(), "the test window is listed and selectable");
    if (selected) {
        expect(selected->handle == reinterpret_cast<WindowHandle>(hwnd), "handle");
        expect(selected->process_id == GetCurrentProcessId(), "process id");
        expect(selected->client_width == 320 && selected->client_height == 200, "client size in physical pixels");
        expect(selected->dpi == GetDpiForWindow(hwnd) && selected->dpi >= 96, "DPI of the window's monitor");
        expect(!selected->executable.empty() && selected->executable.ends_with(".exe"), "executable name");
        std::cout << "test window: client " << selected->client_width << "x" << selected->client_height << ", dpi "
                  << selected->dpi << " (" << selected->dpi * 100 / 96 << "% scaling)\n";
    }

    ShowWindow(hwnd, SW_SHOWMINNOACTIVE);
    const auto minimized = describe_window(reinterpret_cast<WindowHandle>(hwnd));
    expect(minimized && minimized->minimized, "describe_window reports minimized");
    const auto after_minimize = select_window(list_windows(), {"", "AnalyzerIITestWindow", title_utf8});
    expect(!after_minimize && after_minimize.error() == SelectError::not_found, "a minimized window is not selected");

    DestroyWindow(hwnd);
    expect(!describe_window(reinterpret_cast<WindowHandle>(hwnd)), "describe_window after destroy");
    UnregisterClassW(cls.c_str(), wc.hInstance);
}
} // namespace

int main(int argc, char** argv) {
    if (argc < 2) {
        std::cerr << "usage: capture-tests <tests/fixtures/replay/basic>\n";
        return 1;
    }
    copy_region_tests();
    replay_backend_tests(argv[1]);
    selection_tests();
    clock_tests();
    live_window_tests();
    if (failures != 0) {
        std::cerr << failures << " failure(s)\n";
        return 1;
    }
    std::cout << "capture tests passed\n";
    return 0;
}