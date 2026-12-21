#include "capture_cli.hpp"
#include "replay_output.hpp"
#include "analyzer/capture_session.hpp"
#include "analyzer/wgc.hpp"
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shlobj.h>
#include <algorithm>
#include <fstream>
#include <cstdint>
#include <limits>
#include <optional>
#include <fcntl.h>
#include <io.h>
#include <thread>

namespace analyzer::cli {
namespace {
namespace fs = std::filesystem;
using namespace std::chrono_literals;
using Clock = CaptureSession::Clock;
constexpr auto usage =
    "analyzer-capture windows | backends | info | replay DIRECTORY\n"
    "analyzer-capture monitor-v1 PID (one WGC status per p on stdin; EOF stops)\n"
    "analyzer-capture shot SOURCE EXE CLASS [TITLE]\n"
    "analyzer-capture record|bench COUNT SOURCE EXE CLASS [TITLE]\n"
    "analyzer-capture record --every-ms MS COUNT SOURCE EXE CLASS [TITLE]\n"
    "SOURCE: wgc, gdi or desktop. COUNT: 1..10000. TITLE: substring.\n"
    "shot and record save local BMP replay data. bench writes no images.\n";

std::string utf8(std::wstring_view text) {
    if (text.empty()) return {};
    const auto length = static_cast<int>(text.size());
    const int n = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, text.data(), length, nullptr, 0, nullptr, nullptr);
    if (!n) throw std::runtime_error("invalid Unicode argument");
    std::string result(n, '\0');
    WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, text.data(), length, result.data(), n, nullptr, nullptr);
    return result;
}

std::string field(std::string text) {
    for (char& c : text) if (static_cast<unsigned char>(c) < 32 || c == 127) c = ' ';
    return text;
}

fs::path local_root() {
    PWSTR path = nullptr;
    if (FAILED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &path)))
        throw std::runtime_error("LocalAppData unavailable");
    fs::path root(path);
    CoTaskMemFree(path);
    return root / L"AnalyzerII" / L"recordings";
}

// Windows BMP V4 with explicit BGRA masks preserves alpha through the v1 replay decoder.
void save_bmp(const fs::path& file, const OwnedFrame& frame) {
    const auto& d = frame.descriptor;
    BITMAPV4HEADER h{};
    h.bV4Size = sizeof h;
    h.bV4Width = static_cast<LONG>(d.width);
    h.bV4Height = -static_cast<LONG>(d.height);
    h.bV4Planes = 1;
    h.bV4BitCount = 32;
    h.bV4V4Compression = BI_BITFIELDS;
    h.bV4SizeImage = d.width * d.height * 4;
    h.bV4RedMask = 0xff0000;
    h.bV4GreenMask = 0xff00;
    h.bV4BlueMask = 0xff;
    h.bV4AlphaMask = 0xff000000;
    h.bV4CSType = LCS_sRGB;
    BITMAPFILEHEADER f{};
    f.bfType = 0x4d42;
    f.bfOffBits = sizeof f + sizeof h;
    f.bfSize = f.bfOffBits + h.bV4SizeImage;
    std::ofstream out;
    out.exceptions(std::ios::failbit | std::ios::badbit);
    out.open(file, std::ios::binary | std::ios::noreplace);
    out.write(reinterpret_cast<const char*>(&f), sizeof f);
    out.write(reinterpret_cast<const char*>(&h), sizeof h);
    for (std::size_t y = 0; y < d.height; ++y)
        out.write(reinterpret_cast<const char*>(frame.pixels.data() + y * d.stride_bytes), d.width * 4);
    out.close();
}

struct Recording {
    fs::path directory;
    std::ofstream manifest;
    std::uint64_t bytes = 0;
    void append(const fs::path& root, const OwnedFrame& frame) {
        if (directory.empty()) {
            const auto base = root.empty() ? local_root() : root;
            fs::create_directories(base);
            directory = base / ("capture-" + std::to_string(monotonic_now_ns()));
            if (!fs::create_directory(directory)) throw std::runtime_error("recording directory exists");
            std::cout << "directory=" << utf8(directory.native()) << std::endl;
            manifest.exceptions(std::ios::failbit | std::ios::badbit);
            manifest.open(directory / kReplayManifestName, std::ios::binary | std::ios::noreplace);
            manifest << kReplayManifestHeader << '\n';
        }
        const auto& d = frame.descriptor;
        bytes += frame.pixels.size();
        if (bytes > (2ull << 30)) throw std::runtime_error("2 GiB pixel budget exceeded");
        const auto name = "frame-" + std::to_string(d.frame_id) + ".bmp";
        save_bmp(directory / name, frame);
        manifest << d.frame_id << '\t' << d.monotonic_ns << '\t' << name << std::endl;
    }
};

