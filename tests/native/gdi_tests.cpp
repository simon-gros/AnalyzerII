#include "analyzer/gdi.hpp"
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <dwmapi.h>
#include <iostream>
#include <stdexcept>

namespace {
using namespace analyzer;
void check(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}

void draw(HDC dc) {
    RECT background{0, 0, 500, 300}, marker{50, 40, 67, 51};
    FillRect(dc, &background, static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH)));
    SetDCBrushColor(dc, RGB(255, 0, 0));
    FillRect(dc, &marker, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
}

LRESULT CALLBACK paint(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg == WM_PRINTCLIENT) {
        draw(reinterpret_cast<HDC>(wp));
        return 0;
    }
    if (msg != WM_PAINT) return DefWindowProcW(hwnd, msg, wp, lp);
    PAINTSTRUCT ps{};
    draw(BeginPaint(hwnd, &ps));
    EndPaint(hwnd, &ps);
    return 0;
}

struct Window {
    HWND handle;
    ~Window() { if (handle) DestroyWindow(handle); }
};

void exercise(GdiSource mode) {
    constexpr DWORD style = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
    auto create = [](int x, int y, int w, int h) {
        auto hwnd = CreateWindowExW(style, L"AnalyzerGdiTest", L"Synthetic capture", WS_POPUP, x, y, w, h,
                                    nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
        check(hwnd != nullptr, "create");
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        UpdateWindow(hwnd);
        DwmFlush();
        return hwnd;
    };
    Window target{create(100, 100, 320, 200)};
    GdiCaptureBackend backend(reinterpret_cast<WindowHandle>(target.handle), mode);
    std::cout << backend.name() << '\n';
    const Region roi{49, 39, 19, 13};
    auto first = backend.grab(roi);
    if (!first) std::cerr << to_string(first.error()) << '\n';
    check(first && validate_frame(first->descriptor, first->pixels.size()) == FrameError::ok, "first frame");
    for (int y = 0; y < 13; ++y) {
        for (int x = 0; x < 19; ++x) {
            auto p = first->pixels.data() + (y * 19 + x) * 4;
            const bool red = x > 0 && x < 18 && y > 0 && y < 12;
            check(p[0] == std::byte{} && p[1] == std::byte{} && p[3] == std::byte{255} &&
                  (red ? p[2] > std::byte{190} : p[2] == std::byte{}), "BGRA marker");
        }
    }
    check(backend.grab({319, 0, 2, 1}) == std::unexpected(CaptureError::region_out_of_bounds), "bounds");
    check(backend.grab({20, 20, 3, 5}) == std::unexpected(CaptureError::untrusted_frame), "black crop");
    {
        Window cover{create(160, 125, 64, 64)};
        check(backend.grab(roi) == std::unexpected(CaptureError::untrusted_frame), "partial obstruction");
        check(backend.grab({50, 40, 4, 4}).has_value(), "clear crop beside cover");
    }
    SetWindowPos(target.handle, nullptr, 130, 110, 340, 210, SWP_NOZORDER | SWP_NOACTIVATE);
    UpdateWindow(target.handle);
    DwmFlush();
    auto next = backend.grab_client();
    check(next && next->descriptor.width == 340 && next->descriptor.height == 210 &&
          next->descriptor.frame_id == first->descriptor.frame_id + 2 &&
          next->descriptor.monotonic_ns >= first->descriptor.monotonic_ns, "resize and frame ordering");
    ShowWindow(target.handle, SW_HIDE);
    check(backend.grab(roi) == std::unexpected(CaptureError::untrusted_frame), "hidden");
    ShowWindow(target.handle, SW_SHOWNOACTIVATE);
    check(SetWindowRgn(target.handle, CreateRectRgn(0, 0, 35, 35), TRUE) != 0, "set shape");
    check(backend.grab(roi) == std::unexpected(CaptureError::untrusted_frame), "shaped window");
    ShowWindow(target.handle, SW_SHOWMINNOACTIVE);
    check(backend.grab(roi) == std::unexpected(CaptureError::target_minimized), "minimized");
    ShowWindow(target.handle, SW_HIDE);
    DestroyWindow(target.handle);
    target.handle = nullptr;
    check(backend.grab(roi) == std::unexpected(CaptureError::target_gone), "destroyed");
}
} // namespace

int main() {
    if (!enable_per_monitor_dpi_awareness()) return 1;
    WNDCLASSW cls{};
    cls.lpfnWndProc = paint;
    cls.hInstance = GetModuleHandleW(nullptr);
    cls.lpszClassName = L"AnalyzerGdiTest";
    if (!RegisterClassW(&cls)) return 1;
    try {
        exercise(GdiSource::print_window);
        exercise(GdiSource::desktop);
    } catch (const std::exception& e) {
        std::cerr << "FAILED: " << e.what() << '\n';
        return 1;
    }
}
