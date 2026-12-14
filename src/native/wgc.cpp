#include "analyzer/wgc.hpp"

#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <unknwn.h>
#include <roapi.h>
#include <d3d11.h>
#include <dwmapi.h>
#include <dxgi1_2.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>

#include <algorithm>
#include <cstring>
#include <memory>
#include <thread>
#include <utility>

namespace analyzer {
namespace {

namespace wgc = winrt::Windows::Graphics::Capture;
namespace d3d = winrt::Windows::Graphics::DirectX::Direct3D11;
using winrt::Windows::Graphics::SizeInt32;
using winrt::Windows::Graphics::DirectX::DirectXPixelFormat;

constexpr DirectXPixelFormat kFormat = DirectXPixelFormat::B8G8R8A8UIntNormalized;

// Balance successful initialization; respect an existing STA on the calling thread.
struct Apartment {
    HRESULT result = RoInitialize(RO_INIT_MULTITHREADED);
    ~Apartment() { if (SUCCEEDED(result)) RoUninitialize(); }
    bool ready() const { return SUCCEEDED(result) || result == RPC_E_CHANGED_MODE; }
};

template <typename T> winrt::com_ptr<T> surface_texture(const d3d::IDirect3DSurface& surface) {
    auto access = surface.as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
    winrt::com_ptr<T> result;
    winrt::check_hresult(access->GetInterface(winrt::guid_of<T>(), result.put_void()));
    return result;
}

bool device_lost(HRESULT hr) { return hr == DXGI_ERROR_DEVICE_REMOVED || hr == DXGI_ERROR_DEVICE_RESET; }

// Closing the session makes a synchronous call to the capture server, which can wait on
// messages sent to this thread. Close on a worker while this thread dispatches only inbound
// sent messages (posted messages stay queued). Returns false if the bound elapsed; the
// worker is then detached and finishes or is reclaimed at process exit.
bool close_capture(wgc::GraphicsCaptureSession session, wgc::Direct3D11CaptureFramePool pool,
                   std::uint32_t bound_ms) noexcept {
    if (!session && !pool) return true;
    try {
        auto done = std::make_shared<winrt::handle>(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!*done) return false;
        std::thread worker([session = std::move(session), pool = std::move(pool), done]() mutable noexcept {
            const HRESULT init = RoInitialize(RO_INIT_MULTITHREADED);
            try {
                if (session) session.Close();
                if (pool) pool.Close();
            } catch (...) {
            }
            session = nullptr;
            pool = nullptr;
            if (SUCCEEDED(init)) RoUninitialize();
            SetEvent(done->get());
        });
        const auto deadline = GetTickCount64() + bound_ms;
        for (;;) {
            const auto now = GetTickCount64();
            if (now >= deadline) break;
            HANDLE h = done->get();
            const DWORD r = MsgWaitForMultipleObjectsEx(1, &h, static_cast<DWORD>(deadline - now), QS_SENDMESSAGE, 0);
            if (r == WAIT_OBJECT_0) {
                worker.join();
                return true;
            }
            if (r == WAIT_OBJECT_0 + 1) {
                MSG msg;
                PeekMessageW(&msg, nullptr, 0, 0, PM_NOREMOVE | PM_QS_SENDMESSAGE);
                continue;
            }
            if (r != WAIT_TIMEOUT) break;
        }
        worker.detach();
    } catch (...) {
    }
    return false;
}

} // namespace

struct WgcCaptureBackend::Impl {
    HWND hwnd = nullptr;
    Options options;
    Stats stats;

    winrt::com_ptr<ID3D11Device> device;
    winrt::com_ptr<ID3D11DeviceContext> context;
    d3d::IDirect3DDevice rt_device{nullptr};
    wgc::GraphicsCaptureItem item{nullptr};
    wgc::Direct3D11CaptureFramePool pool{nullptr};
    wgc::GraphicsCaptureSession session{nullptr};
    SizeInt32 pool_size{};

    // Newest frame, kept on the GPU after the capture frame is returned to the pool.
    winrt::com_ptr<ID3D11Texture2D> latest;
    std::uint32_t latest_width = 0;
    std::uint32_t latest_height = 0;
    std::uint64_t latest_ns = 0;
    std::uint64_t latest_id = 0;