// Decimal 1..max without sign, spaces or leading text; 0 means invalid.
unsigned bounded(std::wstring_view text, unsigned max) {
    unsigned value = 0;
    if (text.empty()) return 0;
    for (auto c : text) {
        if (c < L'0' || c > L'9') return 0;
        const auto digit = static_cast<unsigned>(c - L'0');
        if (value > max / 10 || (value == max / 10 && digit > max % 10)) return 0;
        value = value * 10 + digit;
    }
    return value;
}

// Private pipe protocol. The parent requests each sample; EOF never starts another grab.
int monitor(unsigned pid) {
    if (!pid) return 2;
    if (std::cin.get() != 'p') return 0;
    auto fail = [](std::string_view code) { std::cout << "v1 " << code << std::endl; return 1; };
    std::optional<WindowInfo> target;
    for (const auto& w : list_windows()) {
        if (w.process_id != pid) continue;
        if (target) return fail("ambiguous");
        target = w;
    }
    if (!target) return fail("missing");
    const auto handle = target->handle;
    auto check = [&]() -> std::string_view {
        const auto current = describe_window(handle);
        if (!current || current->process_id != pid || current->class_name != target->class_name)
            return "lost";
        if (current->minimized) return "minimized";
        if (!is_selectable_window(handle) || !current->client_width || !current->client_height) return "hidden";
        return {};
    };
    if (auto error = check(); !error.empty()) return fail(error);
    auto backend = WgcCaptureBackend::open(handle);
    if (!backend) return fail("unavailable");
    std::uint64_t last = 0;
    const auto is_crop = [](int c) { return c == 'r' || c == 't' || c == 'i' || c == 's'; };
    int request = 'p';
    do {
        Region region{0, 0, 1, 1};
        int expected_width = 0, expected_height = 0;
        if (is_crop(request)) {
            if (!(std::cin >> expected_width >> expected_height >> region.x >> region.y >> region.width >> region.height)
                || std::cin.get() != '\n' || expected_width <= 0 || expected_height <= 0
                || expected_width > 16384 || expected_height > 16384 || region.x < 0 || region.y < 0
                || !within_crop_budget(request, region.width, region.height)
                || region.x > expected_width - region.width || region.y > expected_height - region.height)
                return fail("invalid");
            if (_setmode(_fileno(stdout), _O_BINARY) == -1) return fail("unavailable");
        }
        if (auto error = check(); !error.empty()) return fail(error);
        auto size = (*backend)->client_size();
        if (!size) return fail("unavailable");
        const auto matches_size = [&](const ClientSize& actual) {
            return actual.width == static_cast<unsigned>(expected_width) && actual.height == static_cast<unsigned>(expected_height);
        };
        if (is_crop(request) && !matches_size(*size)) return fail("resized");
        auto frame = (*backend)->grab(region);
        if (auto error = check(); !error.empty()) return fail(error);
        if (!frame) return fail("unavailable");
        auto id = frame->descriptor.frame_id;
        if (is_crop(request)) {
            const auto after = (*backend)->client_size();
            if (!after || !matches_size(*after)) return fail("resized");
            const auto bytes = static_cast<std::size_t>(region.width) * region.height * 4;
            if (frame->pixels.size() != bytes) return fail("unavailable");
            if (request == 'i' || request == 's') {
                std::cout << "v2 crop " << region.x << ' ' << region.y << ' ' << region.width << ' ' << region.height
                          << ' ' << id << ' ' << frame->descriptor.monotonic_ns;
            } else {
                std::cout << "v1 crop " << region.width << ' ' << region.height;
                if (request == 't') std::cout << ' ' << frame->descriptor.monotonic_ns;
            }
            std::cout << '\n';
            std::cout.write(reinterpret_cast<const char*>(frame->pixels.data()), static_cast<std::streamsize>(bytes));
        }
        std::cout << (id == last ? "v1 unchanged " : "v1 frame ") << size->width << ' ' << size->height << std::endl;
        if (!std::cout) return 1;
        last = id;
        request = std::cin.get();
    } while (request == 'p' || is_crop(request));
    return 0;
}

