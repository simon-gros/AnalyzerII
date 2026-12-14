# AnalyzerII — Master Roadmap

Status: planned development baseline; no functional parity claimed.
Authority: this document is the implementation sequence and acceptance contract for AnalyzerII. AGENTS.md defines execution rules. Update both this roadmap and docs/DEVELOPMENT_STATUS.md as work proceeds.

## 1. Product definition

AnalyzerII is a Windows-first C++23, Rust 2024 and C#/.NET 10 application for real-time visual observation, activity-specific analysis and session telemetry. It should reach the functional quality of ClientAnalyzer's screen capture, OCR and desktop dashboard while developing independent profiles, recognition models and presentation tailored to a different target application. Do not name that target in tracked public text, sample files, logs, project identifiers or commit messages. Use neutral identifiers and locally configured selectors. Do not copy target-specific profiles, thresholds or assets from the predecessor.

Final product priorities: reliable visible-window capture; high-quality OCR and pixel recognition; a responsive modern desktop GUI; a rich live dashboard; smart cooldown monitoring; numeric health and threat monitoring; configurable rules with explicit confidence, recency and availability. Action recommendations and automatic action scheduling are first-class design requirements. Actual action execution must remain isolated from observation and may be enabled only through an explicitly authorized integration in an environment permitting it. Synthetic execution is always available for development. Do not implement anti-detection, injection, protected memory access, private traffic interception, or circumvention of platform restrictions.

## 2. Reference audit

Review the predecessor at https://github.com/simon-gros/ClientAnalyzer before modifying relevant layers. Reference paths:
- src/capture/{Backend.h,Frame.h,Region.h,ReplayBackend.cpp,WinBackends.cpp,Window.cpp}: backend contract, BGRA frame layout, window handling and replay.
- src/readers/: pixel measurements and coverage checks.
- rust/clientcore/src/{ocr.rs,ocr_engine.rs,ppocr.rs,profile.rs,rules.rs,engine.rs,ffi.rs}: recognition, inference, rules, C ABI.
- rust/clientcore/include/clientcore.h: C ABI ownership and error conventions.
- tools/ClientCapture.cpp: CLI diagnostics and session transport.
- desktop/{Dashboard.xaml,Dashboard.xaml.cs,Session.cs,Connection.cs,Efficiency.cs}: UI composition, lifecycle and telemetry.
- bench/ and tests/: evaluation methodology.
- profiles/demo/indicator.json: synthetic declarative rules.

Reference architecture includes Windows.Graphics.Capture (WGC) with D3D11/C++/WinRT, GDI PrintWindow, desktop BitBlt and portable BMP replay; Windows OCR and a PP-OCR/ONNX/DirectML path with CPU fallback. Verify licensing and dependency redistribution terms before importing code or model weights. Existing predecessor benchmark results are comparison points only; do not claim AnalyzerII has achieved them.

## 3. Architecture and ownership

C++: window selection, DPI-aware capture, frame ownership, cropping, bounded queues, replay, diagnostics and native runner.
Rust: image preprocessing, OCR adapters, recognition confidence, cooldown/health/threat detectors, temporal state, profile validation and deterministic rules.
C#: WPF/MVVM presentation, process lifecycle, session state, dashboard metrics, configuration, accessible notifications, local persistence, replay controls and reporting.

Use a narrow versioned C ABI between native and Rust where beneficial, and versioned NDJSON over a managed process boundary initially. Define schema before wiring; reserve stderr for diagnostics. Never pass language-specific objects across ABI. Use bounded buffers and monotonic timestamps. All components consume the same canonical observations. Distinguish observation, derived metric, recommendation, simulated action and authorized action result. Never equate a missing value with zero.

Suggested observation fields: schema_version, session_id, frame_id, monotonic_ms, source, entity_id, signal_id, value, unit, confidence, quality, observed_at_ms, expires_at_ms, provenance. Quality enum: valid, estimated, unknown, stale, occluded, unavailable. Event envelopes include type, sequence and correlation_id. Use stable IDs rather than display strings for routing.

## 4. Implementation sequence

Each work item is independently reviewable; IDs are stable. Status legend: TODO / IN PROGRESS / BLOCKED / DONE. A phase is DONE only after evidence for every acceptance gate is recorded. Do not proceed past a failed dependency except for explicitly independent work.

### P00 — Stabilize baseline (first task)

