#include "analyzer/capture_session.hpp"
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <dwmapi.h>
#include <iostream>
#include <stdexcept>

namespace {
using namespace analyzer;
using namespace std::chrono_literals;
using Time = CaptureSession::Clock::time_point;
void check(bool value, const char* message) {
    if (!value) throw std::runtime_error(message);
}

LRESULT CALLBACK paint(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg == WM_PRINTCLIENT) {
        RECT area{};
        GetClientRect(hwnd, &area);
        FillRect(reinterpret_cast<HDC>(wp), &area, static_cast<HBRUSH>(GetStockObject(WHITE_BRUSH)));
        return 0;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

struct Window {
    HWND hwnd = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST, L"SessionFixture",
                                L"Lifecycle fixture", WS_POPUP, 100, 100, 240, 160, nullptr, nullptr,
                                GetModuleHandleW(nullptr), nullptr);
    Window() {
        check(hwnd != nullptr, "create");
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        UpdateWindow(hwnd);
        DwmFlush();
    }
    WindowHandle handle() const { return reinterpret_cast<WindowHandle>(hwnd); }
    void close() {
        if (hwnd) DestroyWindow(hwnd);
        hwnd = nullptr;
    }
    ~Window() { close(); }
};

struct Probe final : CaptureBackend {
    int& live;
    std::uint64_t& timestamp;
    std::stop_source* during_grab;
    Probe(int& count, std::uint64_t& ns, std::stop_source* cancel)
        : live(count), timestamp(ns), during_grab(cancel) { ++live; }
    ~Probe() override { --live; }
    std::string_view name() const noexcept override { return "probe"; }
    std::expected<ClientSize, CaptureError> client_size() override { return ClientSize{1, 1}; }
    std::expected<OwnedFrame, CaptureError> grab(const Region&) override {
        if (during_grab) during_grab->request_stop();
        return OwnedFrame{{1, timestamp, 1, 1, 4, kPixelFormatBgra8}, std::vector<std::byte>(4)};
    }
};

void exercise() {
    Window first;
    auto info = describe_window(first.handle());
    check(info && !info->executable.empty(), "fixture identity");
    const WindowQuery query{info->executable, info->class_name, info->title};
    Time now{};
    CaptureSession real;
    check(!real.poll(now) && real.state() == CaptureState::idle, "idle");
    check(!real.start({}, LiveSource::desktop), "no wildcard start");
    check(real.start(query, LiveSource::gdi), "live start");
    auto sample = real.poll(now);
    if (real.error()) std::cerr << to_string(*real.error()) << '\n';
    if (real.selection_error()) std::cerr << to_string(*real.selection_error()) << '\n';
    check(sample && sample->descriptor.width == 240 && real.target() == first.handle(), "real GDI session");
    real.stop();
    check(!real.target() && !real.poll(now), "stop");

    int live = 0, opens = 0;
    std::uint64_t timestamp = 42;
    std::stop_source* during_grab = nullptr;
    CaptureSession session([&](WindowHandle, LiveSource source) -> CaptureSession::OpenResult {
        check(source == LiveSource::wgc, "no fallback switch");
        ++opens;
        return std::make_unique<Probe>(live, timestamp, during_grab);
    });
    std::stop_source cancel;
    check(session.start(query, LiveSource::wgc, cancel.get_token()) && !live, "deferred open");
    auto initial = session.poll(now);
    check(initial && initial->descriptor.frame_id == 1 && live == 1, "initial grab");
    check(!session.poll(now) && session.state() == CaptureState::active, "duplicate suppressed");
    ShowWindow(first.hwnd, SW_SHOWMINNOACTIVE);
    Window sibling;
    check(!session.poll(now) && session.state() == CaptureState::paused && !live &&
          session.target() == first.handle(), "pause pins minimized original");
    ShowWindow(first.hwnd, SW_SHOWNOACTIVATE);
    auto restored = session.poll(now);
    check(restored && restored->descriptor.frame_id == 2 && session.target() == first.handle(), "restore");
    SetWindowTextW(first.hwnd, L"Different title");
    check(!session.poll(now) && session.state() == CaptureState::paused && !live &&
          session.target() == first.handle(), "title drift cannot redirect capture");
    first.close();
    check(!session.poll(now) && !live && session.error() == CaptureError::target_gone, "closed");
    Window duplicate;
    check(!session.poll(now + 249ms) && opens == 2, "backoff");
    now += 250ms;
    check(!session.poll(now) && session.selection_error() == SelectError::ambiguous, "ambiguous reconnect");
    duplicate.close();
    now += 500ms;
    auto reconnected = session.poll(now);
    check(reconnected && reconnected->descriptor.frame_id == 3 && session.target() == sibling.handle(), "reconnect");
    timestamp = 41;
    check(!session.poll(now) && session.error() == CaptureError::untrusted_frame && !live, "clock regression");
    cancel.request_stop();
    check(!session.poll(now) && session.state() == CaptureState::idle, "cancel during backoff");
    std::stop_source interrupt;
    during_grab = &interrupt;
    check(session.start(query, LiveSource::wgc, interrupt.get_token()), "start cancellable");
    check(!session.poll(now) && !live && session.state() == CaptureState::idle, "cancel discards in-flight frame");
    during_grab = nullptr;
    check(session.start(query, LiveSource::wgc) && session.poll(now) && live == 1, "restart");
    session.stop();
    session.stop();
    check(!live, "stop releases backend");

    int failures = 0;
    CaptureSession failing([&](WindowHandle, LiveSource) -> CaptureSession::OpenResult {
        ++failures;
        return std::unexpected(CaptureError::unavailable);
    });
    check(failing.start(query, LiveSource::desktop) && !failing.poll(now), "open failure");
    for (auto delay : {250ms, 500ms, 1000ms, 2000ms, 4000ms}) {
        const auto count = failures;
        now += delay;
        check(!failing.poll(now - 1ms) && failures == count, "no early retry");
        check(!failing.poll(now) && failures == count + 1, "one retry when due");
    }
    check(failing.state() == CaptureState::exhausted && !failing.poll(now + 1h) && failures == 6, "retry cap");
    sibling.close();
    check(session.start(query, LiveSource::wgc) && !session.poll(now) &&
          session.selection_error() == SelectError::not_found, "missing window");
}
} // namespace

int main() {
    if (!enable_per_monitor_dpi_awareness()) return 1;
    WNDCLASSW cls{};
    cls.lpfnWndProc = paint;
    cls.hbrBackground = static_cast<HBRUSH>(GetStockObject(WHITE_BRUSH));
    cls.hInstance = GetModuleHandleW(nullptr);
    cls.lpszClassName = L"SessionFixture";
    if (!RegisterClassW(&cls)) return 1;
    try { exercise(); }
    catch (const std::exception& e) {
        std::cerr << "FAILED: " << e.what() << '\n';
        return 1;
    }
}
