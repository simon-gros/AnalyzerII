#include "analyzer/snapshot.hpp"
#include <bit>
#include <charconv>
#include <cstdint>
#include <fstream>
#include <iostream>
#include <string>

namespace {
std::optional<double> literal(const std::string& text) {
    double value{};
    const auto* end = text.data() + text.size();
    const auto result = std::from_chars(text.data(), end, value);
    if (result.ec != std::errc{} || result.ptr != end) return std::nullopt;
    return value;
}

int run_contract(const char* path) {
    std::ifstream file(path);
    if (!file) {
        std::cerr << "cannot open contract fixture: " << path << '\n';
        return 1;
    }
    int cases = 0;
    int failures = 0;
    std::string line;
    while (std::getline(file, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (!line.empty() && line.front() == '#') continue;
        const auto tab = line.find('\t');
        if (tab == std::string::npos) continue;
        const std::string input = line.substr(0, tab);
        const std::string expected = line.substr(tab + 1);
        const auto actual = analyzer::parse_measurement(input);
        bool ok = false;
        if (expected == "unknown") {
            ok = !actual.has_value();
        } else {
            const auto want = literal(expected);
            if (!want) {
                std::cerr << "bad expected literal: " << expected << '\n';
                return 1;
            }
            ok = actual && std::bit_cast<std::uint64_t>(*actual) == std::bit_cast<std::uint64_t>(*want);
        }
        ++cases;
        if (!ok) {
            ++failures;
            std::cerr << "contract mismatch for '" << input << "': expected " << expected << ", got "
                      << (actual ? std::to_string(*actual) : std::string("unknown")) << '\n';
        }
    }
    if (cases == 0) {
        std::cerr << "contract fixture contained no cases\n";
        return 1;
    }
    std::cout << cases << " contract cases, " << failures << " failures\n";
    return failures == 0 ? 0 : 1;
}
} // namespace

int main(int argc, char** argv) {
    using analyzer::parse_measurement;
    if (parse_measurement("0") != 0.0 || parse_measurement("12.5") != 12.5 || parse_measurement("") ||
        parse_measurement("12x") || parse_measurement("nan") || parse_measurement("inf")) {
        std::cerr << "measurement contract failed\n";
        return 1;
    }
    if (argc < 2) {
        std::cerr << "usage: native-tests <measurement_contract.tsv>\n";
        return 1;
    }
    return run_contract(argv[1]);
}