# Development

AnalyzerII is built on Windows, for Windows. Windows 11 x64 is the only supported build and target platform; there is no Linux or macOS build.

## Prerequisites

Visual Studio 2022 or newer with Desktop development with C++, Windows SDK, CMake 3.25+, Ninja, Rust via rustup (stable with rustfmt and Clippy), and .NET SDK 11.0.101 or a later 11.0 feature band (pinned in `global.json`; projects target `net11.0`).

## One-command checks

From the repository root:

```powershell
.\scripts\check.ps1                          # native, Rust, managed smoke, WPF desktop build (Release)
.\scripts\check.ps1 -Only rust,managed
.\scripts\check.ps1 -Configuration Debug     # Debug native and .NET builds
.\scripts\check.ps1 -Clean                   # delete the selected native build directory first
```

It prints the toolchain versions, run every selected step, print a pass/fail summary, write the reports described under "Artifacts and reports" and exits 1 if any step failed or the summary could not be written. It runs on Windows PowerShell 5.1 or later, enters the Visual Studio x64 developer environment automatically when `cl.exe` is not on PATH, and restores the caller's environment afterwards.

## Artifacts and reports

All generated output is untracked (see `.gitignore`). Configurations are `Release` (default) and `Debug`.

| Output | Release | Debug |
| --- | --- | --- |
| Native (CMake preset) | `build/native` (`default`) | `build/native-debug` (`debug`) |
| Rust | `target/release` | `target/debug` (tests and Clippy always use the dev profile, as in CI) |
| .NET | `<project>/bin/Release/<tfm>` | `<project>/bin/Debug/<tfm>` |
| Check reports | `artifacts/check/` | `artifacts/check/` |
| Release packages (P10.04) | `artifacts/package/<version>/` (reserved) | n/a |

`artifacts/check/` is cleared at the start of every check run and then contains:

- `<step>.log` - full output of each step, for example `native-ctest.log` or `rust-clippy.log`.
- `ctest-junit.xml` - CTest results in JUnit XML (`ctest --output-junit`), when the native steps run.
- `summary.json` - schema `analyzerii.check-summary.v1`: UTC start/finish, platform and OS, configuration, commit and dirty flag, toolchain versions, overall `result` and per-step `name`, `result`, `exit_code`, `seconds`, `log`.

Rust tests and the managed smoke test do not produce JUnit; their logs and exit codes in `summary.json` are authoritative. A run is passed only when `summary.json` reports `"result": "pass"`; a missing or unreadable summary counts as failed.

CI convention: each job should run `scripts/check.ps1 -Only <component>` and upload `artifacts/check/` as a build artifact named `check-<component>`, so hosted and local results use the same format. The workflow is not yet switched over because hosted runs are currently unavailable (billing) and could not be verified. Mandatory unit-test jobs must not download models or other large assets; anything that needs them belongs in a separately labelled optional job.
## Toolchain versions

Pinned in the repository: Rust `stable` with rustfmt and Clippy (`rust-toolchain.toml`), .NET SDK 11.0.101 with `latestFeature` roll-forward (`global.json`), C++23, CMake 3.25 minimum (`CMakeLists.txt`).

Last verified locally (Windows 11 x64, 2026-12-14): CMake 4.3.1-msvc1, Ninja 1.13.2, MSVC 19.52.37032 (toolset 14.52.37025, Visual Studio 18), Windows SDK 10.0.28000.0, rustc/cargo 1.100.1, rustfmt 1.11.0, Clippy 0.1.100, .NET SDK 11.0.101.

## Individual commands

Run from the repository root in a Visual Studio x64 Developer PowerShell:

```powershell
cmake --preset default
cmake --build --preset default
ctest --preset default
cargo fmt --all -- --check
cargo clippy --workspace --all-targets --locked -- -D warnings
cargo test --workspace --locked
dotnet run --project tests/managed/AnalyzerII.Smoke.csproj -c Release
dotnet build desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release
dotnet run --project desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release
```