- P00.01 Verify current main, inspect CI job availability and diagnose the initial failed run; retry only after identifying actionable evidence or runner availability.
- P00.02 Build C++ on Windows and Linux; run CTest. Verify Rust formatting, Clippy and locked tests. Build managed core and WPF shell; run smoke tests.
- P00.03 Resolve toolchain incompatibilities without arbitrary dependency upgrades. Add documented one-command build/test entry points and record exact toolchain versions.
- P00.04 Introduce a release/debug artifact convention and a CI test-report convention. No model downloads in mandatory unit-test jobs.
- Gate: six CI jobs green or independently reproduced with explicit documented infrastructure blocker; no application functionality claimed until build evidence exists.

### P01 — Data contracts and deterministic replay

- P01.01 Define frame descriptor (BGRA8, dimensions, stride, frame ID, monotonic clock), region coordinates and safe bounds; reject overflow/truncation.
- P01.02 Specify NDJSON observation and session events with schema examples and JSON validation. Add compatibility and malformed-input tests in all languages.
- P01.03 Build offline replay from ordered synthetic BMP or PNG fixtures and timestamps. Support play/pause, stepping, deterministic time and end-of-stream.
- P01.04 Build initial C ABI with opaque handles, explicit ownership, buffer-size negotiation, panic containment and version check. Add cross-language integration tests.
- Gate: identical fixture input produces identical ordered semantic events; invalid frames are rejected; replay requires no external application or OCR download.

### P02 — Production-grade screen capture

- P02.01 Implement C++ Frame/Region/Backend abstractions, enumerate selectable windows and use physical client pixels with per-monitor DPI handling.
- P02.02 WGC primary backend; benchmark D3D11 frame acquisition, resize recovery, GPU staging and device-loss handling.
- P02.03 Add GDI and desktop fallback using supported APIs; reject occluded/untrustworthy frames. Replay uses same interface on both operating systems.
- P02.04 Lifecycle: start idle, explicit selection, minimize/pause, restore/resume, close/reconnect, cancellation, bounded retry/backoff, release resources on stop.
- P02.05 Add CLI commands windows, backends, shot, record, replay, bench, info. Recording opt-in, local, outside tracked source by default.
- Gate: validate window movement, resize, 100/125/150/175% DPI, multi-monitor, covered/minimized windows, 1080p/1440p/4K, invalid selections, and 30-minute capture soak. No stale frame presented as current.

### P03 — OCR and pixel recognition

- P03.01 Port or independently implement predecessor-compatible OCR provider interface. Start with fake provider for deterministic tests; add Windows OCR baseline and PP-OCR/ONNX accelerated adapter after licensing and dependency verification.
- P03.02 Support region-specific crop, contrast/scale preprocessing, text boxes, line grouping, language configuration and numeric normalization. Preserve raw recognized text only when opted in.
- P03.03 Compare DirectML GPU inference and CPU fallback; cache models locally with version/hash manifest, documented download consent and offline readiness checks. Failure must not stop independent pixel readers.
- P03.04 Implement pixel color/shape ratios, template matching, icon presence, and occlusion guards; fuse evidence with OCR instead of guessing when sources disagree.
- P03.05 Establish labeled synthetic/authorized fixture corpus with resolution/UI-scale variation, glow, partial occlusion, animated overlays, fonts and ambiguous digits. Report character error rate, exact numeric match, false positives and p50/p95 latency.
- Gate: on versioned representative held-out fixtures, proposed goals >=98% exact numeric recognition on clean readable regions, >=95% on supported degraded regions, with abstention reported separately; measure rather than invent results. No blind inference when text is missing.

### P04 — Profiles and calibration

- P04.01 Replace provisional profile schema with versioned declarative regions, anchors, detector IDs, expected units, confidence floors, stale timeouts, thresholds and hysteresis.
- P04.02 Support relative regions and resolution/UI-scale calibration, profile inheritance with deterministic merge, local overrides and profile validation diagnostics.
- P04.03 Build calibration editor: select rectangle, zoom, overlay bounds, live preview, parsed value/confidence, save local layout, reset and import/export.
- P04.04 Establish neutral default/demo profiles and user-local configuration for supported layouts. Never enable uncalibrated detectors by default.
- Gate: profiles validate, errors identify exact fields, scaling and anchors pass fixtures, and user changes never silently overwrite baseline profiles.

### P05 — Smart cooldown tracking

- P05.01 Model per-ability state: unknown, ready, active, cooldown, unavailable; stable ability ID, current observed state, estimated remaining duration, confidence and freshness.
- P05.02 Recognize numeric overlays and visual icon states with cross-frame consistency, separate local ability cooldown from shared/global cooldown, resource availability and observed casting/channeling. Do not infer readiness merely from elapsed time if current evidence is absent.
- P05.03 Present ability tiles, countdowns, readiness, optional audio/visual alerts, recommended next action and configurable priority. Manual activity suppresses scheduling where reliably observable.
- P05.04 Add action-request records and an offline scheduler using simulated clock and synthetic ability executor. Support one request at a time, deduplication, expiry, cancellation and recorded execution outcomes. Design an authorized adapter boundary; actual execution is gated by P09.
- Gate: synthetic tests cover ready transitions, timer reset, changing durations, shared cooldown, unknown state, manual activity, repeated frames, priority conflicts and cancellation. No request on stale, ambiguous or unavailable state. The dashboard accurately labels observed vs estimated timers.

