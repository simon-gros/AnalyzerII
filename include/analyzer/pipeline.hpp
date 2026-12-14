#pragma once
// C++ side of the native/Rust boundary (P01.04): RAII over the C ABI in analyzer_core.h,
// and the replay -> analysis -> events pipeline used by analyzer-replay --events.
#include "analyzer/analyzer_core.h"
#include "analyzer/frame.hpp"
#include <cstddef>
#include <cstdint>
#include <expected>
#include <filesystem>
#include <memory>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace analyzer {

class CoreSession {
public:
    // Checks the library's ABI version before creating the session.
    [[nodiscard]] static std::expected<CoreSession, analyzer_status> create(std::string_view session_id,
                                                                            std::string_view profile_id,
                                                                            std::uint32_t mode,
                                                                            std::uint64_t start_monotonic_ns);

    [[nodiscard]] analyzer_status submit(const FrameDescriptor& frame, std::span<const std::byte> pixels);
    [[nodiscard]] analyzer_status finish(std::uint32_t reason, std::uint64_t monotonic_ns);
    // Appends every queued event to `out`, negotiating the buffer size as needed.
    [[nodiscard]] analyzer_status drain(std::vector<std::string>& out);

    [[nodiscard]] analyzer_session* get() const noexcept { return session_.get(); }

private:
    struct Deleter {
        void operator()(analyzer_session* s) const noexcept { analyzer_session_destroy(s); }
    };
    explicit CoreSession(analyzer_session* s) : session_(s) {}

    std::unique_ptr<analyzer_session, Deleter> session_;
    std::string buffer_;
};

[[nodiscard]] std::string_view status_name(analyzer_status status) noexcept;

// Replays a fixture directory through the analysis core and returns the event lines
// (session.started, one observation per frame, session.ended). Errors are described in text.
[[nodiscard]] std::expected<std::vector<std::string>, std::string> replay_events(const std::filesystem::path& directory,
                                                                                std::string_view session_id);

} // namespace analyzer