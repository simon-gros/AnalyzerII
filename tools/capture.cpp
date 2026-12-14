#include "capture_cli.hpp"
#include <vector>

int wmain(int argc, wchar_t** argv) {
    std::vector<std::wstring_view> args(argv + 1, argv + argc);
    return analyzer::cli::capture(args);
}