### P06 — Health parsing and threshold rules

- P06.01 Recognize ally/enemy/selected-entity numeric HP and maximum HP, abbreviated numbers, percent text and optional bar fill. Use stable entity identity, not screen coordinates alone.
- P06.02 Parse explicit units and locale formats; validate ranges and nonzero maximum; reconcile text with bar evidence. Separate exact numeric values from estimated bar percentages; unknown is not death.
- P06.03 Show entity cards, current/max HP, percentage, trend, confidence and observation age. User-defined absolute or percent thresholds, hysteresis and persistence filter reduce repeated notifications.
- P06.04 Support configurable recommendations such as heal or control when thresholds cross. Test corresponding action requests in the simulator only; authorized execution gated by P09.
- Gate: verify 0 HP, 100%, changing maximum, disappearing portrait, swapped entity, abbreviated values, obscured digits, threshold chatter and stale observations. No false zero or action request attributable to unknown HP.

### P07 — Threat reader and role-aware rules

- P07.01 Detect visible meter rows, labels, numeric values and ordering. Represent raw threat, normalized percentage, rank, relationship and role as separate fields; never assume that all meter layouts use the same semantics.
- P07.02 Establish confidence for entity/role association, detect tank/party assignment from supported configured evidence, and represent unavailable meter state. Compute trends and configurable low-margin or low-threat warnings with hysteresis.
- P07.03 Provide tank/party threat panel with ordering, confidence, trend and contextual defensive recommendations; keep role and metric interpretation visible.
- P07.04 Validate defensive recommendation requests in synthetic scenarios with explicit role, threshold and ability readiness. Execution gated by P09.
- Gate: fixtures cover row reorder, target switch, equal threat, percentage vs absolute threat, missing meter, unclear role, ambiguous leader and threshold recovery. No recommendation based on an unidentified tank or invalid metric.

### P08 — Modern desktop GUI and integrated dashboard

Start UI shell and design system immediately after P01; integrate independently as P02-P07 mature. Do not wait until all detectors are finished.

- P08.01 Build WPF/MVVM architecture: view models, commands, observable state, dependency injection, cancellation, UI-thread marshaling and designer-friendly synthetic data.
- P08.02 Create coherent premium design system: restrained dark/light themes, high-contrast accent, consistent typography/spacing, vector icons, card layouts, adaptive grids, keyboard navigation, scaling, accessible screen-reader labels and reduced-motion support. Avoid dense default control styling and excessive animations.
- P08.03 Navigation: Overview, Cooldowns, Health, Threat, Sessions/History, Profiles/Calibration, Settings and Diagnostics. Consistent sidebar, session control bar, live status and selected profile; persist only non-sensitive preferences by default.
- P08.04 Overview dashboard: session duration, observation rate, active time, ability availability, HP snapshots, threat summary, alert count, confidence/quality, activity timeline and live telemetry. No metric is displayed as real when sample data is active.
- P08.05 Detailed panels: sortable abilities, health entity cards and time series, threat table and role trends, event log with filters, alert configuration, capture preview with optional privacy masking. Charts use bounded rolling windows and gap rendering for unknown data.
- P08.06 Session lifecycle: start/stop, pause/resume, replay/demo mode, connection/window status, tray behavior, notification throttling, settings persistence, local export of derived metrics and safe shutdown.
- P08.07 Test UI on representative desktop sizes and DPI levels; screenshot regression fixtures, accessibility audit, layout stress with long labels and missing data, high-rate events, UI responsiveness and shutdown.
- Gate: all core views run with labeled sample data without a target application; real observations replace sample data only in live/replay sessions. UI stays responsive during capture/OCR failure and displays clear recovery actions.

### P09 — Rule engine and action integration boundary