    winrt::com_ptr<ID3D11Texture2D> staging;
    std::uint32_t staging_width = 0;
    std::uint32_t staging_height = 0;

    void stop() noexcept {
        if (!close_capture(std::exchange(session, nullptr), std::exchange(pool, nullptr), 2000))
            ++stats.close_timeouts;
        item = nullptr;
        rt_device = nullptr;
        latest = nullptr;
        staging = nullptr;
        context = nullptr;
        device = nullptr;
    }

    // Creates the device and starts the session. Throws winrt::hresult_error on failure.
    void start() {
        UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;
        winrt::check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags, nullptr, 0,
                                               D3D11_SDK_VERSION, device.put(), nullptr, context.put()));
        const auto dxgi = device.as<IDXGIDevice>();
        winrt::com_ptr<::IInspectable> inspectable;
        winrt::check_hresult(CreateDirect3D11DeviceFromDXGIDevice(dxgi.get(), inspectable.put()));
        rt_device = inspectable.as<d3d::IDirect3DDevice>();

        const auto interop = winrt::get_activation_factory<wgc::GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        winrt::check_hresult(interop->CreateForWindow(hwnd, winrt::guid_of<wgc::GraphicsCaptureItem>(),
                                                      winrt::put_abi(item)));
        if (!item) throw winrt::hresult_error(E_HANDLE);
        pool_size = item.Size();
        pool = wgc::Direct3D11CaptureFramePool::CreateFreeThreaded(rt_device, kFormat, 2, pool_size);
        session = pool.CreateCaptureSession(item);
        try {
            session.IsCursorCaptureEnabled(options.capture_cursor);
        } catch (const winrt::hresult_error&) {
        }
        if (options.hide_border) {
            try {
                session.IsBorderRequired(false); // Windows 11 and later
            } catch (const winrt::hresult_error&) {
            }
        }
        session.StartCapture();
    }

    void resize_pool(SizeInt32 size) {
        pool.Recreate(rt_device, kFormat, 2, size);
        pool_size = size;
        ++stats.pool_recreations;
    }

    // Takes the newest frame Windows delivered, if any. Returns true if a new one was taken.
    bool drain() {
        wgc::Direct3D11CaptureFrame newest{nullptr};
        while (auto frame = pool.TryGetNextFrame()) newest = frame;
        if (!newest) return false;
        const auto size = newest.ContentSize();
        if (size.Width <= 0 || size.Height <= 0) {
            latest = nullptr;
            return false;
        }
        const bool resized = size.Width != pool_size.Width || size.Height != pool_size.Height;
        auto source = surface_texture<ID3D11Texture2D>(newest.Surface());
        D3D11_TEXTURE2D_DESC desc{};
        source->GetDesc(&desc);
        const auto width = static_cast<std::uint32_t>(size.Width);
        const auto height = static_cast<std::uint32_t>(size.Height);
        const auto rebuild = [&] {
            source = nullptr;
            newest = nullptr;
            resize_pool(size);
        };
        if (desc.Width < width || desc.Height < height) {
            latest = nullptr; // growth clipped the new content; wait for a complete surface
            if (resized) rebuild();
            return false;
        }
        if (!latest || latest_width != width || latest_height != height) {
            D3D11_TEXTURE2D_DESC keep{};
            keep.Width = width;
            keep.Height = height;
            keep.MipLevels = 1;
            keep.ArraySize = 1;
            keep.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            keep.SampleDesc.Count = 1;
            keep.Usage = D3D11_USAGE_DEFAULT;
            latest = nullptr;
            winrt::check_hresult(device->CreateTexture2D(&keep, nullptr, latest.put()));
            latest_width = width;
            latest_height = height;
        }
        const D3D11_BOX box{0, 0, 0, width, height, 1};
        context->CopySubresourceRegion(latest.get(), 0, 0, 0, 0, source.get(), 0, &box);
        // SystemRelativeTime is QPC time in 100 ns units, the same clock as monotonic_now_ns().
        const auto ns = static_cast<std::uint64_t>(newest.SystemRelativeTime().count()) * 100;
        // On shrink this may be the only frame a static window produces. Keep its valid crop.
        if (resized) rebuild();
        latest_ns = std::max(latest_ns, ns);
        ++latest_id;
        ++stats.frames_received;
        return true;
    }

    struct Geometry {
        std::uint32_t client_width = 0, client_height = 0;
        std::int64_t offset_x = 0, offset_y = 0; // client origin inside the captured frame
        std::uint32_t frame_width = 0, frame_height = 0;
    };

    std::expected<Geometry, CaptureError> geometry() {
        if (!IsWindow(hwnd)) return std::unexpected(CaptureError::target_gone);
        if (IsIconic(hwnd)) {
            latest = nullptr;
            return std::unexpected(CaptureError::target_minimized);
        }
        RECT client{}, bounds{};
        POINT origin{0, 0};
        if (!GetClientRect(hwnd, &client) || !ClientToScreen(hwnd, &origin) ||
            FAILED(DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, &bounds, sizeof bounds)))
            return std::unexpected(CaptureError::target_gone);
        Geometry g;
        g.client_width = static_cast<std::uint32_t>(std::max<LONG>(client.right, 0));
        g.client_height = static_cast<std::uint32_t>(std::max<LONG>(client.bottom, 0));
        g.offset_x = origin.x - bounds.left;
        g.offset_y = origin.y - bounds.top;
        g.frame_width = static_cast<std::uint32_t>(std::max<LONG>(bounds.right - bounds.left, 0));
        g.frame_height = static_cast<std::uint32_t>(std::max<LONG>(bounds.bottom - bounds.top, 0));
        if (g.client_width == 0 || g.client_height == 0) return std::unexpected(CaptureError::empty_client);
        return g;
    }

    // Waits until the newest frame matches the window's current size (never returns a frame
    // from before a resize). Throws winrt::hresult_error on device or platform failures.
    std::expected<void, CaptureError> current_frame(const Geometry& g) {
        const auto deadline = GetTickCount64() + options.frame_timeout_ms;
        // Grow before draining: a static window may only deliver clipped frames if we
        // wait for ContentSize to announce growth. Shrink still uses the complete crop.
        if (pool && g.frame_width && g.frame_height &&
            (g.frame_width > static_cast<unsigned>(pool_size.Width) ||
             g.frame_height > static_cast<unsigned>(pool_size.Height))) {
            latest = nullptr;
            resize_pool({static_cast<int>(g.frame_width), static_cast<int>(g.frame_height)});
        }
        for (;;) {
            if (!pool) return std::unexpected(CaptureError::capture_failed);
            winrt::check_hresult(device->GetDeviceRemovedReason());
            drain();
            if (latest && latest_width == g.frame_width && latest_height == g.frame_height) return {};
            if (GetTickCount64() >= deadline) return std::unexpected(CaptureError::capture_failed);
            Sleep(1);
        }
    }

    std::expected<OwnedFrame, CaptureError> copy(const Geometry& g, const Region& region) {
        const auto x = static_cast<std::uint32_t>(g.offset_x + region.x);
        const auto y = static_cast<std::uint32_t>(g.offset_y + region.y);
        const auto w = static_cast<std::uint32_t>(region.width);
        const auto h = static_cast<std::uint32_t>(region.height);
        if (g.offset_x < 0 || g.offset_y < 0 || std::uint64_t{x} + w > latest_width ||
            std::uint64_t{y} + h > latest_height)
            return std::unexpected(CaptureError::capture_failed);
        if (!staging || staging_width != w || staging_height != h) {
            D3D11_TEXTURE2D_DESC desc{};
            desc.Width = w;
            desc.Height = h;
            desc.MipLevels = 1;
            desc.ArraySize = 1;
            desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            desc.SampleDesc.Count = 1;
            desc.Usage = D3D11_USAGE_STAGING;
            desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
            staging = nullptr;
            winrt::check_hresult(device->CreateTexture2D(&desc, nullptr, staging.put()));
            staging_width = w;
            staging_height = h;
        }
        const D3D11_BOX box{x, y, 0, x + w, y + h, 1};
        context->CopySubresourceRegion(staging.get(), 0, 0, 0, 0, latest.get(), 0, &box);
        OwnedFrame frame;
        frame.descriptor.frame_id = latest_id;
        frame.descriptor.monotonic_ns = latest_ns;
        frame.descriptor.width = w;
        frame.descriptor.height = h;
        frame.descriptor.stride_bytes = w * kBytesPerPixelBgra8;
        frame.descriptor.format = kPixelFormatBgra8;
        frame.pixels.resize(std::size_t{w} * h * kBytesPerPixelBgra8);
        D3D11_MAPPED_SUBRESOURCE mapped{};
        winrt::check_hresult(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &mapped));
        for (std::uint32_t row = 0; row < h; ++row)
            std::memcpy(frame.pixels.data() + std::size_t{row} * frame.descriptor.stride_bytes,
                        static_cast<const std::byte*>(mapped.pData) + std::size_t{row} * mapped.RowPitch,
                        frame.descriptor.stride_bytes);
        context->Unmap(staging.get(), 0);
        return frame;
    }
};

