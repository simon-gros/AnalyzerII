#include "analyzer/snapshot.hpp"
#include <iostream>
#include <string>

int main() {
    std::string line;
    while (std::getline(std::cin, line)) {
        const auto value = analyzer::parse_measurement(line);
        if (value) std::cout << *value << '\n';
        else std::cout << "unavailable\n";
    }
    return std::cin.bad() ? 1 : 0;
}
