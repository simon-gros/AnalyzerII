#!/usr/bin/env bash
# Build and test AnalyzerII on Linux with one command (P00.03, P00.04).
# Runs native configure/build/CTest, Rust fmt/Clippy/tests and the managed smoke test.
# The WPF desktop shell is Windows-only and is skipped. Every selected step runs;
# exits 1 if any failed. Reports go to artifacts/check/ (cleared each run):
# one <step>.log per step, ctest-junit.xml and summary.json.
#
# Usage: scripts/check.sh [--debug] [--clean] [native] [rust] [managed]
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

configuration=Release
clean=0
selected=()
for arg in "$@"; do
    case "$arg" in
        --debug) configuration=Debug ;;
        --clean) clean=1 ;;
        native | rust | managed) selected+=("$arg") ;;
        -h | --help)
            sed -n '2,8p' "$0"
            exit 0
            ;;
        *)
            echo "unknown argument: $arg" >&2
            exit 2
            ;;
    esac
done
[ ${#selected[@]} -eq 0 ] && selected=(native rust managed)

if [ "$configuration" = Release ]; then
    preset=default
    native_dir=build/native
else
    preset=debug
    native_dir=build/native-debug
fi
report_dir="$root/artifacts/check"
rm -rf "$report_dir"
mkdir -p "$report_dir"
started="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

wants() {
    local s
    for s in "${selected[@]}"; do [ "$s" = "$1" ] && return 0; done
    return 1
}

json_string() {
    local s="$1"
    s="${s//\\/\\\\}"
    s="${s//\"/\\\"}"
    s="${s//$'\t'/\\t}"
    s="${s//$'\r'/}"
    printf '"%s"' "$s"
}

tool_names=()
tool_versions=()
version() {
    local name="$1" out
    shift
    if command -v "$1" >/dev/null 2>&1; then
        out="$("$@" 2>&1 | head -n 1)" || true
    else
        out=""
    fi
    out="${out:-not found}"
    tool_names+=("$name")
    tool_versions+=("$out")
    printf '%-8s %s\n' "$name" "$out"
}

step_json=()
summary_lines=()
failed=0
step() {
    local name="$1"
    shift
    local log
    log="$(printf '%s' "$name" | tr -cs 'A-Za-z0-9' '-' | sed 's/^-//; s/-$//').log"
    echo "==> $name"
    local start=$SECONDS code=0
    "$@" 2>&1 | tee "$report_dir/$log"
    code=${PIPESTATUS[0]}
    local seconds=$((SECONDS - start)) result=pass
    if [ "$code" -ne 0 ]; then
        result=fail
        failed=$((failed + 1))
    fi
    summary_lines+=("$(printf '%-18s %-5s %4s %5ss' "$name" "$result" "$code" "$seconds")")
    step_json+=("{\"name\": $(json_string "$name"), \"result\": \"$result\", \"exit_code\": $code, \"seconds\": $seconds, \"log\": $(json_string "$log")}")
}

echo "==> Toolchain ($configuration)"
if wants native; then
    version cmake cmake --version
    version ninja ninja --version
    version cxx c++ --version
fi
version rustc rustc --version
version cargo cargo --version
version dotnet dotnet --version

if wants native; then
    [ "$clean" -eq 1 ] && rm -rf "$native_dir"
    step "native: configure" cmake --preset "$preset"
    step "native: build" cmake --build --preset "$preset"
    step "native: ctest" ctest --preset "$preset" --output-junit "$report_dir/ctest-junit.xml"
fi
if wants rust; then
    step "rust: fmt" cargo fmt --all -- --check
    step "rust: clippy" cargo clippy --workspace --all-targets --locked -- -D warnings
    step "rust: test" cargo test --workspace --locked
fi
if wants managed; then
    step "managed: smoke" dotnet run --project tests/managed/AnalyzerII.Smoke.csproj -c "$configuration"
fi

commit="$(git rev-parse HEAD 2>/dev/null || true)"
dirty=false
[ -n "$(git status --porcelain 2>/dev/null)" ] && dirty=true
overall=pass
[ "$failed" -gt 0 ] && overall=fail
{
    echo "{"
    echo "  \"schema\": \"analyzerii.check-summary.v1\","
    echo "  \"started_utc\": \"$started\","
    echo "  \"finished_utc\": \"$(date -u +%Y-%m-%dT%H:%M:%SZ)\","
    echo "  \"platform\": \"linux\","
    echo "  \"os\": $(json_string "$(uname -srm)"),"
    echo "  \"configuration\": \"$configuration\","
    if [ -n "$commit" ]; then echo "  \"commit\": \"$commit\","; else echo "  \"commit\": null,"; fi
    echo "  \"dirty\": $dirty,"
    echo "  \"toolchain\": {"
    for i in "${!tool_names[@]}"; do
        sep=","
        [ "$i" -eq $((${#tool_names[@]} - 1)) ] && sep=""
        echo "    $(json_string "${tool_names[$i]}"): $(json_string "${tool_versions[$i]}")$sep"
    done
    echo "  },"
    echo "  \"result\": \"$overall\","
    echo "  \"steps\": ["
    for i in "${!step_json[@]}"; do
        sep=","
        [ "$i" -eq $((${#step_json[@]} - 1)) ] && sep=""
        echo "    ${step_json[$i]}$sep"
    done
    echo "  ]"
    echo "}"
} >"$report_dir/summary.json"

echo
printf '%s\n' "${summary_lines[@]}"
echo "Reports: $report_dir"
if [ "$failed" -gt 0 ]; then
    echo "$failed step(s) failed."
    exit 1
fi
echo "All checks passed."