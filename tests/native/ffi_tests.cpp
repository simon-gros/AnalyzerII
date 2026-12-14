// Integration tests for the C ABI of the Rust analysis core (P01.04). Calls the raw C
// functions directly, then checks the replay -> Rust -> events pipeline end to end.
#include "analyzer/analyzer_core.h"
#include "analyzer/pipeline.hpp"
#include <bit>
#include <charconv>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

static_assert(sizeof(analyzer_frame_desc) == 40, "analyzer_frame_desc layout is part of the ABI");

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

void expect_status(analyzer_status actual, analyzer_status expected, std::string_view what) {
    if (actual != expected) {
        ++failures;
        std::cerr << "FAILED: " << what << ": expected " << analyzer_status_name(expected) << ", got "
                  << analyzer_status_name(actual) << '\n';
    }
}

struct Session {
    analyzer_session* s = nullptr;
    Session() {
        expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, "s-1", 3, "demo", 4, ANALYZER_MODE_SYNTHETIC, 0, &s),
                      ANALYZER_OK, "create");
    }
    ~Session() { analyzer_session_destroy(s); }
    Session(const Session&) = delete;
    Session& operator=(const Session&) = delete;
};

analyzer_frame_desc desc(std::uint64_t id, std::uint64_t ns) {
    analyzer_frame_desc d{};
    d.struct_size = sizeof d;
    d.format = 1;
    d.frame_id = id;
    d.monotonic_ns = ns;
    d.width = 2;
    d.height = 1;
    d.stride_bytes = 8;
    return d;
}

const std::uint8_t kPixels[8] = {0, 0, 255, 255, 255, 255, 255, 255}; // red, white

std::vector<std::string> drain(analyzer_session* s) {
    std::vector<std::string> out;
    std::string buffer(16, '\0');
    for (;;) {
        std::size_t len = 0;
        const auto status = analyzer_session_next_event(s, buffer.data(), buffer.size(), &len);
        if (status == ANALYZER_NO_EVENT) return out;
        if (status == ANALYZER_ERR_BUFFER_TOO_SMALL) {
            buffer.resize(len);
            continue;
        }
        expect_status(status, ANALYZER_OK, "next_event while draining");
        if (status != ANALYZER_OK) return out;
        out.emplace_back(buffer.data(), len);
    }
}

void version_and_names() {
    expect(analyzer_abi_version() == ANALYZER_ABI_VERSION, "library ABI version matches the header");
    for (const analyzer_status s : {ANALYZER_OK, ANALYZER_NO_EVENT, ANALYZER_ERR_NULL_ARGUMENT, ANALYZER_ERR_INVALID_ARGUMENT,
                                    ANALYZER_ERR_VERSION_MISMATCH, ANALYZER_ERR_INVALID_FRAME, ANALYZER_ERR_OUT_OF_ORDER,
                                    ANALYZER_ERR_BUFFER_TOO_SMALL, ANALYZER_ERR_QUEUE_FULL, ANALYZER_ERR_INVALID_STATE,
                                    ANALYZER_ERR_PANIC}) {
        const char* name = analyzer_status_name(s);
        expect(name != nullptr && std::strcmp(name, "unknown") != 0, "every status has a name");
    }
    expect(std::strcmp(analyzer_status_name(12345), "unknown") == 0, "unknown status");
    expect(std::strcmp(analyzer_status_name(ANALYZER_ERR_QUEUE_FULL), "queue_full") == 0, "status name text");
}

void create_errors() {
    analyzer_session* s = reinterpret_cast<analyzer_session*>(0x1);
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, "s", 1, "p", 1, 0, 0, nullptr), ANALYZER_ERR_NULL_ARGUMENT,
                  "null out_session");
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION + 1, "s", 1, "p", 1, 0, 0, &s),
                  ANALYZER_ERR_VERSION_MISMATCH, "version mismatch");
    expect(s == nullptr, "out_session is cleared on failure");
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, nullptr, 1, "p", 1, 0, 0, &s), ANALYZER_ERR_NULL_ARGUMENT,
                  "null session id with a length");
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, nullptr, 0, "p", 1, 0, 0, &s),
                  ANALYZER_ERR_INVALID_ARGUMENT, "empty session id");
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, "\xff", 1, "p", 1, 0, 0, &s),
                  ANALYZER_ERR_INVALID_ARGUMENT, "invalid UTF-8");
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, "a b", 3, "p", 1, 0, 0, &s),
                  ANALYZER_ERR_INVALID_ARGUMENT, "invalid id");
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, "s", 1, "p", 1, 3, 0, &s), ANALYZER_ERR_INVALID_ARGUMENT,
                  "unknown mode");
    expect_status(analyzer_session_create(ANALYZER_ABI_VERSION, "s-xyz", 1, "p", 1, 0, 0, &s), ANALYZER_OK,
                  "length limits the string (\"s\")");
    analyzer_session_destroy(s);
}

