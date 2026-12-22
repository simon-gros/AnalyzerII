# AnalyzerII source audit

## December 22 review

The [December 22 audit of cb1370e](AUDIT_2026-12-22.md) records eight engineering findings with source links, reproduction cases and proposed regression tests. The main risks are lost XP awards, incorrect target attribution, combat gaps and false XP alerts. Four malformed Hunter imports were reproduced on temporary copies. The other findings come from source and workflow inspection.

The documentation changes accompanying this report leave all eight engineering findings open. See [Development Status](DEVELOPMENT_STATUS.md#current-checkpoint) for evidence and the [Master Roadmap](MASTER_ROADMAP.md#immediate-queue--live-first) for delivery order.

## Review findings

### December 21 review and offline fixes

Reviewed [9ef6c39](https://github.com/simon-gros/AnalyzerII/commit/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94) on 2026-12-21. The review traced the Windows capture helper, Rust recognition and ledger, managed session and WPF controls, profile editor, build dependencies and Python/SQLite tools. It included adjacent tests and the implementation handoffs. The database findings were reproduced. The Windows findings come from source inspection. No Windows build, live gameplay, profiler run or fixes are claimed here.

**Status 2026-12-21: all seven findings fixed offline with regression checks; no gameplay recheck yet.**

| Finding | Commit | Regression evidence |
| --- | --- | --- |
| P16.03/.04 isolated drop | ce44da7 | A lower reading suspends pace; three consistent non-decreasing lower readings confirm a rollover (also across a gap); a return cancels it. Gains count only above the highest credited position. Overview tests cover 40% -> 39% -> 40%, partial rebound, gap rollover and repeated falls; two mutants fail. |
| P08.09 slow inference | 5f5e3b7 | Answers publish in frame order while a newer frame is queued. Fake worker with 750 ms inference, 500 ms frames and 2 s lifetime publishes ordered fresh readings; the previous rule published none. |
| P04.03 draft loss | 9f502c2 | Profile switch, import, new local profile, folder change and close ask Save / Discard / Cancel. Core DraftGuard tests cover cancel, failed save and discard. The WPF dialog was built but not exercised interactively. |
| P33.07 pack validation | 27cd68b | Exact integers (no bool/float/text), levels 1-59, representable amounts, distinct corroborating sources; integer CHECKs in the schema; no output file on failure; `--xp-level` requires `--pack-id`. All five review probes plus eight more rejected (8 tests). |
| P17.01 / P32 reconciliation cost | 2d04341 | Summaries cached per append count, signal and source; equal to full reconciliation after each of 2000 mixed appends. At 65,536 entries one reconciliation took 7.31 ms; 10,000 cached reads 7.66 ms. |
| P04.04 / P08.03 profile list | ead3b96 | Editor save or profile creation and editor close reload the shell list; a valid selection is kept, a removed one cleared, a failed read keeps the list, and a changed calibration of the selection stops the reviewed watch. |
| P00 / P10 native DLL | eb1b988 | DLL is a declared cargo output of an ALL target; managed builds fail with a clear message when it is missing. Disposable Debug and Release builds regenerated the deleted DLL and the next build was a no-op. |

Use the [current checkpoint](DEVELOPMENT_STATUS.md#current-checkpoint) for live evidence and the [roadmap](MASTER_ROADMAP.md#immediate-queue--live-first) for task order.

### Historical failure cases at 9ef6c39

The examples below describe the code before the seven fixes above. The line links refer to the reviewed revision.

| Priority and task | Trigger and consequence | Proposed change and regression check |
| --- | --- | --- |
| Critical · P16.03/.04 | [BarPaceTracker.Observe](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Core/Shell/LiveBar.cs#L51-L70) resets active time and records a baseline on any lower value. One erroneous low frame can erase a warmed-up estimate. A drop alone cannot establish a level change. | Suspend the estimate while a drop is uncertain. Confirm the new baseline with consistent evidence. Test 40% → 39% → 40%, a sustained drop across a gap and a genuine rollover. Never count the rebound as a gain. |
| High · P08.09 | [NumberWatch.Offer and RunNumbersAsync](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Core/Shell/LiveNumber.cs#L49-L67) replace the queued frame. [Publication](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Core/Shell/LiveNumber.cs#L127-L154) also discards each answer superseded by an offer. Sustained inference slower than the offer interval can suppress every reading, even inside its freshness budget. | Keep one pending frame. Test a 500 ms stream with 750 ms inference and a 2 s lifetime. Require forward progress with ordered, fresh results while rejecting revoked, expired and invalidated evidence. |
| High · P04.03 | [Changing profiles](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Desktop/Calibration/CalibrationViewModel.cs#L160-L191) replaces the draft. The [discard confirmation](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Desktop/Calibration/CalibrationWindow.xaml.cs#L19-L25) runs on close only. | Offer Save, Discard and Cancel before replacing dirty drafts, including import and profile creation. Cancel or failed save must preserve the selection and edits. |
| High · P33.07 | [XP import](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/game-data/build_database.py#L42-L45) and [SQLite constraints](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/game-data/schema.sql#L14-L15) admit malformed levels, amounts and confidence claims. | Add the [negative tests below](#database-validation) before using the data in P33.09. |
| High · P17.01 / P32 | [Pace calculation](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Core/Shell/LiveBar.cs#L75-L83) calls [Summary](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Core/Ledger/ObservedLedger.cs#L50-L55) on the dispatcher. [Rust reconciliation](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/rust/analyzer-core/src/ledger.rs#L50-L87) scans entries and rebuilds collections even when no event changed. The cost grows with session length. No latency regression was measured. | Reuse a summary keyed by ledger revision, source and signal. Preserve overflow and baseline handling. Compare with full reconciliation after each append and measure repeated reads at capacity. |
| Medium · P04.04 / P08.03 | [Desktop profile IDs](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Core/Shell/ShellViewModel.cs#L85-L96) load once. [New local profile](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Desktop/Calibration/CalibrationViewModel.cs#L341-L355) refreshes only the editor. A new profile can require a restart before selection in Overview. | Refresh the shell list after a successful creation or editor close. Preserve valid selection and require review for any changed calibration. |
| Medium · P00 / P10 | [CMake](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/CMakeLists.txt#L25-L36) tracks the static library as its output. The [desktop](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj#L8-L16) and [smoke project](https://github.com/simon-gros/AnalyzerII/blob/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94/tests/managed/AnalyzerII.Smoke.csproj#L5-L16) copy the DLL only when present. A missing DLL can escape incremental builds. | Declare the DLL as a required output and validate the matching configuration. Remove only the generated DLL in a disposable build and check regeneration in Debug and Release. |

### Database validation

Python 3.12.16 on Linux ran the following commands at the reviewed revision. Each exited 0. All five tests passed, all four packs built and the explicit level 3 query returned 1,400 reference XP. The output path must be unused.

```sh
python3 -I -m unittest discover -s game-data -p test_database.py -v
python3 game-data/build_database.py --output review.sqlite
python3 game-data/build_database.py --output review.sqlite --pack-id forever-progression-2026-12-21-v1 --xp-level 3
```

For each probe, copy the [progression pack](../game-data/packs/forever-progression-2026-12-21-v1.json) to a temporary directory, change only the indicated field on the level 3 row and build a fresh database with `--pack`. Inspect the stored row and query level 3. The shipped data was unchanged.

| Input in the temporary pack | Observed result |
| --- | --- |
| `xp_to_next = "unknown"` | Stored and returned as text |
| `xp_to_next = 9.5` | Stored and returned as a fractional value |
| `xp_to_next = true` | Returned as 1 XP |
| `level = 3.5` | Fractional level stored, integer level 3 lookup returned null |
| `corroboration = []` with `corroborated_reference` | Returned corroborated confidence with zero supporting records |

Require exact Python integers before SQLite conversion, excluding booleans. Check levels 1–59 and positive representable amounts. Enforce integer storage in the schema and require a distinct supporting source for corroborated claims. Reject invalid packs without leaving an output file. Add each case to [test_database.py](../game-data/test_database.py). The CLI defaults to the Hunter pack, so an unqualified `--xp-level 3` returned null even with all packs present. Make pack selection explicit in usage and diagnostics.

### Progress as of December 21

| Original findings | Implemented since December 14 | Still open |
| --- | --- | --- |
| SA01–SA04 | Reviewed crops without preview, helper generation, frame ID and capture time, prepared bar reader and persistent numeric worker | Cross-view authorization, real numeric calibration, slow-worker behavior and simultaneous fields |
| SA05–SA07 | Typed XP rises, embedded Activity, opt-in XP notification policy, pause and retirement | General event routing, end-to-end live alert evidence, embedded combat monitors and character-aware recovery |
| SA08–SA10 | Per-watch bar pace and ETA, shared bounded ledger, four offline packs, database tests and fake OCR worker | Exact awards and rolling charts, managed reference reader, robust input validation and build dependencies |

The [GUI review](GUI_REVIEW.md) covers the player workflow. Retain the current capture, recognition, session and chart components. Extend them for the next observed fields and keep reference facts distinct from player observations.

---

## Historical audit of December 14

The remainder of this file preserves the original findings and recommendations at their dated baseline. Check the table above before taking action on an earlier finding.

Audit date: 2026-12-14. Repository checkpoint: [5c5be48](https://github.com/simon-gros/AnalyzerII/commit/5c5be4869968305114f4087ce42d7b1520b4638c); latest application-source baseline [39bed4d](https://github.com/simon-gros/AnalyzerII/commit/39bed4d24f6925184b81f98cf53aebae45716c86). Subsequent functional additions are Python/SQLite reference authoring and curated data packs (P33.07/.08), not a new game runtime. This is a targeted static audit of the source tree, capture/recognition/managed lifecycle, event and detector contracts, reference builder/schema, project files and test coverage; not a full line-by-line security audit, profiler run, Windows build or actual gameplay test. Findings below distinguish direct source observations from prospective integration risks. No code or reference data changed.

**Decision:** retain the current Windows/C++/Rust/C#/Python architecture and proven bounded components. The central defect relative to the new product direction is integration incompleteness, not demonstrated algorithmic failure. Do not restart the project, rewrite the capture backends, remove offline labs, or build a second live pipeline. Extend the existing components in the order already defined by [Master Roadmap](MASTER_ROADMAP.md); audit IDs below are finding labels, not new roadmap phases or a second queue.

## 1. What the code actually does

| Existing path | Source evidence | What it establishes / does not establish |
| --- | --- | --- |
| Native capture | [WGC](../src/native/wgc.cpp), [CaptureSession](../src/native/capture_session.cpp), [capture CLI](../tools/capture_cli.cpp) | Existing WGC backend, capture identity, resize/teardown handling, frame timing, bounded native capture-session polling. The desktop monitor uses a separate status/crop protocol over the same WGC backend, not the native CoreSession event path. |
| Desktop window monitor | [WindowMonitor.cs](../desktop/AnalyzerII.Desktop/WindowMonitor.cs), [WindowStatus.cs](../desktop/AnalyzerII.Core/Shell/WindowStatus.cs), [LiveCrop.cs](../desktop/AnalyzerII.Core/Shell/LiveCrop.cs) | Explicit PID, native crop, 500 ms delay between polls, user-revealed preview and generation checks. No persistent calibrated detector runner, event output or connection/re-entry engine. |
| OCR | [OCR service binary](../rust/analyzer-ppocr/src/bin/analyzer-ocr-service.rs), [service protocol](../rust/analyzer-core/src/ocr/service.rs), [client](../desktop/AnalyzerII.Core/Ocr/OcrPreviewClient.cs), [LiveOcr](../desktop/AnalyzerII.Desktop/LiveOcr.cs) | Long-lived process protocol already exists; calibration editor reuses a client. Manual live read opens a service per request and reloads profiles. No automatic live field scheduling. |
| Profiles | [Rust profile model](../rust/analyzer-core/src/profile.rs), [managed resolver](../desktop/AnalyzerII.Core/Profiles/ProfileResolver.cs), [NumericPreview](../desktop/AnalyzerII.Core/Ocr/NumericPreview.cs), [editor](../desktop/AnalyzerII.Desktop/Calibration/CalibrationViewModel.cs) | Validated inherited profiles, anchors, scaling, confidence, staleness and cadence fields. Preview can check one enabled ocrNumber field; editor is recording-based. |
| Core event path | [AnalysisSession](../rust/analyzer-core/src/session.rs), [C++ bridge](../src/native/pipeline.cpp), [Rust ABI](../rust/analyzer-ffi/src/lib.rs), [Rust events](../rust/analyzer-core/src/events.rs), [managed validator](../desktop/AnalyzerII.Core/Events/EventStream.cs) | Ordered/versioned frame and NDJSON events, bounded event queue, deterministic replay; current frame submission emits only mean luma. No live detector or domain ledger connected. |
| Domain recognition | [cooldown recognizer](../rust/analyzer-core/src/cooldown/recognition.rs), [health](../rust/analyzer-core/src/health.rs), [threat tracker](../rust/analyzer-core/src/threat/tracking.rs) | Reusable pure recognition, evidence and state logic; separate bounded offline presentation adapters and isolated simulation. No live session wiring. |
| Dashboard | [ShellViewModel](../desktop/AnalyzerII.Core/Shell/ShellViewModel.cs), [ReplaySession](../desktop/AnalyzerII.Core/Shell/ReplaySession.cs), [Overview](../desktop/AnalyzerII.Core/Shell/Overview.cs), [EventLog](../desktop/AnalyzerII.Core/Shell/EventLog.cs), [MainWindow](../desktop/AnalyzerII.Desktop/MainWindow.xaml.cs) | Working WPF shell, sample/replay provenance, chart presentation, imported event log, offline health replay. No production live metric projection; StartSession starts a health demo. |
| Notifications | [AlertSettings](../desktop/AnalyzerII.Core/Shell/AlertSettings.cs), [MainWindow](../desktop/AnalyzerII.Desktop/MainWindow.xaml.cs) | Existing saved category policies and preview text. No runtime rule-to-OS delivery sink demonstrated. |
| References | [schema](../game-data/schema.sql), [builder](../game-data/build_database.py), [pack guide](../game-data/README.md), [managed project](../desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj) | Versioned JSON, generated SQLite, Python CLI, candidate filters and provenance. No managed reader, provider or pack selection in desktop runtime. |
| Verification | [check.ps1](../scripts/check.ps1), [managed smoke project](../tests/managed/AnalyzerII.Smoke.csproj), [shell tests](../tests/managed/ShellTests.cs), [OCR preview tests](../tests/managed/OcrPreviewTests.cs), [database tests](../game-data/test_database.py) | Broad regression foundation with specific tests for preview revocation, late work and sample isolation. These do not prove continuous gameplay, real toasts, packaging or database correctness in this environment. |

## 2. Current versus intended critical path

Current: WGC monitor → optional manually revealed crop → manual Read number → per-read OCR service → expiring diagnostic string. Separately: replay → AnalysisSession mean-luma NDJSON; offline JSON detector fixtures → dedicated tool windows/health demo. These are valid development slices; none is the intended live loop.

Target A1/A2: authorized pinned window/profile → existing native crop transport → resolved field/anchor plan → one persistent bounded recognition worker → canonical qualified observation → existing managed state projection → existing Overview + one policy/notification sink. Domain tracking, reference resolution and metrics extend that same path. Preserve the manually revealed preview and replay diagnostics as consumers, not as prerequisites for live analysis.

## 3. Findings and recommended changes

### SA01 — P08.08/.09 / A1–A2: separate processing authorization from preview visibility (critical)

Direct evidence: LiveCrop is an identity-bearing, user-revealed rectangle. RevealRegion is permitted only on Overview; changing SelectedSection calls HidePreview; HidePreview revokes requestedCrop and cancels reading. WindowStatus.StartWindow asks monitor for requestedCrop, so no analytical pixels arrive while preview is hidden. SelectedProfile cancels a read but does not create an analysis configuration. LiveReading.ReadNumberAsync operates on Preview and ends as a string explicitly labeled “not a live metric.”

Change: retain all preview revocation and privacy behavior. Add explicit session-analysis authorization for selected enabled profile regions, distinct from displaying pixels or recording. Build immutable generation-scoped plans from existing ProfileResolver, including anchors and one supported field; request only bounded approved crops. No automatic startup capture or unrestricted full-window ingestion. Navigation may hide pixels while a separately authorized analysis session continues; stop/pause/profile edit/source change/layout invalidation revoke outstanding analytical work. Do not repurpose HidePreview to silently grant capture permission. Add the smallest session coordinator/analysis path behind existing ShellViewModel and keep read-number as a diagnostic over shared qualification.

Tests: hidden preview never publishes pixels; explicit analysis can produce a qualified metric with preview hidden; navigation alone cannot start analysis; stop/profile change suppresses late results; unapproved/disabled/unanchored field unknown. Live first-field evidence under A1.

### SA02 — P03/P08.09 / A2: reuse the existing OCR worker (critical)

Direct evidence: LiveOcr.Read loads ProfileCatalog, reads override, resolves layout and invokes StartAsync for each request, then disposes service. StartupTimeout is 60 s, RequestTimeout 15 s. The Rust executable already loops over stdin lines with a persistent provider; CalibrationViewModel already keeps an OcrPreviewClient instance. Profile declares pollIntervalMs and staleAfterMs. WindowMonitor hardcodes a 500 ms post-response delay, independent of profile.

Change: move provider lifetime and resolved-plan lifetime to the analysis session/worker; cache profile by selected ID, digest, layout generation and scale. Re-resolve on explicit configuration or geometry change. Warm provider once, then serialize one in-flight request per worker; keep at most a bounded newest eligible sample and skip obsolete frames. Start with one region; do not design a general scheduler, binary transport or multiple provider processes before measuring. Schedule via existing profile cadence, distinguish capture/recognition/UI publication and measure actual frame age. Provider fallback must retain explicit quality semantics (do not promote unsupported confidence scores). Reuse PP-OCR's existing DirectML/CPU recovery, Windows OCR where it has a documented qualification policy, and existing preprocessing rather than a new OCR engine.

Tests: fake provider startup once, N repeated reads, slow OCR backpressure, stale completion rejected, provider failure and bounded restart, no automatic model download. Measure p50/p95 including startup separately. P10 performance targets remain unchanged; 500 ms poll delay alone is not a measured latency.

### SA03 — P02/P03/P08.09 / A2: fix continuous transport and cancellation assumptions (high)

Direct source observations:
- Native monitor transmits crop dimensions/timestamp and then textual frame/unchanged status. It internally has backend frame_id but does not transmit that ID in the crop header. Managed WindowStatus retains timestamp/pixels, not frame identity; NumericPreview constructs FramePixels with id zero. Existing shell test explicitly accepts a new preview crop from an unchanged frame.
- Monitor loop opens WgcCaptureBackend directly rather than using CaptureSession, which already discards repeated IDs and implements bounded retry/cancellation. Its current pinned PID/window checks and explicit resize failure are useful safety behavior.
- OcrPreviewClient.ReadAsync builds the hex request before acquiring its gate. Its catch kills the worker on an internal timeout, but not when the caller's cancellation token is already canceled. In a persistent client, a canceled in-flight request could leave unread/partial output that is then paired with the next request. This is a source-visible protocol risk, not an observed crash.
- WindowMonitor awaits ReadAsync with a six-second WaitAsync, which can time out the wait without necessarily canceling the underlying pipe read. EndDemo cancels/disposes monitoring and immediately returns to Idle; worker shutdown is not awaited. Existing generation checks suppress late UI publication, but do not by themselves guarantee old process termination before restart.

Change: extend/version the private monitor protocol minimally to carry original frame identity, source generation, physical crop dimensions/origin and monotonic stamp; do not fabricate new observations from cached unchanged captures. Same source frame may supply distinct authorized regions; dedup by source/frame/field, not timestamp alone. Reuse existing CaptureSession lifecycle semantics where compatible with pinned selection and crop-only privacy, not an unreviewed full-frame fallback or a second backend. Distinguish cancellation before sending from interrupted I/O; after an interrupted request, transport failure, bad response ID or malformed protocol, retire/drain safely and restart rather than reuse a desynchronized client. Bound request allocations and line lengths at both ends, including input before decode; make teardown bounded, await owned worker retirement before replacement, keep UI responsive. Native/managed QPC basis is already documented; verify clock alignment and unchanged behavior on Windows rather than inventing a clock conversion. Retain monitor-v1 for diagnostics/tests until consumers are migrated.

Tests: duplicate frame, same-frame different region, partial/malformed response, external cancellation before/during/after request, child exit, stale response, resize/minimize/closed window, rapid stop/restart and repeated shutdown. Validate process counts and memory during representative soak.

### SA04 — P04/P03/P05–P07 / A1–A2: move snapshot qualification into reusable field logic (high)

Direct evidence: Rust profile Kind supports OcrNumber, ColorCoverage and IconPresence; Unit supports Count, BasisPoints, Milliseconds, Boolean. NumericPreview.Prepare is C# diagnostic-specific, reads merged JSON, checks anchors, forces at least 9500 bp and only ocrNumber; Qualify accepts two named PP-OCR providers and returns a decimal. Domain recognizers already have richer evidence types. The service response has rows/fragments/bounds, but C# ParseResponse retains joined text, single number, aggregate confidence and timing only.

Change: reuse resolver/profile guards, expose a narrow typed field-plan/result contract, make diagnostic preview a caller. Keep the existing confidence/anchor guard until a measured replacement is accepted; do not lower it for speed. For first A2 field, retain its units, field identity, quality, provider, original frame and expiry. Add text/structured fragment support and explicit semantic bindings only when A3 requires a real visible loot/progression source; do not assume the numeric schema can read chat, named entities or composite HP. Preserve locale and parsing rules in Rust; avoid separate C# and Rust domain parsing. Live calibration editor should reuse the authorized crop source later, not require a separate recorder or unrestricted preview. No bulk schema rewrite.

Tests: profile-disabled/replay-only/anchor mismatch/scale/crop boundary, partial/ambiguous text, missing confidence and wrong unit, unknown vs zero, exact same inputs in preview and live path. Keep actual game identities local.

### SA05 — P01/P08.09/P17 / A2–A3: extend the existing event session, not a second bus (critical)

Direct evidence: AnalysisSession::submit_frame emits frame.mean_luma and has bounded ordering/sequence machinery, but SessionConfig only carries session_id/profile_id/mode/start time. Rust Body and C# EventBody know session.started, observation, session.ended and unsupported. Existing C ABI frame submission does not accept qualified OCR results. EventLog is an imported-file projection; no incremental live feed is wired. The mean-luma observation is a valid capture/replay diagnostic, not game intelligence.

Change: keep current ABI/NDJSON and golden replay fixtures. Add a minimal, validated qualified-observation entry point into the existing sequencer (a compatible versioned ABI/adapter extension with C++/Rust/C# contract tests); use original capture identity, monotonic timestamp, typed value/unit, quality, provenance, scope and expiry. Do not manufacture full frames to pass OCR into submit_frame or emit parallel sequences from each feature. First A2 uses existing observation events and one state projection; only A3 adds the smallest versioned domain payload needed for XP/loot event identity/multiplicity and exact units. Out-of-order completions and late events must not corrupt stream ordering: drop obsolete completions or order explicitly within a bounded policy; preserve source time separately. Keep mean luma available for diagnostic/golden compatibility, not a required extra live metric on every crop. Route incremental validated events to a bounded in-memory ledger and Overview; persistence/export follows P19, not a prerequisite. Separate event transition from snapshot; use session/field/source identity and re-prime on gaps.

Tests: producer/consumer parity, monotonic sequence, bounded overflow, unknown/stale observations, identical legitimate acquisitions vs repeated screen history, gaps/reset, live/replay segregation and deterministic replay unchanged. Do not publish unsupported/unknown typed domain events as zero.

### SA06 — P05–P07/P09/P11 / A2–A6: extract reusable per-observation domain transitions (high)

Direct evidence: cooldown Recognizer::observe/snapshot and threat Tracker::update are useful incremental APIs. Health evidence/reconcile is reusable; health/dashboard.rs evaluate walks offline replay ticks with per-entity History, fixed replay timing and threshold/simulation decisions. Rust health and threat FFI endpoints evaluate complete replay JSON; managed HealthReplay.Load uses output-size negotiation and invokes Evaluate twice. The desktop tool windows and replay projections have distinct DTOs.

Change: retain core algorithms, regression cases, presentation models and offline wrappers. For health, lift only the relevant per-entity threshold/state logic into a shared incremental helper with explicit monotonic time and identity; keep offline evaluator as adapter. Extend cooldown/threat through their existing trackers. Do not repeatedly feed a growing session replay to the FFI on each frame or rewrite all three domain modules before first live observation. A2 starts with one verified health/progression state and one threshold/milestone policy; no synthetic action scheduler in live. P09 shares a minimal pure rule decision and explanation, P11 maps existing AlertPolicy category settings to a single bounded sink and in-app fallback. Dedup/cooldown by rule/entity/session; replay and sample side effects disabled. Subsequent modules reuse actual qualified events and tracking; retain domain-specific rules/units rather than one oversimplified generic detector.

Tests: same pure transition in replay/live with controlled time, identity changes, threshold crossings and hysteresis, expired state, repeated alerts, disabled category, simulated vs actual mode, Windows toast smoke. No live game input.

### SA07 — P08.06/.07/.09/P12/P34 / A2–A5: consolidate lifecycle and presentation incrementally (high)

Direct evidence: ShellViewModel.StartSession is StartDemoAsync; ReplayPhase contains both replay and monitor states; PauseSession only works for Playing/Paused replay. EndDemo stops both monitor and replay, App.xaml.cs uses DispatcherTimer for demo only. Overview has Live provenance enum but monitor builds an empty snapshot; EventLog.Show replaces loaded-file data. Existing UI contains planned navigation and 14 Overview cards. Native project and WPF shell are valuable.

Change: retain controls and views, evolve one managed session lifecycle with explicit mode/source plus generation (idle, connecting, active, paused, stopping, disconnected/error, replay completion). Make the selected live start/stop/pause path explicit without relabeling demo as live; invalidate metrics on pause/source loss/profile change, retain accepted totals with coverage only where appropriate. Separate preview authorization, active analysis, notification mute and optional recording. Keep dispatcher publication immutable and bounded/coalesced, not one unbounded UI callback per frame; reuse charts with unknown gaps and unit axes. Existing replay clock is separate from live timestamps. Add one live projection and reuse existing tiles; no new dashboard or placeholder panels until there is data. P12/P34 share this coordinator later; initial authorized session-scoped data need not claim character identity. Cross-character persistence/recovery needs verified scope. Do not remove demo or history tools; they become diagnostic/review consumers. Per [GUI Review](GUI_REVIEW.md), Health, Threat and Cooldowns live details belong inside the maximized main workspace; migrate existing replay content incrementally, keep explicit historical access, avoid automatic focus activation.

Tests: start/pause/resume/stop on both source modes, late callback, concurrent start, shutdown/restart, source loss, sample/replay isolation, actual live value age/quality, no leaked worker, no false notification. UI responsiveness and representative acceptance.

### SA08 — P16/P17/P19/P32/P35 / A3 onward: derive metrics once (important)

Current Overview rate chart is deterministic sample series; Timeline and replay export are presentation-specific, not a measured canonical ledger. No live XP/loot/fishing/character-evidence modules in inspected tree. Do not discard chart control or synthetic tests. After A2, add one locale-aware observed event classifier, shared count-sensitive temporal reconciliation and bounded event store; derive XP/gold/item rate series, exact event vs unit counts and coverage. Real observed events, not every OCR snapshot or tooltip, count once. Add persistence only after stable session and identity semantics; use one logical observation ledger for history and P35 evidence. Do not create distinct databases/clock/recognizer per activity. P35 knowledge remains separate from measured completion; begin with relevant evidence fields, not a generalized learner or action scheduler. Add actual fishing/quest/companion modules through this same path. Compare prior sessions only with matching scope and coverage.

### SA09 — P33.07–.09/P37 / A4 (independent useful work): integrate and harden existing reference data (high)

Direct evidence: builder uses Python sqlite3 and versioned pack-scoped primary keys. trainer offers in NPC metadata and class ability ranks in separate tables/pack IDs; entity_relation is constrained to entities in a single pack, so cross-pack trainer-to-rank identity is not yet a database relation. query_entities uses name substring and COALESCE(minimum_level,quest_level) for reference filtering; training_candidates suppresses explicit conflict rows but is a reference candidate view, not actual availability. Existing pack statuses are reference_only_until_build_review. Managed runtime has no reader/dependency; generated .sqlite is ignored and not packaged. No tests independently run yet.

Change: run existing Python tests and both-pack build first. Check failure cleanup/connection close on Windows: sqlite3 connection context manager manages transactions, not guaranteed closure before unlink; use explicit close and atomic publish as needed, test malformed/duplicate pack and failed import cleanup rather than assume it works. Keep immutable source JSON/SQLite projection and no runtime Python requirement. Add one read-only managed reference reader over existing schema using a justified supported SQLite library, no separate ORM/service process. Integrate with project build/package paths, version checks, missing DB/failure UI. Select pack by edition/build/locale and scope; require explicit reference-only labeling on unknown compatibility; use exact typed identity or ambiguity result, not substring auto-selection. Multiple same-name taming quests are an important regression case. Add a small cross-pack resolution/link contract only when trainer rank or quest lookups need it; do not merge on name or mirror whole datasets. Use stable provider IDs when verified and retain provenance, variant and conflict. Prefer existing local packs before runtime cache/network; implement first offline item/ability/NPC/quest sheet from local facts, then permitted provider only for missing fields. A reference-only candidate cannot mark skills learned or quests available. P35 consumes verified live evidence separately.

Tests: both packs, read-only opening/compatibility, duplicate names/ranks, nullable fields, same ID in different edition/build/scope, missing DB, corrupt schema, failed import cleanup, cross-pack relationship unresolved fallback; no network for local hit. Actual trainer/loot observation and provider validation separately. Do not increase data breadth at the expense of runtime reader.

### SA10 — P00/P03/P08/P10 / all slices: correct build and test dependencies (high)

Direct evidence: managed smoke project and desktop project conditionally copy analyzer_ffi.dll from native CMake cargo output; desktop copies capture executable if present. A standalone managed check may therefore use missing or stale native output. The OCR service binary requires analyzer-ppocr's optional medium feature; ordinary cargo test --workspace --locked does not enable it. Desktop project does not build/package that service automatically; LiveOcr.FindService searches configured path, adjacent executable or target/release ancestor. No runtime SQLite integration in build. Default tests intentionally need no external model files.

Change: document native prerequisite and explicit optional OCR service build for relevant live tests; verify actual current artifact/configuration, not just a successful WPF compile. Add narrow repeatable live-worker test/fake subprocess path independent of model, then run optional accelerated provider build/test on supported machine with local verified assets. Keep normal model-free regression fast. Add managed reference reader test dependency only when introduced. Defer installer/artifact bundling to P10 except for minimum developer launchability; no CI billing work. Existing tests remain, and affected boundary checks run after contract changes.

## 4. Retain, adapt, retire

| Decision | Components | Why |
| --- | --- | --- |
| Retain unchanged until a demonstrated issue | WGC/GDI/BMP backends, frame validation, DPI/resize/teardown regressions, Rust OCR provider/pixels/number parsing, model validation, ABI and NDJSON contracts, profile inheritance/digest/layout, UI theme/design/chart, reference packs/schema | Existing useful functionality and tested interfaces; no evidence a wholesale replacement helps. |
| Adapt now within A1/A2 | WindowMonitor/LiveCrop/WindowStatus, LiveOcr/OcrPreviewClient/NumericPreview, AnalysisSession and managed event ingestion, ShellViewModel/ReplaySession/Overview, first P09/P11 policy/sink | These are the disconnected or prototype-specific seams on the critical path. |
| Adapt when a domain arrives | Health/threat/cooldown offline adapters and domain trackers, event classifications, chart/history/export projections, local reference reader, P35 evidence and P12/P34 coordinator | Existing domain logic can be shared, but avoid rewriting all features before they have real data. |
| Retire from the production live path only after replacement | Per-read OCR process launch and profile reload, preview-dependent analysis, zero-id synthetic crop identity, full replay re-evaluation per live update, mean-luma-only event production, fixed demo tick assumptions in live, sample-only metric wiring | These were reasonable bounded prototype choices, not production behavior. Preserve manual diagnostic/replay functionality and tests. |
| Avoid / discard proposals, not tested code | New capture backend, second OCR engine, duplicate ledger or reference DB, universal plugin/ontology runtime, new all-purpose scheduler, full UI rewrite, per-feature worker/process/store | They delay the first useful live output and duplicate capabilities. |

No recommendation to delete a working module now. Remove superseded code only when its callers are migrated, tests remain or are equivalently replaced, and its behavior is accounted for. Do not delete historical fixtures or reduce scope to speed up development.

## 5. Agent implementation notes by existing queue

- **A1/A2, SA01–SA07:** first useful vertical slice. Start actual authorized session evidence and existing local profile. Introduce the smallest persistent worker/typed frame identity and event adapter, then publish one real field to existing Overview and route one notification; fix lifecycle/cancel at the same seam. Do not solve all domain semantics first. If game access unavailable, implement/fake-test the relevant worker/protocol behavior and record live gate blocked; do not claim live acceptance.
- **A3, SA04/SA05/SA08:** support one named progression/loot observation and meaningful transition with count-sensitive reconciliation; measured chart first, history later.
- **A4, SA09:** independently verify existing database tooling, build one local reader/sheet; use existing records for trainer/quest/item/NPC and only expand missing useful fields. Live and provider evidence remain separate.
- **A5/A6, SA06–SA08:** extend same lifecycle and state to verified character entry/recovery, notification tray, remaining metrics and assistance. Complete remaining capture/recognition/representative matrix and all final gates. SA10 applies throughout.

The [Master Roadmap](MASTER_ROADMAP.md) remains the sole task queue. The above mapping is a technical implementation note, not a second ordering or new mandatory framework. P21 reuse and P30 evidence work should be minimal and relevant to each slice; P35 only needs initial compatible evidence contracts now.

## 6. Verification limits

This audit inspected repository files and source control progression; no Windows executable was run, no live game was observed, no database was generated/tested and no performance was measured. Prior local Release passes in Development History remain historical, not revalidated. Specific cancellation/cleanup issues are static risks to reproduce with tests, not claims of observed failures. No automated whole-tree analysis or security certification. The recommendations intentionally retain the existing technology stack, task IDs and acceptance gates. Record real results in [Development Status](DEVELOPMENT_STATUS.md) as code is implemented.
