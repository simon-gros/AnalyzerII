// P02 acceptance: only our own non-activating synthetic HWND. Never save pixels.
#include "analyzer/wgc.hpp"
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <dwmapi.h>
#include <chrono>
#include <iostream>
#include <stdexcept>
#include <string_view>
#include <vector>

namespace {
using namespace analyzer;
using namespace std::chrono_literals;
using Clock = std::chrono::steady_clock;
void require(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}

// Paint a sequence number as 24 black/white cells, plus a red bottom-right marker.
// A fresh timestamp alone cannot establish that the pixels are current.
LRESULT CALLBACK paint(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg != WM_PAINT) return DefWindowProcW(hwnd, msg, wp, lp);
    PAINTSTRUCT ps{};
    auto dc = BeginPaint(hwnd, &ps);
    RECT client{};
    GetClientRect(hwnd, &client);
    FillRect(dc, &client, static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH)));
    const auto code = static_cast<unsigned>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    for (int bit = 0; bit < 24; ++bit) {
        if (!(code & (1u << bit))) continue;
        RECT cell{8 + bit * 8, 8, 16 + bit * 8, 16};
        FillRect(dc, &cell, static_cast<HBRUSH>(GetStockObject(WHITE_BRUSH)));
    }
    RECT corner{client.right - 16, client.bottom - 16, client.right, client.bottom};
    SetDCBrushColor(dc, RGB(255, 0, 0));
    FillRect(dc, &corner, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
    EndPaint(hwnd, &ps);
    return 0;
}

void pump() {
    MSG msg{};
    while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
}

struct Window {
    HWND handle = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, L"AnalyzerAcceptance", L"Capture fixture",
                                  WS_POPUP, 0, 0, 320, 200, nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
    Window() { require(handle != nullptr, "create fixture"); }
    ~Window() { DestroyWindow(handle); }
    void place(int x, int y, int w, int h, HWND order = HWND_BOTTOM) const {
        require(SetWindowPos(handle, order, x, y, w, h, SWP_SHOWWINDOW | SWP_NOACTIVATE) != FALSE, "place");
        pump();
        UpdateWindow(handle);
        DwmFlush();
    }
};

struct Run {
    HWND hwnd;
    WgcCaptureBackend& backend;
    unsigned code = 0;
    std::uint64_t last_id = 0, last_ns = 0, polls = 0, duplicates = 0, pending = 0;

    void sample(unsigned width, unsigned height) {
        ++code;
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, code);
        InvalidateRect(hwnd, nullptr, FALSE);
        UpdateWindow(hwnd);
        const auto deadline = Clock::now() + 3s;
        while (Clock::now() < deadline) {
            pump();
            auto frame = backend.grab_client();
            ++polls;
            if (!frame) throw std::runtime_error(std::string(to_string(frame.error())));
            const auto& d = frame->descriptor;
            require(validate_frame(d, frame->pixels.size()) == FrameError::ok, "frame contract");
            require(d.width == width && d.height == height, "physical client dimensions");
            require(d.frame_id >= last_id && d.monotonic_ns >= last_ns, "frame order");
            if (d.frame_id == last_id) {
                require(d.monotonic_ns == last_ns, "retimestamped duplicate");
                ++duplicates;
            } else {
                last_id = d.frame_id;
                last_ns = d.monotonic_ns;
                const auto pixel = [&](unsigned x, unsigned y) {
                    return frame->pixels.data() + std::size_t{y} * d.stride_bytes + x * 4;
                };
                unsigned observed = 0;
                for (unsigned bit = 0; bit < 24; ++bit)
                    if (pixel(12 + bit * 8, 12)[1] > std::byte{127}) observed |= 1u << bit;
                if (observed == code) {
                    auto p = pixel(width - 8, height - 8);
                    require(p[2] > std::byte{180} && p[1] < std::byte{64} && p[0] < std::byte{64}, "corner marker");
                    return;
                }
                ++pending; // a prior compositor update, not a successful observation
            }
            Sleep(8);
        }
        throw std::runtime_error("fresh marker timeout");
    }
};

BOOL CALLBACK monitor(HMONITOR, HDC, LPRECT rect, LPARAM data) {
    reinterpret_cast<std::vector<RECT>*>(data)->push_back(*rect);
    return TRUE;
}

