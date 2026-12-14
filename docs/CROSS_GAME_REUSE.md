# Cross-game reuse inventory

Source-level reference audit, 2026-12-14: https://github.com/simon-gros/ClientAnalyzer/tree/b5c2660dcb69bb073e469a5c0992a1f72499cf7a (tree snapshot; consult repository history for exact commit when importing). This is an engineering inventory, not evidence of code transplantation or measured reusable-line percentages. The intended target remains unnamed. Verify source and upstream licensing, model terms and dependency compatibility before copying. No root-level license file was visible in the inspected tree. Use independent implementation where rights or technical suitability are unclear.

| Predecessor source paths | Reusable capabilities | AnalyzerII destination / tasks | Adaptation constraints |
| --- | --- | --- | --- |
| src/capture/, tests/CaptureTests.cpp | WGC/GDI/desktop capture, frame/region, replay, DPI, lifecycle | C++ native capture; P01/P02/P21 | Verify Windows SDK, portability, frame lifetime, occlusion and resize |
| rust/clientcore/src/ocr*, ppocr.rs, image.rs; examples/ocr_score.rs, ppocr_bench.rs | OCR adapters, preprocessing, accelerated inference and benchmarks | Rust OCR core; P03/P21 | Model/dependency licenses, GPU/CPU fallback, new held-out fixtures |
| rust/clientcore/src/profile.rs, engine.rs, ffi.rs, include/clientcore.h | Declarative profiles, inheritance, calibrated rules, runtime state and ABI | P01/P04/P09/P21 | Versioned AnalyzerII schema and ABI; no wholesale target profiles |
| rust/clientcore/src/rules.rs, template.rs, text.rs | 16 generic rule families, typed parsing, cooldown/hold, output formatting | P05–P07/P09/P15–P17/P20/P21 | Validate semantics, bounds, units, unknown and stale states; no direct side effects |
| rust/clientcore/src/layout.rs, panel.rs, region.rs; tests/PanelReplay.ps1 | Grid/chat/panel location, confidence and reacquisition, synthetic panel test | P14/P21 | New geometry and signatures; predecessor does not solve all scale changes |
| src/readers/, rust/clientcore/src/pixels.rs | Pixel spread, grids, stack ink, contrast, presence/diff, covered-slot guard | P03/P15/P20/P21 | Recalibrate thresholds, multi-container support, exact quantity via reliable evidence |
| rust/clientcore/src/chat.rs | Wrapped/timestamped lines, clipped-line handling, count-sensitive dedup | P13/P17/P21 | Timestamp-free and locale variants; reconnect and rollover |
| desktop/Session.cs, Dashboard.xaml.cs, ThievingMetrics.cs | Session totals, rolling rates, goals, measured versus estimated progress, loot and currency | P16/P17/P19/P21 | New domain grammar and units; avoid predecessor-specific constants; new combat metrics require implementation |
| desktop/IdleWatch.cs, ClientWatch.cs, PickpocketWatch.cs; rust/clientcore/src/health.rs | Passive idle timing, screen-state confidence, blank/static checks, scene-change heuristics, activity gaps | P12/P18/P21 | No input logging/keep-alive or transplantation of interaction routines; static is not frozen |
| desktop/Efficiency.cs, EfficiencyView.cs, Efficiency.md | Cycle inference, active/effective throughput, optional local history | P15/P19/P21 | Unloading inference is not proof of banking; no raw chat persistence; verify denominators |
| desktop/Connection.cs, Recovery.cs, GameLogin.cs | Probe state machine, recovery coordination, passive visible-state recognition | P12/P21 | No target identifiers, credentials or unsupported automation; permitted integration only per P09 |
| desktop/Dashboard.xaml, Dashboard.xaml.cs, ClientAnalyzer.Desktop.csproj | WPF layout concepts, notification/tray, single instance, worker lifecycle, generation guards | P08/P11/P21 | Redesign modern UI with MVVM, preserve .NET 11 baseline; new app identity |
| tools/ClientCapture.cpp, src/Scanner.h, tests/, bench/, rust/clientcore/examples/ | Diagnostics CLI, parser, fixture generation, capture/OCR evaluation and smoke testing | P00–P03/P10/P21 | Preserve versioned output and privacy; synthetic data; measured benchmarks only |

## Reuse priorities

1. First: capture/OCR, typed rule engine, deterministic data interfaces, dynamic panel discovery, capture-health diagnostics and chat deduplication.
2. Next: generic notification, connection and session services; progress/loot/currency, inventory and efficiency models; configurable status-effect primitives.
3. New work: target-specific calibration, ability and effect semantics, role/threat interpretation, combat event grammar, multiple inventory layouts and polished dashboard UX.

## Reuse decision record (per component)

- Source revision/path and upstream origin:
- Applicable license and redistribution/model terms; owner approval if needed:
- Classification: adapt / independently reimplement / exclude:
- Shared API and intended AnalyzerII module:
- Target-specific assumptions removed:
- Dependencies/version compatibility:
- Tests and fixtures, including failure paths:
- Roadmap task ID, commit and verification status:

Do not change ClientAnalyzer or introduce a shared external repository/package without explicit owner approval. Build reusable modules within AnalyzerII first; validate with two different synthetic profiles before proposing external extraction. Preserve current C++23, Rust 2024 and C#/.NET 11 development baseline. Keep GitHub Actions billing failures nonblocking and verify locally.

## Reuse log

- 2026-12-14, P02.01: capture backend interface and window discovery designed with reference to ClientAnalyzer src/capture/Backend.h, Window.h, Window.cpp at b5c2660 (same owner). Class: independently reimplement; no source copied. Differences and tests are recorded in docs/CAPTURE.md.

- 2026-12-14, P03.01: independently implemented provider contract after reviewing public signatures in ClientAnalyzer rust/clientcore/src/ocr_types.rs and ocr_engine.rs at b5c2660. No copied source or assets. Retains line text, location and optional confidence; adds checked crop, full bounds and frame provenance. See docs/OCR.md.
