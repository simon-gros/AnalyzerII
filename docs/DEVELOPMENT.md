# Development

Windows 11 x64 is the primary desktop target. Portable C++ and Rust components and the managed core are also checked on Linux.

## Prerequisites

Visual Studio 2022 or newer with Desktop development with C++, Windows SDK, CMake 3.25+, Ninja, Rust via rustup (stable with rustfmt and Clippy), and .NET SDK 11.0.101 or a later 11.0 feature band (pinned in `global.json`; projects target `net10.0` and need the .NET 10 runtime). On Linux use GCC or Clang with C++23 support.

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
