#include "analyzer/gdi.hpp"
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <dwmapi.h>
#include <algorithm>

namespace analyzer {
namespace {
struct Visibility {
    HWND target;
    RECT area;
    bool reached = false;
};

bool cloaked(HWND hwnd) {
    DWORD flags = 0;
    return SUCCEEDED(DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, &flags, sizeof flags)) && flags != 0;
}

// Stop at the target. Even a small or click-through overlay can corrupt a reading.
BOOL CALLBACK inspect(HWND hwnd, LPARAM state) {
    auto& v = *reinterpret_cast<Visibility*>(state);
    if (hwnd == v.target) {
        v.reached = true;
        return FALSE;
    }
    if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return TRUE;
    RECT bounds{}, overlap{};
    if (!GetWindowRect(hwnd, &bounds)) return FALSE;
    return !IntersectRect(&overlap, &bounds, &v.area) || cloaked(hwnd);
}

std::expected<RECT, CaptureError> visible_area(HWND hwnd, const Region& r) {
    POINT p{r.x, r.y};
    if (!ClientToScreen(hwnd, &p)) return std::unexpected(CaptureError::target_gone);
    Visibility v{hwnd, {p.x, p.y, p.x + r.width, p.y + r.height}};
    MONITORINFO info{};
    info.cbSize = sizeof info;
    RECT inside{};
    const auto monitor = MonitorFromRect(&v.area, MONITOR_DEFAULTTONULL);
    if (!monitor || !GetMonitorInfoW(monitor, &info) || !IntersectRect(&inside, &info.rcMonitor, &v.area) ||
        !EqualRect(&inside, &v.area)) return std::unexpected(CaptureError::untrusted_frame);
    DWORD affinity = 0;
    RECT shape{};
    // Nonrectangular and transparent clients may expose pixels from behind the target.
    if (!IsWindowVisible(hwnd) || cloaked(hwnd) || GetWindowRgnBox(hwnd, &shape) != ERROR ||
        (GetWindowLongPtrW(hwnd, GWL_EXSTYLE) & (WS_EX_LAYERED | WS_EX_TRANSPARENT)) ||
        (GetWindowDisplayAffinity(hwnd, &affinity) && affinity != WDA_NONE))
        return std::unexpected(CaptureError::untrusted_frame);
    EnumWindows(inspect, reinterpret_cast<LPARAM>(&v));
    if (!v.reached) return std::unexpected(CaptureError::untrusted_frame);
    return v.area;
}

struct Surface {
    HDC screen = GetDC(nullptr);
    HDC memory = screen ? CreateCompatibleDC(screen) : nullptr;
    HBITMAP bitmap = nullptr;
    HGDIOBJ previous = nullptr;
    void* bits = nullptr;

    bool create(LONG width, LONG height) {
        if (!memory) return false;
        BITMAPINFO info{};
        info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = width;
        info.bmiHeader.biHeight = -height; // top down
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        bitmap = CreateDIBSection(screen, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
        if (!bitmap || !bits) return false;
        previous = SelectObject(memory, bitmap);
        return previous != nullptr;
    }
    ~Surface() {
        if (previous) SelectObject(memory, previous);
        if (bitmap) DeleteObject(bitmap);
        if (memory) DeleteDC(memory);
        if (screen) ReleaseDC(nullptr, screen);
    }
};
} // namespace

GdiCaptureBackend::GdiCaptureBackend(WindowHandle window, GdiSource source) : window_(window), source_(source) {
    DWORD pid = 0;
    GetWindowThreadProcessId(reinterpret_cast<HWND>(window_), &pid);
    pid_ = pid;
}

std::string_view GdiCaptureBackend::name() const noexcept {
    return source_ == GdiSource::desktop ? "desktop" : "gdi";
}

std::expected<ClientSize, CaptureError> GdiCaptureBackend::client_size() {
    if (!AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
        return std::unexpected(CaptureError::unavailable);
    auto hwnd = reinterpret_cast<HWND>(window_);
    DWORD pid = 0;
    RECT r{};
    if (!pid_ || !GetWindowThreadProcessId(hwnd, &pid) || pid != pid_ || !GetClientRect(hwnd, &r))
        return std::unexpected(CaptureError::target_gone);
    if (IsIconic(hwnd)) return std::unexpected(CaptureError::target_minimized);
    if (r.right <= 0 || r.bottom <= 0) return std::unexpected(CaptureError::empty_client);
    return ClientSize{static_cast<std::uint32_t>(r.right), static_cast<std::uint32_t>(r.bottom)};
}

std::expected<OwnedFrame, CaptureError> GdiCaptureBackend::grab(const Region& region) {
    auto hwnd = reinterpret_cast<HWND>(window_);
    const auto size = client_size();
    if (!size) return std::unexpected(size.error());
    if (validate_region(region, size->width, size->height) != RegionError::ok)
        return std::unexpected(CaptureError::region_out_of_bounds);
    const bool desktop = source_ == GdiSource::desktop;
    const auto w = desktop ? static_cast<std::uint32_t>(region.width) : size->width;
    const auto h = desktop ? static_cast<std::uint32_t>(region.height) : size->height;
    if (w > kMaxFrameDimension || h > kMaxFrameDimension || IsHungAppWindow(hwnd))
        return std::unexpected(CaptureError::untrusted_frame);
    if (desktop && FAILED(DwmFlush())) return std::unexpected(CaptureError::capture_failed);
    Surface surface;
    if (!surface.create(w, h)) return std::unexpected(CaptureError::capture_failed);
    // PrintWindow can report success without painting. Poison the buffer before each call.
    constexpr std::uint32_t sentinel = 0x7d13ab59;
    const auto count = std::size_t{w} * h;
    auto pixels = static_cast<std::uint32_t*>(surface.bits);
    std::fill_n(pixels, count, sentinel);
    auto before = visible_area(hwnd, region);
    if (!before) return std::unexpected(before.error());
    const auto timestamp = monotonic_now_ns();
    const BOOL ok = desktop ? BitBlt(surface.memory, 0, 0, region.width, region.height, surface.screen,
                                    before->left, before->top, SRCCOPY | CAPTUREBLT)
                            : PrintWindow(hwnd, surface.memory, PW_CLIENTONLY | PW_RENDERFULLCONTENT);
    if (!GdiFlush() || !ok) return std::unexpected(CaptureError::capture_failed);
    auto after = client_size();
    if (!after) return std::unexpected(after.error());
    auto area = visible_area(hwnd, region);
    if (!area || !EqualRect(&*before, &*area) || after->width != size->width || after->height != size->height)
        return std::unexpected(CaptureError::untrusted_frame);
    const Region crop = desktop ? Region{0, 0, region.width, region.height} : region;
    bool nonblack = false;
    for (int y = 0; y < crop.height; ++y) {
        auto row = pixels + static_cast<std::size_t>(crop.y + y) * w + crop.x;
        for (int x = 0; x < crop.width; ++x) {
            if (row[x] == sentinel) return std::unexpected(CaptureError::untrusted_frame);
            nonblack |= (row[x] & 0x00ffffff) != 0;
            row[x] |= 0xff000000; // BI_RGB has an unused high byte, not reliable alpha.
        }
    }
    if (!nonblack) return std::unexpected(CaptureError::untrusted_frame);
    FrameDescriptor desc{last_id_ + 1, timestamp, w, h, w * 4, kPixelFormatBgra8};
    auto frame = copy_region(desc, {static_cast<const std::byte*>(surface.bits), count * 4}, crop);
    if (!frame) return std::unexpected(CaptureError::capture_failed);
    ++last_id_;
    return std::move(*frame);
}
} // namespace analyzer