void null_handles() {
    std::size_t len = 0;
    const auto d = desc(1, 0);
    expect_status(analyzer_session_submit_frame(nullptr, &d, kPixels, 8), ANALYZER_ERR_NULL_ARGUMENT, "submit null");
    expect_status(analyzer_session_finish(nullptr, 0, 0), ANALYZER_ERR_NULL_ARGUMENT, "finish null");
    expect_status(analyzer_session_next_event(nullptr, nullptr, 0, &len), ANALYZER_ERR_NULL_ARGUMENT, "next_event null");
    analyzer_session_destroy(nullptr);
}

void buffer_negotiation() {
    Session session;
    std::size_t len = 0;
    expect_status(analyzer_session_next_event(session.s, nullptr, 0, nullptr), ANALYZER_ERR_NULL_ARGUMENT, "null out_len");
    expect_status(analyzer_session_next_event(session.s, nullptr, 5, &len), ANALYZER_ERR_NULL_ARGUMENT,
                  "null buffer with a length");
    expect_status(analyzer_session_next_event(session.s, nullptr, 0, &len), ANALYZER_ERR_BUFFER_TOO_SMALL, "size query");
    const std::size_t required = len;
    expect(required > 20, "size query reports the event size");
    std::string buffer(required - 1, '#');
    expect_status(analyzer_session_next_event(session.s, buffer.data(), buffer.size(), &len),
                  ANALYZER_ERR_BUFFER_TOO_SMALL, "one byte short");
    expect(len == required && buffer == std::string(required - 1, '#'), "a short buffer is left untouched");
    buffer.assign(required + 10, '#');
    expect_status(analyzer_session_next_event(session.s, buffer.data(), buffer.size(), &len), ANALYZER_OK, "read");
    expect(len == required && buffer.substr(0, 1) == "{" && buffer[required] == '#', "exactly len bytes written");
    expect(buffer.find("\"session.started\"") < required, "first event is session.started");
    expect_status(analyzer_session_next_event(session.s, buffer.data(), buffer.size(), &len), ANALYZER_NO_EVENT, "empty");
    expect(len == 0, "out_len is 0 when no event is queued");
}

void submit_validation() {
    Session session;
    auto d = desc(1, 0);
    expect_status(analyzer_session_submit_frame(session.s, nullptr, kPixels, 8), ANALYZER_ERR_NULL_ARGUMENT, "null desc");
    d.struct_size = sizeof d - 1;
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_INVALID_ARGUMENT,
                  "struct_size too small");
    d = desc(1, 0);
    d.reserved = 7;
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_INVALID_ARGUMENT,
                  "reserved must be 0");
    d = desc(1, 0);
    d.stride_bytes = 4;
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_INVALID_FRAME, "stride too small");
    d = desc(1, 0);
    d.format = 2;
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_INVALID_FRAME, "format");
    d = desc(1, 0);
    expect_status(analyzer_session_submit_frame(session.s, &d, nullptr, 8), ANALYZER_ERR_NULL_ARGUMENT,
                  "null pixels with a length");
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 7), ANALYZER_ERR_INVALID_FRAME, "truncated pixels");

    // A newer caller with a larger descriptor is accepted; extra bytes are ignored.
    struct Bigger {
        analyzer_frame_desc base;
        std::uint64_t future_field;
    } bigger{desc(1, 0), 99};
    bigger.base.struct_size = sizeof bigger;
    expect_status(analyzer_session_submit_frame(session.s, &bigger.base, kPixels, 8), ANALYZER_OK, "larger struct_size");

    d = desc(1, 10);
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_OUT_OF_ORDER, "repeated frame id");
    d = desc(2, 0);
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_OK, "equal timestamp");
    d = desc(3, 0);
    d.monotonic_ns = 0;
    d.frame_id = 9007199254740992ull;
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_INVALID_ARGUMENT,
                  "frame id beyond 2^53-1");

    expect_status(analyzer_session_finish(session.s, 4, 0), ANALYZER_ERR_INVALID_ARGUMENT, "unknown reason");
    expect_status(analyzer_session_finish(session.s, ANALYZER_END_STOPPED, 0), ANALYZER_OK, "finish");
    expect_status(analyzer_session_finish(session.s, ANALYZER_END_STOPPED, 0), ANALYZER_ERR_INVALID_STATE, "finish twice");
    d = desc(5, 0);
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_INVALID_STATE,
                  "submit after finish");
    const auto events = drain(session.s);
    expect(events.size() == 4, "started, two observations, ended");
    expect(events.size() == 4 && events[1].find("\"value\":166.0") != std::string::npos, "mean luma of red and white");
}

