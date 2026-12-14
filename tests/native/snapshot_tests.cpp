#include "analyzer/snapshot.hpp"
#include <iostream>

int main() {
    using analyzer::parse_measurement;
    if (parse_measurement("0") != 0.0 ||
        parse_measurement("12.5") != 12.5 ||
        parse_measurement("") || parse_measurement("12x") ||
        parse_measurement("nan") || parse_measurement("inf")) {
        std::cerr << "measurement contract failed\n";
        return 1;
    }
    return 0;
}