bool WgcCaptureBackend::supported() noexcept {
    try {
        // Keep the apartment alive between the capability probe and capture startup.
        static thread_local Apartment apartment;
        if (!apartment.ready()) return false;
        return wgc::GraphicsCaptureSession::IsSupported();
    } catch (...) {
        return false;
    }
}

WgcCaptureBackend::WgcCaptureBackend(std::unique_ptr<Impl> impl) : impl_(std::move(impl)) {}

WgcCaptureBackend::~WgcCaptureBackend() {
    if (impl_) impl_->stop();
}

std::expected<std::unique_ptr<WgcCaptureBackend>, CaptureError> WgcCaptureBackend::open(WindowHandle window,
                                                                                       Options options) {
    if (!supported()) return std::unexpected(CaptureError::unavailable);
    auto impl = std::make_unique<Impl>();
    impl->hwnd = reinterpret_cast<HWND>(window);
    impl->options = options;
    if (!IsWindow(impl->hwnd)) return std::unexpected(CaptureError::target_gone);
    try {
        impl->start();
    } catch (const winrt::hresult_error&) {
        impl->stop();
        return std::unexpected(CaptureError::capture_failed);
    }
    return std::unique_ptr<WgcCaptureBackend>(new WgcCaptureBackend(std::move(impl)));
}