void queue_backpressure() {
    Session session;
    std::uint64_t id = 1;
    analyzer_status status = ANALYZER_OK;
    for (; id < 5000; ++id) {
        const auto d = desc(id, id);
        status = analyzer_session_submit_frame(session.s, &d, kPixels, 8);
        if (status != ANALYZER_OK) break;
    }
    expect_status(status, ANALYZER_ERR_QUEUE_FULL, "queue fills up");
    expect(id == 1023, "1022 frames fit next to session.started and the reserved end slot");
    expect_status(analyzer_session_finish(session.s, ANALYZER_END_STOPPED, id), ANALYZER_OK,
                  "finish still fits in a full queue");
    expect(drain(session.s).size() == 1024, "every queued event is delivered");
}

void panic_containment() {
    expect_status(analyzer_debug_panic(nullptr), ANALYZER_ERR_PANIC, "panic without a session is contained");
    Session session;
    expect_status(analyzer_debug_panic(session.s), ANALYZER_ERR_PANIC, "panic in a session is contained");
    const auto d = desc(1, 0);
    std::size_t len = 0;
    expect_status(analyzer_session_submit_frame(session.s, &d, kPixels, 8), ANALYZER_ERR_INVALID_STATE, "poisoned submit");
    expect_status(analyzer_session_next_event(session.s, nullptr, 0, &len), ANALYZER_ERR_INVALID_STATE,
                  "poisoned next_event");
    expect_status(analyzer_session_finish(session.s, 0, 0), ANALYZER_ERR_INVALID_STATE, "poisoned finish");
    expect_status(analyzer_debug_panic(session.s), ANALYZER_ERR_INVALID_STATE, "poisoned stays poisoned");
    // destroy still works (in ~Session)
}

std::string read_file(const fs::path& path) {
    std::ifstream in(path, std::ios::binary);
    std::ostringstream ss;
    ss << in.rdbuf();
    return ss.str();
}

std::string field(const std::string& line, std::string_view key) {
    const std::string needle = "\"" + std::string(key) + "\":";
    const auto at = line.find(needle);
    if (at == std::string::npos) return {};
    const auto start = at + needle.size();
    return line.substr(start, line.find_first_of(",}", start) - start);
}

void replay_pipeline(const fs::path& fixture) {
    const auto first = replay_events(fixture, "replay");
    expect(first.has_value(), "replay_events succeeds");
    if (!first) {
        std::cerr << "  " << first.error() << '\n';
        return;
    }
    expect(replay_events(fixture, "replay") == first, "a second run produces identical events");
    std::string joined;
    for (const auto& line : *first) joined += line + "\n";
    expect(joined == read_file(fixture / "expected_events.ndjson"), "events match expected_events.ndjson byte for byte");

    // Check every observation against the generator's independent luma oracle.
    std::istringstream oracle(read_file(fixture / "expected.tsv"));
    std::vector<std::string> observations;
    for (const auto& line : *first)
        if (line.find("\"type\":\"observation\"") != std::string::npos) observations.push_back(line);
    std::size_t index = 0;
    for (std::string row; std::getline(oracle, row);) {
        if (row.empty() || row.front() == '#') continue;
        std::istringstream cols(row);
        std::uint64_t frame_id = 0, ns = 0, w = 0, h = 0, luma_sum = 0;
        std::string digest;
        cols >> frame_id >> ns >> w >> h >> digest >> luma_sum;
        if (index >= observations.size()) {
            expect(false, "an observation for every frame");
            break;
        }
        const auto& line = observations[index++];
        const auto text = field(line, "value");
        double value = 0;
        const auto parsed = std::from_chars(text.data(), text.data() + text.size(), value);
        const double want = static_cast<double>(luma_sum) / static_cast<double>(w * h);
        expect(parsed.ec == std::errc{} && std::bit_cast<std::uint64_t>(value) == std::bit_cast<std::uint64_t>(want),
               "frame " + std::to_string(frame_id) + ": mean luma " + text + " matches oracle");
        expect(field(line, "frame_id") == std::to_string(frame_id), "observation frame_id");
        expect(field(line, "monotonic_ms") == std::to_string(ns / 1'000'000), "observation monotonic_ms");
    }
    expect(index == observations.size() && index == 5, "five observations");
}
} // namespace

int main(int argc, char** argv) {
    if (argc < 2) {
        std::cerr << "usage: ffi-tests <tests/fixtures/replay/basic>\n";
        return 1;
    }
    version_and_names();
    create_errors();
    null_handles();
    buffer_negotiation();
    submit_validation();
    queue_backpressure();
    panic_containment();
    replay_pipeline(argv[1]);
    if (failures != 0) {
        std::cerr << failures << " failure(s)\n";
        return 1;
    }
    std::cout << "ffi tests passed\n";
    return 0;
}