#include "capture_cli.hpp"
#include "analyzer/capture.hpp"
#include "analyzer/windows.hpp"
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <dwmapi.h>
#include <chrono>
#include <iostream>
#include <stdexcept>

namespace {
using namespace analyzer;
namespace fs = std::filesystem;
void check(bool value, const char* message) {
    if (!value) throw std::runtime_error(message);
}

LRESULT CALLBACK paint(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg != WM_PRINTCLIENT && msg != WM_PAINT) return DefWindowProcW(hwnd, msg, wp, lp);
    PAINTSTRUCT ps{};
    auto dc = msg == WM_PAINT ? BeginPaint(hwnd, &ps) : reinterpret_cast<HDC>(wp);
    RECT area{0, 0, 160, 100};
    FillRect(dc, &area, static_cast<HBRUSH>(GetStockObject(WHITE_BRUSH)));
    RECT marker{0, 0, 20, 10};
    SetDCBrushColor(dc, RGB(255, 0, 0));
    FillRect(dc, &marker, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
    if (msg == WM_PAINT) EndPaint(hwnd, &ps);
    return 0;
}

void exercise(const fs::path& temp) {
    for (auto command : {'r', 't', 'i'}) {
        check(cli::within_crop_budget(command, 1920, 1080), "ordinary crop limit");
        check(!cli::within_crop_budget(command, 2074, 1), "no implicit bar strip");
    }
    check(cli::within_crop_budget('s', 4096, 32) && cli::within_crop_budget('s', 2074, 1), "bar strip limit");
    check(!cli::within_crop_budget('s', 4097, 1) && !cli::within_crop_budget('s', 1, 33)
          && !cli::within_crop_budget('s', 0, 1) && !cli::within_crop_budget('s', 1, -1), "invalid strip");
    auto run = [&](std::initializer_list<std::wstring_view> args, const wchar_t* name) {
        return cli::capture({args.begin(), args.size()}, temp / name);
    };
    for (auto pid : {L"0", L"", L"-1", L"1x", L"4294967297"})
        check(run({L"monitor-v1", pid}, L"bad") == 2, "invalid monitor PID");
    check(run({L"shot"}, L"bad") == 2, "no implicit target");
    check(run({L"record", L"0", L"gdi", L"x", L"y"}, L"bad") == 2, "zero count");
    check(run({L"record", L"10001", L"gdi", L"x", L"y"}, L"bad") == 2, "limit");
    check(run({L"bench", L"1x", L"wgc", L"x", L"y"}, L"bad") == 2, "malformed count");
    for (auto ms : {L"0", L"600001", L"-5", L"", L"1s"})
        check(run({L"record", L"--every-ms", ms, L"2", L"gdi", L"x", L"y"}, L"bad") == 2, "bad interval");
    check(run({L"record", L"--every-ms"}, L"bad") == 2, "missing interval");
    check(run({L"bench", L"--every-ms", L"100", L"2", L"gdi", L"x", L"y"}, L"bad") == 2, "interval is record-only");
    check(run({L"shot", L"other", L"x", L"y"}, L"bad") == 2, "unknown source");
    check(run({L"shot", L"gdi", L"cli-tests.exe", L"CaptureCliFixture", L""}, L"bad") == 2, "empty title");
    check(run({L"shot", L"gdi", L"cli-tests.exe", L"NoSuchFixture"}, L"bad") == 1, "missing window");
    check(run({L"bench", L"2", L"gdi", L"cli-tests.exe", L"CaptureCliFixture"}, L"bench") == 0, "bench");
    check(fs::is_empty(temp), "no output for failures or bench");
    check(run({L"shot", L"gdi", L"cli-tests.exe", L"CaptureCliFixture", L"Synthetic"}, L"shot") == 0, "shot");
    check(run({L"record", L"3", L"gdi", L"cli-tests.exe", L"CaptureCliFixture"}, L"record") == 0, "record");
    {
        const auto started = std::chrono::steady_clock::now();
        check(run({L"record", L"--every-ms", L"300", L"3", L"gdi", L"cli-tests.exe", L"CaptureCliFixture"},
                  L"spaced") == 0,
              "spaced record");
        check(std::chrono::steady_clock::now() - started >= std::chrono::milliseconds(600), "interval honoured");
        // Spacing must hold between the saved frames' own capture timestamps, not only wall time.
        auto spaced = ReplaySource::open(fs::directory_iterator(temp / L"spaced")->path());
        check(spaced && spaced->entries().size() == 3, "spaced manifest count");
        if (spaced) {
            const auto& e = spaced->entries();
            for (std::size_t i = 1; i < e.size(); ++i)
                check(e[i].monotonic_ns - e[i - 1].monotonic_ns >= 300'000'000ULL, "captured frames are spaced");
        }
    }
    for (const auto& [folder, count] : {std::pair{L"shot", 1u}, std::pair{L"record", 3u}}) {
        const auto root = fs::directory_iterator(temp / folder)->path();
        auto source = ReplaySource::open(root);
        check(source && source->entries().size() == count, "manifest count");
        for (unsigned i = 0; i < count; ++i) {
            auto frame = source->load(i);
            check(frame && frame->descriptor.frame_id == i + 1 && frame->descriptor.width == 160 &&
                  frame->descriptor.height == 100, "recorded descriptor");
            const auto& p = frame->pixels;
            check(p[0] == std::byte{} && p[1] == std::byte{} && p[2] == std::byte{255} &&
                  p[3] == std::byte{255} && p.back() == std::byte{255} && p[p.size() - 4] == std::byte{255},
                  "BGRA, orientation and alpha");
        }
        check(run({L"replay", root.native()}, L"unused") == 0, "CLI round trip");
    }
}
} // namespace

int main() {
    if (!enable_per_monitor_dpi_awareness()) return 1;
    WNDCLASSW cls{};
    cls.lpfnWndProc = paint;
    cls.hInstance = GetModuleHandleW(nullptr);
    cls.lpszClassName = L"CaptureCliFixture";
    if (!RegisterClassW(&cls)) return 1;
    auto temp = fs::temp_directory_path() / (L"Analyzer CLI test \u017e-" + std::to_wstring(monotonic_now_ns()));
    if (!fs::create_directory(temp)) return 1;
    auto hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, cls.lpszClassName,
                                L"Synthetic CLI", WS_POPUP, 100, 100, 160, 100, nullptr, nullptr, cls.hInstance, nullptr);
    int result = 0;
    try {
        check(hwnd != nullptr, "fixture window");
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        UpdateWindow(hwnd);
        DwmFlush();
        exercise(temp);
    } catch (const std::exception& e) {
        std::cerr << "FAILED: " << e.what() << '\n';
        result = 1;
    }
    if (hwnd) DestroyWindow(hwnd);
    fs::remove_all(temp);
    return result;
}