int live(std::span<const std::wstring_view> args, const fs::path& root) {
    const bool save = args[0] != L"bench";
    const bool shot = args[0] == L"shot";
    const bool record = args[0] == L"record";
    args = args.subspan(1);
    unsigned count = 1;
    unsigned every_ms = 0; // record only: minimum spacing between saved frames
    if (record && !args.empty() && args.front() == L"--every-ms") {
        if (args.size() < 2 || !(every_ms = bounded(args[1], 600000))) return 2;
        args = args.subspan(2);
    }
    if (!shot) {
        if (args.empty() || !(count = bounded(args.front(), 10000))) return 2;
        args = args.subspan(1);
    }
    if (args.size() != 3 && args.size() != 4) return 2;
    if (args.size() == 4 && args[3].empty()) return 2; // never broaden an empty title argument
    LiveSource source;
    if (args[0] == L"wgc") source = LiveSource::wgc;
    else if (args[0] == L"gdi") source = LiveSource::gdi;
    else if (args[0] == L"desktop") source = LiveSource::desktop;
    else return 2;
    WindowQuery query{utf8(args[1]), utf8(args[2]), args.size() == 4 ? utf8(args[3]) : ""};
    CaptureSession session;
    if (!session.start(query, source)) return 2;
    Recording recording;
    std::vector<double> samples;
    const auto start = Clock::now();
    auto deadline = start + 10s;
    // --every-ms spacing uses the frames' own capture timestamps. A buffered source (WGC frame
    // pool) can return a frame captured just after the previous save; saving it would record a
    // frame every_ms old. Such frames are skipped and the next, fresh frame is taken instead.
    std::optional<std::uint64_t> due_ns;
    while (samples.size() < count) {
        const auto before = Clock::now();
        auto frame = session.poll(before);
        const auto after = Clock::now();
        if (frame && due_ns && frame->descriptor.monotonic_ns < *due_ns) continue;
        if (!frame) {
            // Never follow a replacement window or silently wait for an ambiguous choice.
            if (auto error = session.selection_error()) {
                std::cerr << to_string(*error) << '\n';
                return 1;
            }
            if (auto error = session.error()) {
                std::cerr << to_string(*error) << '\n';
                return 1;
            }
            if (after >= deadline) throw std::runtime_error("no new frame for 10 seconds");
            std::this_thread::sleep_for(5ms);
            continue;
        }
        samples.push_back(std::chrono::duration<double, std::milli>(after - before).count());
        if (save) recording.append(root, *frame);
        if (every_ms && samples.size() < count) {
            due_ns = frame->descriptor.monotonic_ns + std::uint64_t{every_ms} * 1'000'000;
            std::this_thread::sleep_for(std::chrono::milliseconds(every_ms));
        }
        deadline = Clock::now() + 10s;
    }
    if (save) recording.manifest.close();
    const auto seconds = std::chrono::duration<double>(Clock::now() - start).count();
    const auto first = samples.front();
    std::sort(samples.begin(), samples.end());
    std::cout << "frames=" << count << " elapsed_s=" << seconds;
    if (seconds > 0) std::cout << " delivered_fps=" << count / seconds;
    std::cout << " first_poll_ms=" << first
              << " p50_poll_ms=" << samples[(count - 1) / 2] << " p95_poll_ms=" << samples[(95 * count - 1) / 100]
              << '\n';
    return 0;
}
} // namespace

int capture(std::span<const std::wstring_view> args, const fs::path& root) try {
    if (args.size() == 1 && args[0] == L"--help") { std::cout << usage; return 0; }
    if (args.size() == 2 && args[0] == L"replay") return replay(fs::path(args[1]));
    if (args.size() == 1 && args[0] == L"info") {
        std::cout << "frame_contract=" << kFrameContractVersion << " format=BGRA8 max_dimension="
                  << kMaxFrameDimension << " replay=v1\n";
        return 0;
    }
    if (args.size() == 1 && args[0] == L"backends") {
        std::cout << "wgc=" << (WgcCaptureBackend::supported() ? "supported" : "unavailable")
                  << "\ngdi=target-dependent\ndesktop=visible-only\nreplay=offline\n";
        return 0;
    }
    if (!enable_per_monitor_dpi_awareness()) throw std::runtime_error("per-monitor DPI v2 unavailable");
    if (args.size() == 2 && args[0] == L"monitor-v1")
        return monitor(bounded(args[1], std::numeric_limits<unsigned>::max()));
    if (args.size() == 1 && args[0] == L"windows") {
        std::cout << "pid\texe\tclass\twidth\theight\tdpi\tminimized\ttitle\n";
        for (const auto& w : list_windows())
            std::cout << w.process_id << '\t' << field(w.executable) << '\t' << field(w.class_name) << '\t'
                      << w.client_width << '\t' << w.client_height << '\t' << w.dpi << '\t' << w.minimized
                      << '\t' << field(w.title) << '\n';
        return 0;
    }
    if (!args.empty() && (args[0] == L"shot" || args[0] == L"record" || args[0] == L"bench")) {
        const int result = live(args, root);
        if (result != 2) return result;
    }
    std::cerr << usage;
    return 2;
} catch (const std::exception& e) {
    std::cerr << "capture: " << e.what() << '\n';
    return 1;
}
} // namespace analyzer::cli