The native build runs cargo to build the Rust analysis core (`rust/analyzer-ffi`) and links it statically; see [C ABI](ABI.md). `build\native\analyzer-replay.exe --events tests\fixtures\replay\basic` prints the events the core produces for a replay.

Replay a fixture directory with `build\native\analyzer-replay.exe tests\fixtures\replay\basic`; regenerate synthetic replay fixtures with `dotnet run --project tools/FixtureGen -- tests/fixtures/replay/basic` (see [Offline replay](REPLAY.md)).

The shell starts idle. [Live monitoring](CAPTURE.md#overview-live-window-status-p0806) supports one approved watch at a time. **Review strip** and bundled replay need no OCR models. **Review number** and [**Review combat**](COMBAT_HUD.md#combat-in-overview-2026-12-22) require the [Medium service and local models](OCR.md#preview-service). Combat also requires an exact local HUD profile for a 3840 × 2036 client at 100% game UI scale. The [current checkpoint](DEVELOPMENT_STATUS.md#current-checkpoint) distinguishes probe results from integrated gameplay acceptance.

## Release verification

Run `.\scripts\check.ps1 -Configuration Release` from a clean Windows checkout. Native must produce the matching `analyzer_ffi.dll` before the managed smoke and desktop builds. A separate managed runner needs the same build or a transfer of those artifacts. The [current workflow](../.github/workflows/ci.yml) lacks that transfer. This is separate from the hosted CI waiver.

Run the [reference tests](../game-data/README.md) separately with Python 3.11+ and SQLite JSON support. The Windows script does not invoke them.

```powershell
python -B -m unittest discover -s game-data -p test_database.py -v
```

Record both results alongside the applicable [release gates](ROADMAP_TASKS_RELEASE.md). Model-free checks do not establish OCR readiness or live acceptance.

## Fast development workflow

Follow AGENTS.md and the Master Roadmap. Use the shortest applicable feedback loop without weakening acceptance.

| Change | Iteration / handoff check |
| --- | --- |
| Rust-only parser, detector or rule | Focused cargo test while iterating; then `.\scripts\check.ps1 -Only rust` |
| Managed core / WPF | Focused managed smoke or desktop build; then `.\scripts\check.ps1 -Only managed,desktop` as applicable **with current matching native artifacts**. If missing/stale or ABI changed, include native: `.\scripts\check.ps1 -Only native,managed,desktop`. |
| Native capture / ABI | Relevant CMake/CTest target, then `.\scripts\check.ps1 -Only native`; also Rust/managed consumers when their contract changes |
| Reference pack / builder | `python -m unittest discover -s game-data -p test_database.py`; validate sources, keys, relations and compatibility |
| Documentation only | Check links, task IDs, status and semantic consistency; no application rebuild unless code changed |
| Cross-cutting integration / release | Full `.\scripts\check.ps1` and applicable live/phase gates; final P10 requires all release checks |

The ordinary model-free Rust check does not enable the optional PP-OCR medium feature. For relevant OCR-worker changes, additionally build the real optional binary with `cargo build -p analyzer-ppocr --features medium --release --locked --bin analyzer-ocr-service` on the supported Windows toolchain; use the documented local models and configured service path from [OCR](OCR.md). Test the subprocess protocol with a fake worker separately from actual provider/model tests; a model-free pass does not prove the optional worker starts or performs correctly. Inspect the copied native DLL/executable and build configuration; conditional copy in the managed project is not a guarantee of matching artifacts.

Run the smallest targeted check during edits; record actual exit statuses in the active handoff. Use feature branches and focused pull requests where appropriate. No mandatory full clean build for every minor edit, no duplicate verification of unaffected layers. A missing test run is explicitly unverified, never a pass. Preserve reproducible regression fixtures. Full Windows verification and live evidence remain required at their applicable gates.

## Hosted CI billing exception

Per owner instruction, GitHub Actions failures caused by billing are nonblocking. Do not troubleshoot billing, repeatedly rerun jobs, or alter workflows merely to suppress those failures. Run the equivalent checks locally, record actual exit statuses, and report hosted checks as not run (billing). Actual build/test failures must still be addressed; unavailable platforms must be reported as unverified. Keep CI configured for future use.
