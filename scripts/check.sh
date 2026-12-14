#!/usr/bin/env bash
# Build and test AnalyzerII on Linux with one command (P00.03).
# Runs native configure/build/CTest, Rust fmt/Clippy/tests and the managed smoke test.
# The WPF desktop shell is Windows-only and is skipped. Every selected step runs;
# exits 1 if any failed.
#
# Usage: scripts/check.sh [--clean] [native] [rust] [managed]
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

clean=0
selected=()
for arg in "$@"; do
    case "$arg" in
        --clean) clean=1 ;;
        native | rust | managed) selected+=("$arg") ;;
        -h | --help)
            sed -n '2,7p' "$0"
            exit 0
            ;;
        *)
            echo "unknown argument: $arg" >&2
            exit 2
            ;;
    esac
done
[ ${#selected[@]} -eq 0 ] && selected=(native rust managed)

wants() {
    local s
    for s in "${selected[@]}"; do [ "$s" = "$1" ] && return 0; done
    return 1
}

results=()
failed=0
step() {
    local name="$1"
    shift
    echo "==> $name"
    local start=$SECONDS
    if "$@"; then
        results+=("PASS  $name ($((SECONDS - start))s)")
    else
        results+=("FAIL  $name ($((SECONDS - start))s)")
        failed=$((failed + 1))
    fi
}

version() {
    local out
    out="$("$@" 2>&1 | head -n 1)" || true
    printf '%-8s %s\n' "$1" "${out:-not found}"
}

echo "==> Toolchain"
version cmake --version
version ninja --version
version c++ --version
version rustc --version
version cargo --version
version dotnet --version

if wants native; then
    [ "$clean" -eq 1 ] && rm -rf build/native
    step "native: configure" cmake --preset default
    step "native: build" cmake --build --preset default
    step "native: ctest" ctest --preset default
fi
if wants rust; then
    step "rust: fmt" cargo fmt --all -- --check
    step "rust: clippy" cargo clippy --workspace --all-targets --locked -- -D warnings
    step "rust: test" cargo test --workspace --locked
fi
if wants managed; then
    step "managed: smoke" dotnet run --project tests/managed/AnalyzerII.Smoke.csproj -c Release
fi

echo
printf '%s\n' "${results[@]}"
if [ "$failed" -gt 0 ]; then
    echo "$failed step(s) failed."
    exit 1
fi
echo "All checks passed."