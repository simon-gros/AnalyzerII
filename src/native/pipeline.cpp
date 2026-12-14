#include "analyzer/pipeline.hpp"
#include "analyzer/replay.hpp"

namespace analyzer {

std::string_view status_name(analyzer_status status) noexcept { return analyzer_status_name(status); }

std::expected<CoreSession, analyzer_status> CoreSession::create(std::string_view session_id, std::string_view profile_id,
                                                                std::uint32_t mode, std::uint64_t start_monotonic_ns) {
    if (analyzer_abi_version() != ANALYZER_ABI_VERSION) return std::unexpected(ANALYZER_ERR_VERSION_MISMATCH);
    analyzer_session* handle = nullptr;
    const auto status = analyzer_session_create(ANALYZER_ABI_VERSION, session_id.data(), session_id.size(),
                                                profile_id.data(), profile_id.size(), mode, start_monotonic_ns, &handle);
    if (status != ANALYZER_OK) return std::unexpected(status);
    return CoreSession(handle);
}

analyzer_status CoreSession::submit(const FrameDescriptor& frame, std::span<const std::byte> pixels) {
    analyzer_frame_desc desc{};
    desc.struct_size = sizeof desc;
    desc.format = frame.format;
    desc.frame_id = frame.frame_id;
    desc.monotonic_ns = frame.monotonic_ns;
    desc.width = frame.width;
    desc.height = frame.height;
    desc.stride_bytes = frame.stride_bytes;
    return analyzer_session_submit_frame(session_.get(), &desc, reinterpret_cast<const std::uint8_t*>(pixels.data()),
                                         pixels.size());
}

analyzer_status CoreSession::finish(std::uint32_t reason, std::uint64_t monotonic_ns) {
    return analyzer_session_finish(session_.get(), reason, monotonic_ns);
}

analyzer_status CoreSession::drain(std::vector<std::string>& out) {
    if (buffer_.empty()) buffer_.resize(512);
    for (;;) {
        std::size_t length = 0;
        const auto status = analyzer_session_next_event(session_.get(), buffer_.data(), buffer_.size(), &length);
        if (status == ANALYZER_NO_EVENT) return ANALYZER_OK;
        if (status == ANALYZER_ERR_BUFFER_TOO_SMALL) {
            buffer_.resize(length);
            continue;
        }
        if (status != ANALYZER_OK) return status;
        out.emplace_back(buffer_.data(), length);
    }
}

std::expected<std::vector<std::string>, std::string> replay_events(const std::filesystem::path& directory,
                                                                  std::string_view session_id) {
    const auto source = ReplaySource::open(directory);
    if (!source)
        return std::unexpected("manifest: " + std::string(to_string(source.error().error)) + " at line " +
                               std::to_string(source.error().line));
    std::vector<std::uint64_t> times;
    for (const auto& entry : source->entries()) times.push_back(entry.monotonic_ns);

    auto session = CoreSession::create(session_id, "replay", ANALYZER_MODE_REPLAY, times.front());
    if (!session) return std::unexpected("create: " + std::string(status_name(session.error())));

    std::vector<std::string> events;
    const auto fail = [](std::string_view what, analyzer_status s) {
        return std::unexpected(std::string(what) + ": " + std::string(status_name(s)));
    };
    ReplayPlayer player(times);
    while (const auto index = player.step()) {
        const auto frame = source->load(*index);
        if (!frame) return std::unexpected("frame " + source->entries()[*index].file + ": " +
                                           std::string(to_string(frame.error().error)));
        auto status = session->submit(frame->descriptor, frame->pixels);
        if (status == ANALYZER_ERR_QUEUE_FULL) {
            if (const auto drained = session->drain(events); drained != ANALYZER_OK) return fail("drain", drained);
            status = session->submit(frame->descriptor, frame->pixels);
        }
        if (status != ANALYZER_OK) return fail("submit", status);
        if (const auto drained = session->drain(events); drained != ANALYZER_OK) return fail("drain", drained);
    }
    if (const auto status = session->finish(ANALYZER_END_OF_STREAM, times.back()); status != ANALYZER_OK)
        return fail("finish", status);
    if (const auto drained = session->drain(events); drained != ANALYZER_OK) return fail("drain", drained);
    return events;
}

} // namespace analyzer