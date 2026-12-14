#include "analyzer/frame.hpp"
#include <charconv>
#include <cstdint>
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

std::vector<std::string> split_tabs(const std::string& line) {
    std::vector<std::string> fields;
    std::size_t start = 0;
    for (;;) {
        const auto tab = line.find('\t', start);
        fields.push_back(line.substr(start, tab - start));
        if (tab == std::string::npos) return fields;
        start = tab + 1;
    }
}

template <typename T> T number(const std::string& text) {
    T value{};
    const auto* end = text.data() + text.size();
    const auto result = std::from_chars(text.data(), end, value);
    if (result.ec != std::errc{} || result.ptr != end) throw std::runtime_error("bad number in fixture: " + text);
    return value;
}

int run_contract(const char* path) {
    std::ifstream file(path);
    if (!file) {
        std::cerr << "cannot open contract fixture: " << path << '\n';
        return 1;
    }
    int cases = 0;
    std::string line;
    while (std::getline(file, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty() || line.front() == '#') continue;
        const auto f = split_tabs(line);
        std::string_view actual;
        std::string_view expected = f.back();
        if (f[0] == "frame" && f.size() == 7) {
            const FrameDescriptor frame{1, 0, number<std::uint32_t>(f[1]), number<std::uint32_t>(f[2]),
                                        number<std::uint32_t>(f[3]), number<std::uint32_t>(f[4])};
            actual = to_string(validate_frame(frame, number<std::uint64_t>(f[5])));
        } else if (f[0] == "region" && f.size() == 8) {
            const Region region{number<std::int32_t>(f[3]), number<std::int32_t>(f[4]), number<std::int32_t>(f[5]),
                                number<std::int32_t>(f[6])};
            actual = to_string(validate_region(region, number<std::uint32_t>(f[1]), number<std::uint32_t>(f[2])));
        } else if (f[0] == "order" && f.size() == 6) {
            FrameDescriptor previous{};
            previous.frame_id = number<std::uint64_t>(f[1]);
            previous.monotonic_ns = number<std::uint64_t>(f[2]);
            FrameDescriptor next{};
            next.frame_id = number<std::uint64_t>(f[3]);
            next.monotonic_ns = number<std::uint64_t>(f[4]);
            actual = to_string(check_order(previous, next));
        } else {
            std::cerr << "malformed fixture line: " << line << '\n';
            return 1;
        }
        ++cases;
        if (actual != expected) {
            ++failures;
            std::cerr << "contract mismatch: " << line << " -> got " << actual << '\n';
        }
    }
    if (cases == 0) {
        std::cerr << "contract fixture contained no cases\n";
        return 1;
    }
    std::cout << cases << " frame contract cases\n";
    return 0;
}

void region_view_points_at_the_right_pixels() {
    // 4x3 frame with 4 bytes of row padding; byte value = buffer offset.
    const FrameDescriptor frame{7, 100, 4, 3, 20, kPixelFormatBgra8};
    std::vector<std::byte> pixels(required_bytes(frame));
    for (std::size_t i = 0; i < pixels.size(); ++i) pixels[i] = static_cast<std::byte>(i);

    const auto view = view_region(frame, pixels, Region{1, 2, 2, 1});
    expect(view.has_value(), "view_region returns a view for a valid region");
    if (view) {
        expect(view->data == pixels.data() + 44, "view starts at y*stride + x*4");
        expect(view->width == 2 && view->height == 1 && view->stride_bytes == 20, "view keeps size and stride");
        expect(view->data[7] == std::byte{51}, "last byte of the view is the region's last pixel");
    }
    expect(!view_region(frame, pixels, Region{3, 2, 2, 1}), "region past the right edge is rejected");
    expect(!view_region(frame, std::span(pixels).first(pixels.size() - 1), Region{0, 0, 1, 1}),
           "truncated buffer is rejected");
    FrameDescriptor bad = frame;
    bad.format = 0;
    expect(!view_region(bad, pixels, Region{0, 0, 1, 1}), "unsupported format is rejected");
}
} // namespace

int main(int argc, char** argv) {
    if (argc < 2) {
        std::cerr << "usage: frame-tests <frame_contract.tsv>\n";
        return 1;
    }
    try {
        if (run_contract(argv[1]) != 0) return 1;
    } catch (const std::exception& e) {
        std::cerr << e.what() << '\n';
        return 1;
    }
    region_view_points_at_the_right_pixels();
    expect(kFrameContractVersion == 1, "contract version");
    if (failures != 0) {
        std::cerr << failures << " failure(s)\n";
        return 1;
    }
    return 0;
}