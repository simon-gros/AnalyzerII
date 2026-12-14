#pragma once
#include "analyzer/replay.hpp"
#include <cstdio>
#include <iostream>

namespace analyzer::cli {
inline int replay(const std::filesystem::path& directory) {
    const auto source = analyzer::ReplaySource::open(directory);
    if (!source) {
        std::cerr << "manifest error: " << analyzer::to_string(source.error().error) << " at line "
                  << source.error().line << '\n';
        return 1;
    }
    std::vector<std::uint64_t> times;
    for (const auto& entry : source->entries()) times.push_back(entry.monotonic_ns);
    analyzer::ReplayPlayer player(times);
    // Stepping visits every frame in order without depending on any clock.
    while (const auto index = player.step()) {
        const auto frame = source->load(*index);
        if (!frame) {
            std::cerr << "frame " << source->entries()[*index].file << ": "
                      << analyzer::to_string(frame.error().error);
            if (frame.error().bmp) std::cerr << " (" << analyzer::to_string(*frame.error().bmp) << ')';
            std::cerr << '\n';
            return 1;
        }
        const auto& d = frame->descriptor;
        char digest[17];
        std::snprintf(digest, sizeof digest, "%016llx",
                      static_cast<unsigned long long>(analyzer::fnv1a64(frame->pixels)));
        std::cout << d.frame_id << '\t' << d.monotonic_ns << '\t' << d.width << '\t' << d.height << '\t' << digest
                  << '\n';
    }
    std::cout << "end_of_stream\n";
    return 0;
}

} // namespace analyzer::cli
