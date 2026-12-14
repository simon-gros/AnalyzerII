// analyzer-replay: deterministic offline replay (P01.03).
//   analyzer-replay <replay directory>            print one line per frame, then "end_of_stream"
//   analyzer-replay --events <replay directory>   analyse through the Rust core and print the NDJSON events
//   analyzer-replay                      legacy: parse measurements from stdin
#include "analyzer/pipeline.hpp"
#include "replay_output.hpp"
#include "analyzer/snapshot.hpp"
#include <cstdio>
#include <iostream>
#include <string>
#include <string_view>

namespace {
int events(const char* directory) {
    const auto lines = analyzer::replay_events(directory, "replay");
    if (!lines) {
        std::cerr << lines.error() << '\n';
        return 1;
    }
    for (const auto& line : *lines) std::cout << line << '\n';
    return 0;
}

int measurements() {
    std::string line;
    while (std::getline(std::cin, line)) {
        const auto value = analyzer::parse_measurement(line);
        if (value) std::cout << *value << '\n';
        else std::cout << "unavailable\n";
    }
    return std::cin.bad() ? 1 : 0;
}
} // namespace

int main(int argc, char** argv) {
    if (argc == 3 && std::string_view(argv[1]) == "--events") return events(argv[2]);
    if (argc == 2) return analyzer::cli::replay(argv[1]);
    if (argc == 1) return measurements();
    std::cerr << "usage: analyzer-replay [--events] [<replay directory>]\n";
    return 2;
}