void matrix(const Window& target, Run& run) {
    std::vector<RECT> displays;
    require(EnumDisplayMonitors(nullptr, nullptr, monitor, reinterpret_cast<LPARAM>(&displays)) && !displays.empty(),
            "display enumeration");
    std::cout << "displays=" << displays.size() << '\n';
    for (const auto& r : displays) {
        target.place(r.left + 32, r.top + 32, 320, 200);
        run.sample(320, 200);
        std::cout << "monitor=" << r.right - r.left << 'x' << r.bottom - r.top
                  << " dpi=" << GetDpiForWindow(target.handle) << '\n';
        target.place(r.left + 96, r.top + 96, 320, 200);
        run.sample(320, 200);
        POINT origin{};
        require(ClientToScreen(target.handle, &origin) && origin.x == r.left + 96 && origin.y == r.top + 96, "move");
        Window cover;
        cover.place(origin.x, origin.y, 320, 200);
        target.place(origin.x, origin.y, 320, 200, cover.handle);
        struct Order { HWND cover, target; bool above; } order{cover.handle, target.handle, false};
        EnumWindows([](HWND h, LPARAM data) -> BOOL {
            auto& o = *reinterpret_cast<Order*>(data);
            if (h == o.cover) o.above = true;
            return h != o.target;
        }, reinterpret_cast<LPARAM>(&order));
        RECT a{}, b{};
        require(order.above && IsWindowVisible(cover.handle) && GetWindowRect(cover.handle, &a) &&
                GetWindowRect(target.handle, &b) && EqualRect(&a, &b), "cover order and bounds");
        run.sample(320, 200);
    }
    for (const auto [w, h] : {std::pair{1920, 1080}, {2560, 1440}, {3840, 2160}, {320, 200}}) {
        target.place(0, 0, w, h);
        run.sample(w, h);
        std::cout << "client=" << w << 'x' << h << " dpi=" << GetDpiForWindow(target.handle) << " ok\n";
    }
    ShowWindow(target.handle, SW_SHOWMINNOACTIVE);
    require(run.backend.grab_client() == std::unexpected(CaptureError::target_minimized), "minimize");
    ShowWindow(target.handle, SW_SHOWNOACTIVATE);
    target.place(32, 32, 320, 200);
    run.sample(320, 200);
    std::cout << "move cover minimize restore ok\n";
}

void soak(Run& run, std::chrono::seconds duration) {
    const auto start = Clock::now();
    auto report = start + 60s;
    const auto initial = run.code;
    do {
        const auto tick = Clock::now();
        run.sample(320, 200);
        if (Clock::now() >= report) {
            DWORD handles = 0;
            GetProcessHandleCount(GetCurrentProcess(), &handles);
            std::cout << "elapsed_s=" << std::chrono::duration_cast<std::chrono::seconds>(Clock::now() - start).count()
                      << " verified=" << run.code - initial << " handles=" << handles
                      << " gdi=" << GetGuiResources(GetCurrentProcess(), GR_GDIOBJECTS) << '\n';
            report += 60s;
        }
        while (Clock::now() < tick + 100ms) { pump(); Sleep(5); }
    } while (Clock::now() < start + duration);
    require(run.code - initial >= static_cast<unsigned>(duration.count()), "less than one verified update per second");
    std::cout << "soak_ms=" << std::chrono::duration_cast<std::chrono::milliseconds>(Clock::now() - start).count()
              << " verified=" << run.code - initial << '\n';
}
} // namespace

int main(int argc, char** argv) try {
    std::cout << std::unitbuf;
    if (argc != 2) return 2;
    const std::string_view mode = argv[1];
    if (mode != "--matrix" && mode != "--smoke" && mode != "--soak") return 2;
    require(enable_per_monitor_dpi_awareness(), "DPI v2");
    WNDCLASSW cls{};
    cls.lpfnWndProc = paint;
    cls.hInstance = GetModuleHandleW(nullptr);
    cls.lpszClassName = L"AnalyzerAcceptance";
    require(RegisterClassW(&cls) != 0, "register");
    Window target;
    target.place(32, 32, 320, 200);
    auto opened = WgcCaptureBackend::open(reinterpret_cast<WindowHandle>(target.handle));
    require(opened.has_value(), "WGC open");
    Run run{target.handle, **opened};
    std::cout << "fixture_dpi=" << GetDpiForWindow(target.handle) << '\n';
    if (mode == "--matrix") matrix(target, run);
    else soak(run, mode == "--soak" ? 1800s : 3s);
    std::cout << "polls=" << run.polls << " duplicates=" << run.duplicates << " pending=" << run.pending
              << " verified=" << run.code << '\n';
    opened->reset();
    std::cout << "backend released\n";
    return 0;
} catch (const std::exception& e) {
    std::cerr << "FAILED: " << e.what() << '\n';
    return 1;
}
