# Architecture

AnalyzerII uses the same broad separation of responsibilities as its predecessor, with independent implementation and target-neutral terminology.

| Layer | Language | Responsibility |
| --- | --- | --- |
| Native | C++23 | Capture abstractions, frame buffers, region geometry, offline replay, performance instrumentation |
| Analysis core | Rust | Deterministic parsing, OCR adapter interfaces, pixel measurements, profile validation, rule evaluation, fishing catch recognition, event deduplication |
| Presentation | C# / WPF | Session lifecycle, dashboard, charts, settings, accessible notifications, export |

## Data flow

Authorized visible input or synthetic fixture → native frame source → analysis engine → versioned observation events → managed session model → dashboard.

The first development baseline contains independent language smoke tests and a minimal WPF shell. The capture backend, OCR adapter, profile engine, event transport and dashboard integration are not implemented yet.

## Interface principles

- Prefer versioned, explicit records and stable identifiers. Use timestamps and units; distinguish measured values, estimates and unavailable observations.
- Native/Rust interoperability should use a narrowly scoped, versioned C ABI with documented buffer ownership, error codes, lifetime and threading guarantees. Introduce interop tests before enabling it.
- A managed process boundary using versioned NDJSON is an initial integration option. Keep diagnostics separate from machine-readable stdout.
- Keep observational analysis separate from recommendations, simulated action scheduling and any explicitly authorized execution adapter. Follow the mode and authorization gates in the Master Roadmap; no injection, private traffic interception, protected process-memory access or restriction bypass.
- Keep data local by default. Persist user data only with explicit opt-in; redact personal text in diagnostic reports.
- Offline fixtures are the reference for regression tests. Uncalibrated regions and unavailable observations must not generate confident alerts.

## Delivery sequence

The [Master Roadmap](MASTER_ROADMAP.md) supersedes this summary for task-level implementation and acceptance criteria.

1. Build scaffold and green CI.
2. Versioned frame/observation contracts and replay fixtures.
3. Authorized visible-window capture and calibrated regions.
4. Analysis and recognition adapters with confidence and failure semantics.
5. Session metrics, dashboard integration and accessibility.
6. Profiling, resilience tests and packaging.
