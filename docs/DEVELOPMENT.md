# Development

Windows 11 x64 is the primary desktop target. Portable C++ and Rust components and the managed core are also checked on Linux.

## Prerequisites

Visual Studio 2022 or newer with Desktop development with C++, Windows SDK, CMake 3.25+, Ninja, Rust via rustup (stable with rustfmt and Clippy), and .NET SDK 11.0.101 or a later 11.0 feature band (pinned in `global.json`; projects target `net11.0`). On Linux use GCC or Clang with C++23 support.

## One-command checks

From the repository root:

```powershell
.\scripts\check.ps1            # Windows: native, Rust, managed smoke, WPF desktop build
.\scripts\check.ps1 -Only rust,managed
.\scripts\check.ps1 -Clean     # delete build/native first
```

```sh
scripts/check.sh               # Linux: native, Rust, managed smoke (no WPF)
scripts/check.sh --clean rust
```

Both print the toolchain versions, run every selected step, print a PASS/FAIL summary and exit 1 if any step failed. `check.ps1` runs on Windows PowerShell 5.1 or later, enters the Visual Studio x64 developer environment automatically when `cl.exe` is not on PATH, and restores the caller's environment afterwards.

## Toolchain versions

Pinned in the repository: Rust `stable` with rustfmt and Clippy (`rust-toolchain.toml`), .NET SDK 11.0.101 with `latestFeature` roll-forward (`global.json`), C++23, CMake 3.25 minimum (`CMakeLists.txt`).

Last verified locally (Windows 11 x64, 2026-12-14): CMake 4.3.1-msvc1, Ninja 1.13.2, MSVC 19.52.37032 (toolset 14.52.37025, Visual Studio 18), Windows SDK 10.0.28000.0, rustc/cargo 1.100.1, rustfmt 1.11.0, Clippy 0.1.100, .NET SDK 11.0.101. Linux versions are not yet recorded.

## Individual commands
Run from repository root in a developer terminal:

```sh
cmake --preset default
cmake --build --preset default
ctest --preset default
cargo fmt --all -- --check
cargo clippy --workspace --all-targets --locked -- -D warnings
cargo test --workspace --locked
dotnet run --project tests/managed/AnalyzerII.Smoke.csproj -c Release
```

On Windows:

```powershell
dotnet build desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release
dotnet run --project desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release
```

The desktop shell is idle and does not attach to any external application. No OCR models or runtime third-party packages are required for this initial scaffold.

## Workflow

Use feature branches and focused pull requests. Run the same checks locally as CI. Keep reproducible synthetic fixtures and regression tests alongside changes. Treat the initial toolchain choices as minimums; pin toolchain and action revisions more tightly before release packaging.

## Hosted CI billing exception

Per owner instruction, GitHub Actions failures caused by billing are nonblocking. Do not troubleshoot billing, repeatedly rerun jobs, or alter workflows merely to suppress those failures. Run the equivalent checks locally, record actual exit statuses, and report hosted checks as not run (billing). Actual build/test failures must still be addressed; unavailable platforms must be reported as unverified. Keep CI configured for future use.