- P09.01 Define declarative trigger/condition/recommendation policies shared by cooldown, health and threat signals. Separate pure evaluation from any side effects; use event provenance and structured outcome logs.
- P09.02 Provide modes: Observe (default), Recommend and Simulate. Simulation executes only against synthetic state or an isolated test harness. Persist visible mode and show why a rule fired or was suppressed.
- P09.03 Design optional authorized execution adapter with explicit operator activation, stop control, bounded requests, cooldown, cancellation and audit history. Revalidate mode, permissions, freshness and relevant readiness at execution boundary; reject expired or conflicting requests. Never send inputs on startup, after focus loss, while paused, or after stop.
- P09.04 Before enabling any real action adapter, document applicable integration permissions and obtain explicit owner approval for the specific supported environment. If automatic execution is not permitted, retain recommendation and simulation only; do not bypass restrictions or implement stealth.
- P09.05 Add integration tests for mode isolation, manual override, action deduplication, failed execution, stop, unexpected state, concurrency and recovery.
- Gate: deterministic simulation exercises the requested automatic cooldown, health-threshold and threat-triggered scenarios. No real execution unless authorized adapter approval and integration tests are recorded. Observation and UI remain fully usable without an executor.

### P10 — Performance, reliability and release

- P10.01 Instrument acquisition, preprocessing, inference, event transport and UI latency. Initial engineering targets on documented Windows x64 reference hardware: <=16 ms median full-frame capture at 4K when supported, <=250 ms p95 selected-region recognition on accelerated provider, <=500 ms p95 observation-to-dashboard latency at default cadence. Tune based on measured hardware and workload, not predecessor claims.
- P10.02 Bounded queues, latest-frame strategy, dropped-frame counters, backpressure, stale-value expiry, explicit resource cleanup, memory/CPU/GPU diagnostics and cancellation. Run 2-hour soak, restart/recovery and repeated start/stop tests.
- P10.03 CI: native Windows/Linux, Rust Windows/Linux, managed tests Windows/Linux and WPF Windows; integration/replay checks and Windows packaging smoke; OCR GPU benchmark optional, separately labeled.
- P10.04 Package x64 Windows release with versioned components, runtime dependencies, model manifest and license notices. Install/uninstall and portable distribution tests; keep user config separate from program files.
- P10.05 Publish release notes, user guide, supported layouts, known limitations, privacy details, troubleshooting, hashes and reproducible build instructions.
- Gate: all mandatory tests pass; no unresolved release-blocking defects; measured performance and known limitations recorded; clean-machine install/launch/stop verified.

## 5. Acceptance matrix

| Requirement | Primary tasks | Evidence |
| --- | --- | --- |
| Capture parity | P02 | Backend tests, resize/DPI/occlusion fixtures, benchmark |
| OCR parity | P03 | Labeled corpus, CER/exact match, fallback tests |
| Configurable layouts | P04 | Schema tests and calibration UI evidence |
| Smart cooldowns | P05/P09 | State-machine and synthetic scheduler tests |
| Numeric health | P06/P09 | Numeric accuracy and threshold/recovery tests |
| Threat monitoring | P07/P09 | Meter/role fixtures and defensive recommendation tests |
| Modern GUI | P08 | Screenshots, accessibility, DPI and responsive UI tests |
| Live dashboard | P08/P10 | Integrated replay, telemetry correctness, soak tests |
| Optional action execution | P09 | Authorization record and adapter tests, or documented unavailable status |
| Distribution | P10 | Package smoke and clean-machine verification |

## 6. Agent workflow and definition of done

1. Read AGENTS.md, this roadmap, docs/ARCHITECTURE.md, docs/DEVELOPMENT.md and docs/DEVELOPMENT_STATUS.md. Inspect current tree and git history; never assume a prior agent completed work.
2. Select the earliest unblocked task or an independent task with explicit dependencies. Record task ID, branch, expected files and acceptance test plan.
3. Inspect the corresponding predecessor layer if relevant; document reuse decisions and licenses. Implement the smallest cohesive vertical slice using production-quality code.
4. Add deterministic unit tests, negative paths, integration tests and fixtures as relevant. Run the exact commands and inspect actual exit status. Never weaken a test to obtain green CI.
5. Update development status with task ID, actual changes, commands and results, commit/PR links when known, remaining risks, next task and any skipped test reason. Mark DONE only with evidence.
6. Commit focused changes with a task ID in the message. Keep target identifiers out of tracked content. Do not force-push, overwrite unrelated changes or modify repository settings without approval.
7. For public release, verify all acceptance gates and distinguish planned, implemented, tested and authorized features.

Cross-cutting definition of done: correct behavior on supported input; explicit unknown/failure handling; tests for regression and edge cases; documented interfaces; no secret/private data committed; no claims without evidence; appropriate code review; successful applicable builds/tests or a BLOCKED status with a concrete reproduction.

## 7. Immediate queue

P00.01 → P00.02 → P00.03 → P01.01 → P01.02 → P01.03. Once data contracts stabilize, P08.01/P08.02 may proceed in parallel with P02. Begin feature detector work after replay and profile contracts are stable. Do not jump directly from the empty dashboard shell to live action execution.
