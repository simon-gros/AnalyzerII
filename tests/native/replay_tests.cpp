#include "analyzer/bmp.hpp"
#include "analyzer/replay.hpp"
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

namespace {
using namespace analyzer;
namespace fs = std::filesystem;

int failures = 0;

void expect(bool condition, std::string_view what) {
    if (!condition) {
        ++failures;
        std::cerr << "FAILED: " << what << '\n';
    }
}

// --- BMP builder for decoder tests -------------------------------------------------------

struct BmpSpec {
    std::int32_t width = 3;
    std::int32_t height = 2;
    std::uint16_t bits = 24;
    std::uint32_t compression = 0;
    std::uint32_t header_size = 40;
    std::uint16_t planes = 1;
    std::uint32_t masks[4] = {0x00FF0000u, 0x0000FF00u, 0x000000FFu, 0xFF000000u};
    bool masks_after_header = false; // 40-byte header with BI_BITFIELDS
    std::int64_t offset_adjust = 0;
    std::int64_t trim = 0; // bytes removed from the end
};

void put16(std::vector<std::byte>& b, std::uint32_t v) {
    b.push_back(std::byte(v & 0xFF));
    b.push_back(std::byte((v >> 8) & 0xFF));
}
void put32(std::vector<std::byte>& b, std::uint32_t v) {
    put16(b, v & 0xFFFF);
    put16(b, v >> 16);
}

// Pixel (x, y) in image coordinates (y = 0 at the top) gets B=x*10+y, G=100+x, R=200+y, A=50+x+y.
std::vector<std::byte> make_bmp(const BmpSpec& s) {
    std::vector<std::byte> b;
    const std::int64_t w = s.width > 0 ? s.width : 0;
    const std::int64_t h = s.height < 0 ? -std::int64_t{s.height} : s.height;
    const std::int64_t stride = (w * s.bits + 31) / 32 * 4;
    const std::uint32_t extra = s.masks_after_header ? 12 : 0;
    const auto offset = static_cast<std::uint32_t>(14 + s.header_size + extra + s.offset_adjust);
    b.push_back(std::byte{'B'});
    b.push_back(std::byte{'M'});
    put32(b, 0);
    put32(b, 0);
    put32(b, offset);
    put32(b, s.header_size);
    put32(b, static_cast<std::uint32_t>(s.width));
    put32(b, static_cast<std::uint32_t>(s.height));
    put16(b, s.planes);
    put16(b, s.bits);
    put32(b, s.compression);
    for (int i = 0; i < 5; ++i) put32(b, 0);
    if (s.header_size >= 108) {
        for (const auto m : s.masks) put32(b, m);
        while (b.size() < 14 + s.header_size) b.push_back(std::byte{0});
    }
    if (s.masks_after_header)
        for (int i = 0; i < 3; ++i) put32(b, s.masks[i]);
    b.resize(offset, std::byte{0});
    if (h > 0 && w > 0 && h <= 64 && w <= 64) {
        for (std::int64_t row = 0; row < h; ++row) {
            const std::int64_t y = s.height < 0 ? row : h - 1 - row;
            std::int64_t written = 0;
            for (std::int64_t x = 0; x < w; ++x) {
                b.push_back(std::byte(static_cast<std::uint8_t>(x * 10 + y)));
                b.push_back(std::byte(static_cast<std::uint8_t>(100 + x)));
                b.push_back(std::byte(static_cast<std::uint8_t>(200 + y)));
                written += 3;
                if (s.bits == 32) {
                    b.push_back(std::byte(static_cast<std::uint8_t>(50 + x + y)));
                    ++written;
                }
            }
            for (; written < stride; ++written) b.push_back(std::byte{0xEE}); // row padding
        }
    }
    b.resize(static_cast<std::size_t>(static_cast<std::int64_t>(b.size()) - s.trim));
    return b;
}

std::string decode_result(const BmpSpec& s) {
    const auto bytes = make_bmp(s);
    const auto image = decode_bmp(bytes);
    return image ? "ok" : std::string(to_string(image.error()));
}

void bmp_decoder_tests() {
    // Valid layouts decode to the same logical pixels.
    for (const BmpSpec spec : {BmpSpec{}, BmpSpec{.height = -2}, BmpSpec{.bits = 32}, BmpSpec{.height = -2, .bits = 32},
                               BmpSpec{.bits = 32, .compression = 3, .header_size = 108},
                               BmpSpec{.bits = 32, .compression = 3, .header_size = 124},
                               BmpSpec{.bits = 32, .compression = 3, .masks_after_header = true}}) {
        const auto bytes = make_bmp(spec);
        const auto image = decode_bmp(bytes);
        expect(image.has_value(), "valid BMP decodes");
        if (!image) continue;
        expect(image->width == 3 && image->height == 2 && image->pixels.size() == 24, "decoded size");
        const bool file_alpha = spec.compression == 3 && !spec.masks_after_header;
        bool pixels_ok = true;
        for (std::uint32_t y = 0; y < 2; ++y)
            for (std::uint32_t x = 0; x < 3; ++x) {
                const std::byte* p = image->pixels.data() + (y * 3 + x) * 4;
                pixels_ok = pixels_ok && p[0] == std::byte(x * 10 + y) && p[1] == std::byte(100 + x) &&
                            p[2] == std::byte(200 + y) &&
                            p[3] == (file_alpha ? std::byte(50 + x + y) : std::byte{0xFF});
            }
        expect(pixels_ok, "decoded pixels are top-down BGRA with the right alpha");
    }

    struct Case {
        BmpSpec spec;
        std::string_view expected;
    };
    const Case cases[] = {
        {BmpSpec{.trim = 1}, "truncated"},
        {BmpSpec{.offset_adjust = 1}, "ok"}, // padding before the pixels is allowed
        {BmpSpec{.offset_adjust = 1, .trim = 1}, "truncated"},
        {BmpSpec{.offset_adjust = -1}, "bad_offset"},
        {BmpSpec{.header_size = 12}, "unsupported_header"},
        {BmpSpec{.header_size = 56}, "unsupported_header"},
        {BmpSpec{.bits = 8}, "unsupported_format"},
        {BmpSpec{.bits = 16}, "unsupported_format"},
        {BmpSpec{.compression = 1}, "unsupported_format"},
        {BmpSpec{.compression = 3}, "unsupported_format"},
        {BmpSpec{.planes = 2}, "unsupported_format"},
        {BmpSpec{.bits = 32, .compression = 3, .header_size = 108, .masks = {0xFF, 0xFF00, 0xFF0000, 0}},
         "unsupported_format"},
        {BmpSpec{.bits = 32, .compression = 3, .header_size = 108, .masks = {0x00FF0000u, 0x0000FF00u, 0xFFu, 0xFFu}},
         "unsupported_format"},
        {BmpSpec{.width = 0}, "invalid_dimensions"},
        {BmpSpec{.width = -3}, "invalid_dimensions"},
        {BmpSpec{.height = 0}, "invalid_dimensions"},
        {BmpSpec{.width = 16385}, "too_large"},
        {BmpSpec{.height = -16385}, "too_large"},
        {BmpSpec{.height = INT32_MIN}, "too_large"},
        {BmpSpec{.width = INT32_MAX, .height = INT32_MAX}, "too_large"},
        {BmpSpec{.width = 16384, .height = 16384, .bits = 32}, "truncated"},
    };
    for (const auto& c : cases) {
        const auto actual = decode_result(c.spec);
        expect(actual == c.expected, std::string("decode: expected ") + std::string(c.expected) + ", got " + actual);
    }

    // Short and malformed files never read out of bounds.
    const auto valid = make_bmp(BmpSpec{});
    for (std::size_t n = 0; n < valid.size(); ++n) {
        const auto image = decode_bmp(std::span(valid).first(n));
        expect(!image.has_value(), "every truncated prefix is rejected");
    }
    auto bad = valid;
    bad[0] = std::byte{'X'};
    expect(decode_bmp(bad).error() == BmpError::bad_signature, "bad signature");
    auto far = valid;
    for (int i = 10; i < 14; ++i) far[static_cast<std::size_t>(i)] = std::byte{0xFF}; // pixel offset 0xFFFFFFFF
    expect(decode_bmp(far).error() == BmpError::truncated, "pixel offset beyond the end of the file");
}

// --- manifest ------------------------------------------------------------------------------

std::string manifest_result(std::string_view text) {
    const auto parsed = parse_manifest(text);
    if (parsed) return "ok:" + std::to_string(parsed->size());
    return std::string(to_string(parsed.error().error)) + "@" + std::to_string(parsed.error().line);
}

void manifest_tests() {
    const std::string h = std::string(kReplayManifestHeader) + "\n";
    struct Case {
        std::string text;
        std::string expected;
    };
    const Case cases[] = {
        {h + "1\t0\ta.bmp\n2\t10\tb.bmp\n", "ok:2"},
        {h + "# comment\n\n1\t0\ta.bmp\r\n2\t10\tb.bmp", "ok:2"},
        {h + "1\t0\ta.bmp\n2\t0\tb.bmp\n", "ok:2"},
        {"", "bad_header@1"},
        {"1\t0\ta.bmp\n", "bad_header@1"},
        {"# analyzer-replay v2\n1\t0\ta.bmp\n", "bad_header@1"},
        {h, "empty@0"},
        {h + "# only a comment\n", "empty@0"},
        {h + "1\t0\n", "malformed_line@2"},
        {h + "1\t0\ta.bmp\textra\n", "malformed_line@2"},
        {h + "1 0 a.bmp\n", "malformed_line@2"},
        {h + "-1\t0\ta.bmp\n", "malformed_line@2"},
        {h + "+1\t0\ta.bmp\n", "malformed_line@2"},
        {h + "1\t\ta.bmp\n", "malformed_line@2"},
        {h + "1\t18446744073709551616\ta.bmp\n", "malformed_line@2"},
        {h + "1\t0\t\n", "bad_file_name@2"},
        {h + "1\t0\t../a.bmp\n", "bad_file_name@2"},
        {h + "1\t0\tsub/a.bmp\n", "bad_file_name@2"},
        {h + "1\t0\tsub\\a.bmp\n", "bad_file_name@2"},
        {h + "1\t0\tC:a.bmp\n", "bad_file_name@2"},
        {h + "1\t0\t..\n", "bad_file_name@2"},
        {h + "1\t0\ta.bmp.\n", "bad_file_name@2"},
        {h + "1\t0\ta.bmp \n", "bad_file_name@2"},
        {h + "1\t0\ta.bmp\n1\t10\tb.bmp\n", "frame_id_not_increasing@3"},
        {h + "2\t0\ta.bmp\n1\t10\tb.bmp\n", "frame_id_not_increasing@3"},
        {h + "1\t10\ta.bmp\n2\t9\tb.bmp\n", "timestamp_regressed@3"},
    };
    for (const auto& c : cases) {
        const auto actual = manifest_result(c.text);
        expect(actual == c.expected, "manifest: expected " + c.expected + ", got " + actual);
    }
}

// --- player --------------------------------------------------------------------------------

void player_tests() {
    ReplayPlayer p({100, 200, 200, 500});
    expect(p.state() == PlaybackState::paused && p.clock_ns() == 100, "starts paused at the first timestamp");
    expect(!p.next_due(), "nothing is delivered while paused");
    p.advance(1000);
    expect(p.clock_ns() == 100, "advance is ignored while paused");

    p.play();
    expect(p.next_due() == 0u, "first frame is due immediately");
    expect(!p.next_due(), "second frame not due yet");
    p.advance(99);
    expect(!p.next_due(), "still not due at 199");
    p.advance(1);
    expect(p.next_due() == 1u && p.next_due() == 2u, "frames with equal timestamps are delivered in order");
    expect(!p.next_due(), "nothing more until 500");

    p.pause();
    p.advance(10'000);
    expect(!p.next_due() && p.clock_ns() == 200, "pause freezes the clock");
    expect(p.step() == 3u && p.clock_ns() == 500, "step delivers the next frame and moves the clock to it");
    expect(p.state() == PlaybackState::ended, "end of stream after the last frame");
    expect(!p.step() && !p.next_due(), "nothing after end of stream");
    p.play();
    expect(p.state() == PlaybackState::ended, "play does not leave the ended state");

    p.rewind();
    expect(p.state() == PlaybackState::paused && p.position() == 0 && p.clock_ns() == 100, "rewind");
    expect(p.step() == 0u && p.state() == PlaybackState::paused, "step from the start");

    ReplayPlayer saturating({0, UINT64_MAX});
    saturating.play();
    expect(saturating.next_due() == 0u, "first");
    saturating.advance(UINT64_MAX);
    saturating.advance(UINT64_MAX);
    expect(saturating.clock_ns() == UINT64_MAX && saturating.next_due() == 1u, "clock saturates instead of wrapping");

    ReplayPlayer empty({});
    expect(empty.state() == PlaybackState::ended && !empty.step(), "an empty replay is ended");
}

// --- fixture replay ------------------------------------------------------------------------

std::string hex(std::uint64_t v) {
    char buf[17];
    std::snprintf(buf, sizeof buf, "%016llx", static_cast<unsigned long long>(v));
    return buf;
}

std::vector<std::string> replay_digests(const fs::path& dir) {
    std::vector<std::string> out;
    const auto source = ReplaySource::open(dir);
    if (!source) {
        out.push_back(std::string("open failed: ") + std::string(to_string(source.error().error)));
        return out;
    }
    std::vector<std::uint64_t> times;
    for (const auto& e : source->entries()) times.push_back(e.monotonic_ns);
    ReplayPlayer player(times);
    player.play();
    // Drive the virtual clock in fixed 10 ms ticks; output must not depend on the tick size.
    while (player.state() != PlaybackState::ended) {
        while (const auto index = player.next_due()) {
            const auto frame = source->load(*index);
            if (!frame) {
                out.push_back("load failed");
                return out;
            }
            const auto& d = frame->descriptor;
            out.push_back(std::to_string(d.frame_id) + "\t" + std::to_string(d.monotonic_ns) + "\t" +
                          std::to_string(d.width) + "\t" + std::to_string(d.height) + "\t" +
                          hex(fnv1a64(frame->pixels)));
        }
        player.advance(10'000'000);
    }
    return out;
}

void fixture_tests(const fs::path& dir) {
    std::ifstream in(dir / "expected.tsv");
    std::vector<std::string> expected;
    for (std::string line; std::getline(in, line);)
        if (!line.empty() && line.front() != '#') {
            // Columns 1-5; later columns (luma_sum) are checked by the ABI tests.
            std::size_t end = 0;
            for (int tabs = 0; tabs < 5 && end != std::string::npos; ++tabs) end = line.find('\t', end == 0 ? 0 : end + 1);
            expected.push_back(line.substr(0, end));
        }
    expect(expected.size() == 5, "expected.tsv has 5 frames");
    const auto first = replay_digests(dir);
    expect(first == expected, "replay matches the independently computed digests");
    if (first != expected)
        for (const auto& l : first) std::cerr << "  got: " << l << '\n';
    expect(replay_digests(dir) == first, "a second replay is identical");
}

void on_disk_error_tests(const fs::path& fixture) {
    const fs::path tmp = fs::temp_directory_path() / ("analyzer-replay-test-" + std::to_string(std::rand()) +
                                                      std::to_string(reinterpret_cast<std::uintptr_t>(&tmp)));
    fs::create_directories(tmp);
    const auto write = [&](const std::string& name, const std::string& text) {
        std::ofstream(tmp / name, std::ios::binary) << text;
    };
    expect(ReplaySource::open(tmp).error().error == ManifestError::io_error, "missing manifest");

    write("replay.tsv", std::string(kReplayManifestHeader) + "\n1\t0\tmissing.bmp\n2\t1\tshort.bmp\n3\t2\tok.bmp\n");
    fs::copy_file(fixture / "f0001.bmp", tmp / "ok.bmp");
    {
        std::ifstream src(fixture / "f0001.bmp", std::ios::binary);
        std::string bytes((std::istreambuf_iterator<char>(src)), std::istreambuf_iterator<char>());
        write("short.bmp", bytes.substr(0, bytes.size() - 1));
    }
    const auto source = ReplaySource::open(tmp);
    expect(source.has_value(), "manifest with missing files still opens; files are checked on load");
    if (source) {
        const auto missing = source->load(0);
        expect(!missing && missing.error().error == ReplayError::io_error, "missing file -> io_error");
        const auto shorter = source->load(1);
        expect(!shorter && shorter.error().error == ReplayError::decode_failed &&
                   shorter.error().bmp == BmpError::truncated,
               "truncated file -> decode_failed/truncated");
        expect(source->load(2).has_value(), "valid file loads");
        expect(source->load(3).error().error == ReplayError::index_out_of_range, "index out of range");
    }
    std::error_code ec;
    fs::remove_all(tmp, ec);
}
} // namespace

int main(int argc, char** argv) {
    if (argc < 2) {
        std::cerr << "usage: replay-tests <tests/fixtures/replay/basic>\n";
        return 1;
    }
    const fs::path fixture = argv[1];
    bmp_decoder_tests();
    manifest_tests();
    player_tests();
    fixture_tests(fixture);
    on_disk_error_tests(fixture);
    if (failures != 0) {
        std::cerr << failures << " failure(s)\n";
        return 1;
    }
    std::cout << "replay tests passed\n";
    return 0;
}