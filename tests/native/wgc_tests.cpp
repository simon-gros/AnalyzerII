#include "analyzer/wgc.hpp"
#define NOMINMAX
#include <windows.h>
#include <chrono>
#include <iostream>
#include <stdexcept>

namespace {
using namespace analyzer;
using Clock = std::chrono::steady_clock;
void check(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}

double elapsed(Clock::time_point start) {
    return std::chrono::duration<double, std::milli>(Clock::now() - start).count();
}

// A red marker on black makes incorrect client offsets and row pitches observable.
LRESULT CALLBACK paint(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg != WM_PAINT) return DefWindowProcW(hwnd, msg, wp, lp);
    PAINTSTRUCT ps{};
    auto dc = BeginPaint(hwnd, &ps);
    FillRect(dc, &ps.rcPaint, static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH)));
    RECT marker{40, 50, 57, 61};
    SetDCBrushColor(dc, RGB(255, 0, 0));
    FillRect(dc, &marker, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
    EndPaint(hwnd, &ps);
    return 0;
}

void exercise(HWND hwnd) {
    ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    UpdateWindow(hwnd);
    auto start = Clock::now();
    auto opened = WgcCaptureBackend::open(reinterpret_cast<WindowHandle>(hwnd));
    check(opened.has_value(), "open");
    auto& backend = **opened;
    const Region roi{39, 49, 19, 13};
    auto first = backend.grab(roi);
    check(first.has_value(), "first grab");
    std::cout << "open + first ROI ms=" << elapsed(start) << '\n';
    check(validate_frame(first->descriptor, first->pixels.size()) == FrameError::ok, "frame contract");
    for (int y = 0; y < 13; ++y) {
        for (int x = 0; x < 19; ++x) {
            auto p = first->pixels.data() + (y * 19 + x) * 4;
            const bool red = x > 0 && x < 18 && y > 0 && y < 12;
            check(p[0] == std::byte{} && p[1] == std::byte{} && (red ? p[2] > std::byte{190} : p[2] == std::byte{}),
                  "client-relative BGRA marker");
        }
    }
    check(backend.grab({-1, 0, 1, 1}) == std::unexpected(CaptureError::region_out_of_bounds), "bounds");
    start = Clock::now();
    for (int i = 0; i < 100; ++i) check(backend.grab(roi).has_value(), "staging");
    std::cout << "mean ROI readback ms=" << elapsed(start) / 100 << '\n';
    auto previous_id = first->descriptor.frame_id;
    for (int width : {800, 360}) {
        start = Clock::now();
        check(SetWindowPos(hwnd, nullptr, 0, 0, width, 320, SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOMOVE), "resize");
        UpdateWindow(hwnd);
        RECT client{};
        check(GetClientRect(hwnd, &client), "resize client rect");
        const auto before = backend.stats();
        auto full = backend.grab_client();
        const auto after = backend.stats();
        std::cout << "resize width=" << width << " client=" << client.right << 'x' << client.bottom
                  << " new frames=" << after.frames_received - before.frames_received
                  << " rebuilds=" << after.pool_recreations - before.pool_recreations
                  << " result=" << (full ? "ok" : to_string(full.error())) << '\n';
        check(full && full->descriptor.width == static_cast<unsigned>(client.right) &&
              full->descriptor.height == static_cast<unsigned>(client.bottom) &&
              full->descriptor.frame_id > previous_id && after.frames_received > before.frames_received,
              "resized frame");
        previous_id = full->descriptor.frame_id;
        std::cout << "resize + full grab ms=" << elapsed(start) << '\n';
    }
    check(backend.stats().pool_recreations >= 2, "pool rebuilds");
    const auto before_minimize = backend.stats().frames_received;
    ShowWindow(hwnd, SW_SHOWMINNOACTIVE);
    check(backend.grab(roi) == std::unexpected(CaptureError::target_minimized), "minimize");
    ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    UpdateWindow(hwnd);
    auto restored = backend.grab(roi);
    check(restored && backend.stats().frames_received > before_minimize, "restore needs a fresh frame");
    start = Clock::now();
    check(backend.reset_device(), "device rebuild");
    auto next = backend.grab(roi);
    check(next && next->descriptor.frame_id > restored->descriptor.frame_id &&
          next->descriptor.monotonic_ns >= restored->descriptor.monotonic_ns &&
          backend.stats().device_recreations == 1, "post-reset ordering");
    check(backend.stats().close_timeouts == 0, "bounded close completed");
    std::cout << "reset + grab ms=" << elapsed(start) << ", acquired=" << backend.stats().frames_received << '\n';
    DestroyWindow(hwnd);
    check(backend.grab(roi) == std::unexpected(CaptureError::target_gone), "closed");
    check(!backend.reset_device(), "cannot restart closed target");
}
} // namespace

int main() {
    std::cout << std::unitbuf;
    if (!enable_per_monitor_dpi_awareness()) return 1;
    if (!WgcCaptureBackend::supported()) return 77;
    WNDCLASSW cls{};
    cls.lpfnWndProc = paint;
    cls.hInstance = GetModuleHandleW(nullptr);
    cls.lpszClassName = L"AnalyzerWgcTest";
    if (!RegisterClassW(&cls)) return 1;
    auto hwnd = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, cls.lpszClassName, L"Capture test",
                                WS_OVERLAPPEDWINDOW, 80, 80, 480, 340, nullptr, nullptr, cls.hInstance, nullptr);
    if (!hwnd) return 1;
    try {
        exercise(hwnd);
    } catch (const std::exception& e) {
        std::cerr << "FAILED: " << e.what() << '\n';
        if (IsWindow(hwnd)) DestroyWindow(hwnd);
        return 1;
    }
}