std::expected<ClientSize, CaptureError> WgcCaptureBackend::client_size() {
    const auto g = impl_->geometry();
    if (!g) return std::unexpected(g.error());
    return ClientSize{g->client_width, g->client_height};
}

std::expected<OwnedFrame, CaptureError> WgcCaptureBackend::grab(const Region& region) {
    const auto g = impl_->geometry();
    if (!g) return std::unexpected(g.error());
    if (validate_region(region, g->client_width, g->client_height) != RegionError::ok)
        return std::unexpected(CaptureError::region_out_of_bounds);
    // One retry after rebuilding the device if the GPU was lost.
    for (int attempt = 0; attempt < 2; ++attempt) {
        try {
            if (auto ready = impl_->current_frame(*g); !ready) return std::unexpected(ready.error());
            return impl_->copy(*g, region);
        } catch (const winrt::hresult_error& e) {
            if (attempt == 0 && device_lost(e.code()) && reset_device()) continue;
            return std::unexpected(CaptureError::capture_failed);
        }
    }
    return std::unexpected(CaptureError::capture_failed);
}

bool WgcCaptureBackend::reset_device() {
    if (!IsWindow(impl_->hwnd)) return false;
    const auto keep_id = impl_->latest_id;
    const auto keep_ns = impl_->latest_ns;
    impl_->stop();
    try {
        impl_->start();
    } catch (const winrt::hresult_error&) {
        impl_->stop();
        return false;
    }
    // Frame ids and timestamps keep increasing across the rebuild.
    impl_->latest_id = keep_id;
    impl_->latest_ns = keep_ns;
    ++impl_->stats.device_recreations;
    return true;
}

WgcCaptureBackend::Stats WgcCaptureBackend::stats() const noexcept { return impl_->stats; }

} // namespace analyzer