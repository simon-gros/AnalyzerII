# AnalyzerII — Master Roadmap

Status: active implementation through P08.06; foundational and offline detector slices implemented, partial live desktop integration. No functional parity or release readiness claimed.
Authority: this document is the implementation sequence and acceptance contract for AnalyzerII. AGENTS.md defines execution rules. Update both this roadmap and docs/DEVELOPMENT_STATUS.md as work proceeds.

## 1. Product definition

AnalyzerII is a Windows-only C++23, Rust 2024 and C#/.NET 11 application for real-time visual observation, activity-specific analysis and session telemetry. It should reach the functional quality of ClientAnalyzer's screen capture, OCR and desktop dashboard while developing independent profiles, recognition models and presentation tailored to a different target application. Do not name that target in tracked public text, sample files, logs, project identifiers or commit messages. Use neutral identifiers and locally configured selectors. Do not copy target-specific profiles, thresholds or assets from the predecessor.

Final product priorities: reliable visible-window capture; high-quality OCR and pixel recognition; a responsive modern desktop GUI; a rich live dashboard; smart cooldown monitoring; numeric health and threat monitoring; OCR-based fishing analytics; native Windows notifications; internet cutoff detection and session re-entry after disconnection; Battle.net launcher-to-designated-character login and same-character recovery; inventory and consumable tracking; experience and progression goals; loot, currency and combat analytics; unified OCR EXP/hour, gold/hour and individual drops/hour dashboard; edition-specific external reference enrichment with contextual sheets for observed items, NPCs, spells, abilities and other supported entities, including item quality and source-specific drop rates; AFK and capture-health monitoring; activity efficiency and historical statistics; buffs/debuffs; dynamic panel discovery; reusable cross-application engine infrastructure; persistent class-specific learning and cross-character progression transfer; account-wide progression, competitive match review, professions, camping/preparation, quest and instance progression, combat learning, MaxDPS target-dummy rotation training and comparative DPS research, equipment/economy planning, interface/ruleset compatibility and reproducible educational laboratories; configurable rules with explicit confidence, recency and availability. Action recommendations and automatic action scheduling are first-class design requirements. Actual action execution must remain isolated from observation and may be enabled only through an explicitly authorized integration in an environment permitting it. Synthetic execution is always available for development. Do not implement anti-detection, injection, protected memory access, private traffic interception, or circumvention of platform restrictions.

### Single-edition game ontology (2026-12-14)

AnalyzerII supports one designated game edition only. Neutral domain terminology and reusable engineering components do not imply a multi-game product, a compatibility target for other editions, or a need for a universal game engine. Validate every game-specific semantic rule against the designated edition, current build, ruleset and actual visible evidence.

[Game ontology](GAME_ONTOLOGY.md) defines source-backed entity families, identity and scope, relations, event/state semantics, observed channels and evidence levels. [Gameplay use cases](GAMEPLAY_USE_CASES.md) maps 30 concrete assistance workflows to the roadmap with live acceptance scenarios. Source links are edition-specific for traceability; internal terminology remains neutral. Public research is not live observation and does not establish integration permission.

P08.08 must validate the ontology against the running game; P01/P04/P21/P35 evolve existing typed contracts only as required by a live vertical slice. P33 resolves definitions without conflating them with current player state. No additional universal game engine or parallel ontology store.

### Owner-directed live-first pivot (2026-12-14)

Live-first development is now the primary product and acceptance model. AnalyzerII must continuously observe an authorized running game, interpret visible state in its edition/build and activity context, update the dashboard and provide timely, useful feedback during play. Replay and synthetic fixtures are supporting regression and research tools, not substitutes for representative live validation. Reuse existing capture, OCR, profile, event, chart and rule components; avoid duplicate pipelines or speculative systems detached from observed game behavior.

The prior approach has only one documented representative recorded session. This is insufficient to establish game-specific utility or production recognition coverage. Establish a continuous operational loop and repeated real-game evidence before expanding independent mock systems. P08.08 and P08.09 add explicit live validation and integration tasks without renumbering existing IDs. See [Live Gameplay](LIVE_GAMEPLAY.md). All later domain acceptance gates also require the applicable live-evidence checklist, or an explicit blocked status. Game-facing execution remains permission-gated under P09; proactive application-side actions and notifications are mandatory.

### Educational purpose and methodological scope

AnalyzerII continues ClientAnalyzer's purpose-and-scope approach: dynamic state detection, event monitoring, visual recognition and deterministic replay as reproducible software engineering experiments, alongside a practical live analytics application. See [Purpose & Scope](PURPOSE_AND_SCOPE.md) and [Research Applications](RESEARCH_APPLICATIONS.md). Use synthetic or authorized observations, explicit ground truth, transparent uncertainty and repeatable tests. Simulation emits structured results without external-client commands; live integrations remain distinct and accurately documented. The educational frame describes genuine learning and research deliverables and does not establish permission for external actions.

### Core learning-curve architecture

Persistent class-specific knowledge and transfer between successive characters is a first-class architectural requirement. Every relevant detector must emit typed progression/evidence events suitable for learning and transfer, while preserving provenance and character-specific state. P35 begins with the foundational event/profile design, not after the other features. See [Learning Curve](LEARNING_CURVE.md).

## 2. Reference audit

Review the predecessor at https://github.com/simon-gros/ClientAnalyzer before modifying relevant layers. Reference paths:
- src/capture/{Backend.h,Frame.h,Region.h,ReplayBackend.cpp,WinBackends.cpp,Window.cpp}: backend contract, BGRA frame layout, window handling and replay.
- src/readers/: pixel measurements and coverage checks.
- rust/clientcore/src/{ocr.rs,ocr_engine.rs,ppocr.rs,profile.rs,rules.rs,engine.rs,ffi.rs}: recognition, inference, rules, C ABI.
- rust/clientcore/include/clientcore.h: C ABI ownership and error conventions.
- tools/ClientCapture.cpp: CLI diagnostics and session transport.
- desktop/{Dashboard.xaml,Dashboard.xaml.cs,Session.cs,Connection.cs,Efficiency.cs,Recovery.cs,GameLogin.cs}: UI composition, lifecycle and telemetry.
- bench/ and tests/: evaluation methodology.
- profiles/demo/indicator.json: synthetic declarative rules.

The [cross-game reuse inventory](CROSS_GAME_REUSE.md) records the source-level audit and maps reusable components to P14–P21 and existing phases. P21 is cross-cutting and starts early.

Reference architecture includes Windows.Graphics.Capture (WGC) with D3D11/C++/WinRT, GDI PrintWindow, desktop BitBlt and portable BMP replay; Windows OCR and a PP-OCR/ONNX/DirectML path with CPU fallback. Verify licensing and dependency redistribution terms before importing code or model weights. Existing predecessor benchmark results are comparison points only; do not claim AnalyzerII has achieved them.

## 3. Architecture and ownership

C++: window selection, DPI-aware capture, frame ownership, cropping, bounded queues, replay, diagnostics and native runner.
Rust: image preprocessing, OCR adapters, recognition confidence, generic panel locators, cooldown/health/threat/fishing/inventory/progression/combat/status-effect detectors, capture-health checks, temporal state, class knowledge derivation and compatibility, profile validation and deterministic rules.
C#: WPF/MVVM presentation, process lifecycle, session state, dashboard metrics, configuration, native Windows notifications, connectivity monitoring, recovery coordination, inactivity monitoring, efficiency metrics, local history/persistence, class knowledge storage and progression planning, replay controls and reporting.

Use a narrow versioned C ABI between native and Rust where beneficial, and versioned NDJSON over a managed process boundary initially. Define schema before wiring; reserve stderr for diagnostics. Never pass language-specific objects across ABI. Use bounded buffers and monotonic timestamps. All components consume the same canonical observations. Distinguish observation, derived metric, recommendation, simulated action and authorized action result. Never equate a missing value with zero.

Suggested observation fields: schema_version, session_id, frame_id, monotonic_ms, source, entity_id, signal_id, value, unit, confidence, quality, observed_at_ms, expires_at_ms, provenance. Quality enum: valid, estimated, unknown, stale, occluded, unavailable. Event envelopes include type, sequence and correlation_id. Use stable IDs rather than display strings for routing.

## 4. Implementation sequence

Each work item is independently reviewable; IDs are stable. Status legend: TODO / IN PROGRESS / BLOCKED / DONE. A phase is DONE only after evidence for every acceptance gate is recorded. Do not proceed past a failed dependency except for explicitly independent work.

### Progress checkpoint — 2026-12-14

Reviewed source baseline: [39bed4d](https://github.com/simon-gros/AnalyzerII/commit/39bed4d24f6925184b81f98cf53aebae45716c86) (2026-12-14). Status below reflects that revision, not a release or independent execution of its tests. See [Development status](DEVELOPMENT_STATUS.md) for individual task results and historical verification.

| Scope | Status at checkpoint | Acceptance still outstanding |
| --- | --- | --- |
| P00–P01 | Local baseline and deterministic contracts/replay complete; P00.01 billing investigation waived | Hosted execution unavailable; no hosted pass claimed |
| P02 | Backend/CLI tasks implemented; gate partial | Additional DPI, multi-monitor and post-fix soak |
| P03 | Recognition components and initial synthetic/representative runs implemented; gate open | Consistency checks for unreviewed labels, guarded same-resolution holdout overlays and displaced layouts |
| P04 | Profile v2 and recording calibration gate complete in fixture scope | Live editor source and representative anchor measurements |
| P05–P07 | Offline cooldown/HP/threat recognition, views and simulation slices implemented | Calibrated continuous live integration and applicable domain acceptance |
| P08.01–.04 | Shell, design system, navigation and labeled sample Overview implemented | Broader integration and P08.07 acceptance |
| P08.05–.06 | Partial: panels, replay lifecycle/export, explicit WGC monitor and manual numeric preview | Fishing panels, tray/notifications, continuous metrics, P34 workflow |
| P32 | Partial UI foundation: synthetic three-series chart only | P16/P17 ledger, exact rate aggregation, individual item series and history |
| P09, P11–P31, P33–P40 | Planned or foundational specifications; independent work may begin as dependencies permit | Full implementation and gates; P21/P30/P35 early work remains due |
| P10 | Planned final release | All required feature gates |

The phase specifications below remain acceptance contracts, not a declaration that all bullets are done. The latest handoff reports eight successful local Windows Release check stages at the reviewed source revision. Hosted checks remain unavailable under the owner's billing decision. No additional tests were run for this documentation review.

### P00 — Stabilize baseline (first task)

- P00.01 Verify current main and record hosted CI availability. Owner has identified the current GitHub Actions failures as billing-related; treat billing-related nonexecution as an infrastructure exception, not a coding defect. Do not spend development time investigating, rerunning or attempting to resolve billing failures. Proceed directly to P00.02.
- P00.02 Build C++ on Windows; run CTest. Verify Rust formatting, Clippy and locked tests. Build managed core and WPF shell; run smoke tests.
- P00.03 Resolve toolchain incompatibilities without arbitrary dependency upgrades. Add documented one-command build/test entry points and record exact toolchain versions.
- P00.04 Introduce a release/debug artifact convention and a CI test-report convention. No model downloads in mandatory unit-test jobs.
- Gate: applicable local builds and tests pass, with exact commands and observed results recorded. Hosted GitHub Actions success is not a blocking requirement while billing prevents execution; mark those checks not run (billing), never passed. Record any unavailable platform verification separately. Genuine compilation and test failures remain blocking for the affected task.

### P01 — Data contracts and deterministic replay

- P01.01 Define frame descriptor (BGRA8, dimensions, stride, frame ID, monotonic clock), region coordinates and safe bounds; reject overflow/truncation.
- P01.02 Specify NDJSON observation and session events with schema examples and JSON validation. Add compatibility and malformed-input tests in all languages.
- P01.03 Build offline replay from ordered synthetic BMP or PNG fixtures and timestamps. Support play/pause, stepping, deterministic time and end-of-stream.
- P01.04 Build initial C ABI with opaque handles, explicit ownership, buffer-size negotiation, panic containment and version check. Add cross-language integration tests.
- Gate: identical fixture input produces identical ordered semantic events; invalid frames are rejected; replay requires no external application or OCR download.

### P02 — Production-grade screen capture

- P02.01 Implement C++ Frame/Region/Backend abstractions, enumerate selectable windows and use physical client pixels with per-monitor DPI handling.
- P02.02 WGC primary backend; benchmark D3D11 frame acquisition, resize recovery, GPU staging and device-loss handling.
- P02.03 Add GDI and desktop fallback using supported APIs; reject occluded/untrustworthy frames. Replay uses the same capture backend interface on Windows; no second operating system is supported.
- P02.04 Lifecycle: start idle, explicit selection, minimize/pause, restore/resume, close/reconnect, cancellation, bounded retry/backoff, release resources on stop.
- P02.05 Add CLI commands windows, backends, shot, record, replay, bench, info. Recording opt-in, local, outside tracked source by default.
- Gate: validate window movement, resize, 100/125/150/175% DPI, multi-monitor, covered/minimized windows, 1080p/1440p/4K, invalid selections, and 30-minute capture soak. No stale frame presented as current.

### P03 — OCR and pixel recognition

- P03.01 Port or independently implement predecessor-compatible OCR provider interface. Start with fake provider for deterministic tests; add Windows OCR baseline and PP-OCR/ONNX accelerated adapter after licensing and dependency verification.
- P03.02 Support region-specific crop, contrast/scale preprocessing, text boxes, line grouping, language configuration and numeric normalization. Preserve raw recognized text only when opted in.
- P03.03 Compare DirectML GPU inference and CPU fallback; cache models locally with version/hash manifest, documented download consent and offline readiness checks. Failure must not stop independent pixel readers.
- P03.04 Implement pixel color/shape ratios, template matching, icon presence, and occlusion guards; fuse evidence with OCR instead of guessing when sources disagree.
- P03.05 Establish labeled synthetic/authorized fixture corpus with resolution/UI-scale variation, glow, partial occlusion, animated overlays, fonts and ambiguous digits. Report character error rate, exact numeric match, false positives and p50/p95 latency.
- Gate: on versioned representative held-out fixtures, proposed goals >=98% exact numeric recognition on clean readable regions, >=95% on supported degraded regions, with abstention reported separately; measure rather than invent results. No blind inference when text is missing. Owner decision 2026-12-14: representative fixtures come from owner-authorized recordings at the owner's single client resolution and UI scale; resolution/UI-scale variation is covered by the synthetic corpus only. Representative labels are agent transcriptions without owner review, so each must pass automated consistency checks (temporal plausibility across frames, agreement with an independent recognizer, or an explicit annotator note) and every report must state that the labels are unreviewed. Additional same-resolution recordings may be requested for held-out overlays, panel changes and new fields.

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
- P08.03 Navigation: Overview, Cooldowns, Health, Threat, Fishing, Inventory & Resources, Progression, Learning Curve, Loot & Currency, Earnings & Drops, Reference Library, Combat Analytics, MaxDPS, Status Effects, Efficiency, Sessions/History, Profiles/Calibration, Settings and Diagnostics. Consistent sidebar, session control bar, live status, selected profile and P34 character/realm selector with login progress; persist only non-sensitive preferences by default.
- P08.04 Overview dashboard: session duration, observation rate, active time, ability availability, HP snapshots, threat summary, fish caught, catch rate, inventory capacity, progression goals, P35 class knowledge and current progression-plan summary, loot/currency/combat summary, prominent P32 multicolored EXP/hour, gold/hour and individual drops/hour layered graph, recent rarity/watchlist and reference-data indicators, optional MaxDPS trial summary, active/idle time, status effects, connectivity and re-entry state, alert count, confidence/quality, activity timeline and live telemetry. No metric is displayed as real when sample data is active.
- P08.05 Detailed panels: sortable abilities, health entity cards and time series, threat table and role trends, fishing catch ledger and rate chart, event log with filters, alert configuration, capture preview with optional privacy masking. Charts use bounded rolling windows and gap rendering for unknown data. P32 defines the mandatory unified earnings/drop chart with independent labeled scales and selectable item series. P33 adds edition-specific item detail, source chances and contextual reference links without changing measured rates.
- P08.06 Session lifecycle: start/stop, pause/resume, replay/demo mode, connection/window status, tray behavior, notification throttling, settings persistence, local export of derived metrics and safe shutdown. Integrate the P34 Log in / Start session, cancellation and character switch workflow.
- P08.07 Test UI on representative desktop sizes and DPI levels; screenshot regression fixtures, accessibility audit, layout stress with long labels and missing data, high-rate events, UI responsiveness and shutdown.
- P08.08 Live game discovery and validation: inventory actual visible panels and state transitions with an authorized running game; gather multiple distinct real sessions and representative scenarios using local consented evidence; calibrate regions, verify semantics and measure recognition, coverage and latency. Follow LIVE_GAMEPLAY.md. If access is unavailable, mark the task BLOCKED rather than claiming synthetic acceptance.
- P08.09 Continuous game analysis and proactive feedback: integrate the existing WGC source, bounded persistent OCR worker, profile/anchor checks, typed observation/event stream, session state, dashboard, P09 rule recommendations and P11 real notifications. Continuous qualified updates without manual Read number; explicit session controls; stale/unknown handling, no duplicate event paths, latency instrumentation and failure/recovery behavior. Prove a real-game end-to-end vertical slice first, then extend by observed domain.
- Gate: actual game running, repeated representative live sessions, continuous qualified observations and dashboard updates, timely deduplicated live notifications, correct pause/stop/recovery and bounded resource use. Labeled samples/replay remain useful for regression, but cannot satisfy live acceptance. The interface stays responsive during capture/OCR failure and displays recovery actions.

### P09 — Rule engine and action integration boundary

- P09.01 Define declarative trigger/condition/recommendation policies shared by cooldown, health, threat and other verified live game signals. Evaluate continuously during authorized monitoring; produce contextual guidance, application-side actions and deduplicated notifications from fresh qualified evidence. Separate pure evaluation from any side effects; use event provenance and structured outcome logs.
- P09.02 Provide modes: Observe (default), Recommend and Simulate. Simulation executes only against synthetic state or an isolated test harness. Persist visible mode and show why a rule fired or was suppressed.
- P09.03 Design optional authorized execution adapter with explicit operator activation, stop control, bounded requests, cooldown, cancellation and audit history. Revalidate mode, permissions, freshness and relevant readiness at execution boundary; reject expired or conflicting requests. Never send inputs on startup, after focus loss, while paused, or after stop.
- P09.04 Before enabling any real action adapter, document applicable integration permissions and obtain explicit owner approval for the specific supported environment. If automatic execution is not permitted, retain recommendation and simulation only; do not bypass restrictions or implement stealth.
- P09.05 Add integration tests for mode isolation, manual override, action deduplication, failed execution, stop, unexpected state, concurrency and recovery.
- Gate: representative live game sessions demonstrate qualified rule evaluation, timely notifications and contextual recommendations; deterministic simulation separately exercises cooldown, health-threshold and threat-triggered scenarios. No real execution unless authorized adapter approval and integration tests are recorded. Observation and UI remain fully usable without an executor.

### P11 — Native Windows notifications and tray integration

Dependencies: P01 event contracts and P08.01 managed shell. Start alongside P08; complete before P10. Reference the predecessor's desktop notification and tray handling rather than its target-specific messages.

- P11.01 Implement a managed notification abstraction with Windows native toast delivery for the supported Windows 11 desktop packaging model; register stable AnalyzerII application identity, icon and activation behavior. Verify packaged and supported unpackaged launch paths, Windows notification settings and Do Not Disturb. Provide in-app event log fallback when OS delivery is disabled or fails.
- P11.02 Route typed session events to per-category policies: capture/window lifecycle, connection loss/restoration, relog required/recovered, cooldown readiness, health/threat thresholds, confirmed fishing catches and optional fishing milestones. Configurable on/off, priority, sound/silent, per-rule throttling and deduplication; default 15-second cooldown for repeated routine alerts, with distinct lifecycle transitions delivered independently. Default connection-loss notification audible and restoration silent, as in ClientAnalyzer.
- P11.03 Integrate system tray: one application instance, restore existing window, minimize to tray, pause/resume notifications independently of monitoring, stop session and exit cleanly. Provide a test notification and preferences in Settings. Notification activation may open relevant AnalyzerII view, never automatically trigger an external action.
- P11.04 Separate event recording from notification delivery; retain events and session totals when alerts are paused. No OS notifications or sounds during replay, smoke tests or sample sessions except explicitly requested test toast. Sanitize titles and bodies; no private chat or credential data.
- Gate: deterministic fake notification sink tests for routing, deduplication, cooldown, pause/resume, priority, lifecycle and replay suppression; Windows manual smoke for toast appearance, sound settings, activation, tray, duplicate instance, disabled notifications and shutdown. Record real OS test results separately.

### P12 — Internet cutoff detection and relog recovery

Dependencies: P01 events, P02 lifecycle and P11 notification abstraction. Connectivity core can be implemented independently after P00. Reference ClientAnalyzer desktop/Connection.cs, Recovery.cs, GameLogin.cs and ClientWatch.cs. Match the predecessor's connection-monitoring semantics while using independent local target configuration.

- P12.01 Implement C# ConnectionWatch with injectable probes and monotonic clock. Once per second asynchronously probe two configurable public endpoints (predecessor defaults 1.1.1.1 and 8.8.8.8), bounded 900 ms ICMP timeout per probe. Either successful public probe counts as reachable. Do not mark down until at least three consecutive failed rounds AND at least three elapsed seconds since first failure (e.g. t=0,1,2,3 failures transition at t=3). Emit one Lost and one Restored transition per outage; track first failure timestamp, last outage duration and outage count. Distinguish probe-blocked/unknown state where evidence is insufficient; offer optional supported alternative reachability checks.
- P12.02 Diagnose default gateway and optional locally configured satellite terminal (predecessor uses 192.168.100.1); do not assume every user has that hardware or assert an ISP cause from ICMP alone. Sample active uplink received bytes/sec using counter deltas, handle interface changes, and display latency, traffic, status and outage history. Traffic alone is not proof of internet access. Use nonoverlapping cancellable probes; stop on session exit; no external probes in replay/demo tests.
- P12.03 On confirmed loss, send a native audible Windows notification with available diagnostic evidence, mark session Interrupted, retain accumulated totals, invalidate stale gameplay observations and suspend action requests and dependent monitoring until recovery. On restored reachability send a silent notification and enter Stabilizing; require at least five seconds of stable connection (configurable) and recheck reachability before relog workflow.
- P12.04 Define recovery states: Online, Interrupted, Stabilizing, CheckingClient, RelogRequired, Rejoining, VerifyingSession, Resumed, NeedsAttention, Cancelled. Identify disconnected/login/selection/loading/active-client states through locally calibrated visible evidence; an arbitrary HUD number or vanished dialog is not sufficient. Distinguish internet recovery from actual client session recovery. If session is still demonstrably active, resume without relog. If disconnected, use the P34 launcher/character coordinator to request re-entry using an explicitly supported, authorized sign-in/rejoin integration where available; otherwise alert the operator to relog and automatically detect successful re-entry. Never store or enter passwords, bypass MFA, captcha or launcher restrictions, or copy predecessor target-specific launch/login identifiers. No automatic external input unless P09's authorization gate is satisfied.
- P12.05 Provide configurable recovery preference (off, notify/manual, authorized relog when available), one recovery operation per session generation, bounded retry/backoff, cancellation on new outage, pause/stop, window closure or user override, and clear manual fallback. Confirm active session and the designated character via fresh positive evidence before resuming; re-prime OCR/dedup baselines so pre-outage messages do not count twice. Preserve original session totals and separately account for downtime.
- P12.06 Dashboard: persistent connection indicator, latency, traffic rate, outage count/duration, recovery progress and reason, relog-required alert, last successful recovery and optional diagnostic details. Log each transition once with timestamps. Never label connectivity restored as relog completed.
- Gate: fake-clock tests mirror predecessor single lost ping, three failures spanning only two seconds, confirmed outage at three seconds, repeated failures, restoration and duration. Also test ICMP blocked, one endpoint healthy, gateway unavailable, interface change, loss during recovery, brief flapping, still-active client, relog required, ambiguous screen, failed/timeout rejoin, user cancellation, confirmed re-entry, preserved totals, no double-counted catch events and no duplicate notifications. Windows integration and authorized real relog tests must be separately recorded; if no permitted adapter exists, explicitly document manual relog fallback.

### P13 — Fishing helper and catch analytics

Extend the catch ledger with observed skill/lure state and cooking-material relationships (UC05), subject to visible evidence.

Dependencies: P03 OCR, P04 calibration and P01 events; integrate with P08 and P11. The helper is an observational activity module, not a fishing bot.

- P13.01 Define profile-driven regions for visible chat, loot/catch messages and optional activity/status indicators. Use configurable locale-aware message patterns and item aliases; accept only positive evidence of a completed catch, distinguish ordinary chat, casting, failed attempts, non-fishing loot and unrelated item messages.
- P13.02 Implement Rust catch recognizer on OCR lines with text normalization, confidence, explicit item name/quantity parsing, timestamps and provenance. Preserve exact quantities where available; if text is incomplete report unknown rather than inventing a quantity or treating an unsuccessful attempt as a catch. Optional corroboration by visible loot UI or inventory changes; inventory changes alone do not identify a caught fish.
- P13.03 Implement temporal deduplication: prime on initial visible history; count new occurrences (including genuinely identical successive catches) once, tolerate repeated frames, OCR corrections, scrollback and overlapping text, and re-prime on reconnect or layout changes. Produce fishing.catch events and optional activity/status events with confidence and source region.
- P13.04 Dashboard Fishing view: total confirmed catches, confirmed units by fish type, catch events/hour, units/hour, time since last confirmed catch, session/active time, recent catch ledger and rolling rate chart. Distinguish catch events from item quantity and mark estimates/unknown values; pause rate denominators during interruption according to documented metric definitions. Add configurable native notifications for catch, rare/selected fish, milestones or inactivity; routine catch toasts opt-in to avoid spam. No automatic casting, clicking or collection is required for this feature.
- P13.05 Calibration and fixtures: capture local user-authorized samples; maintain sanitized synthetic text/image fixtures for clean catches, quantities, multiple identical messages, repeated frames, OCR confusions, unrelated loot, missed/obscured text, locale variants, scrolling, restart/relog and interrupted sessions. Measure precision, recall and dedup accuracy separately; propose >=99% precision and >=95% recall on representative labeled readable fixtures, subject to measured results.
- Gate: exact expected catch ledger and quantities for deterministic fixture sequences; no duplicate counting on replay/reconnect; no false catch from ordinary conversation or unrelated loot; unknown quantity handled explicitly; dashboard statistics and notification policy verified; live accuracy reported from actual authorized observation, not synthetic data alone.

### P14 — Dynamic interface discovery and panel relocation

Dependencies: P02–P04; architecture and locator interfaces may be designed during P01/P21. References: ClientAnalyzer rust/clientcore/src/layout.rs, panel.rs, region.rs, pixels.rs and tests/PanelReplay.ps1.

- P14.01 Define a generic locator interface with candidate regions, structural signatures, confidence, search budget, last confirmed rectangle, layout generation and states Uncalibrated, Searching, Confirming, Locked, Lost and Ambiguous. Configure window anchors, scale variants, search masks and expected signatures per profile.
- P14.02 Adapt grid geometry and edge-contrast matching (including prefix-sum optimization where useful) for movable inventory panels; support multiple bag grids, varying rows/columns, padding and pitch. Validate panel identity before forwarding observations.
- P14.03 Adapt timestamped chat discovery, overlapping OCR search bands and repositioning to newest complete line. Support optional timestamps and profile-specific signatures; do not continually search a layout without sufficient evidence. Re-prime chat history after relocation.
- P14.04 Generalize statistical panel detection: header/column recognition, bounded edge and center search, independent compatible readings before lock, reacquire on repeated misses or resize. Extend to health portraits, action bars, cast bars, threat meters and status-effect panels with independently calibrated structural evidence.
- P14.05 Add DPI/UI-scale change detection, explicit recalibration, manual lock/override, visualization of candidates and confirmed bounds, and per-region search diagnostics. Use bounded work per poll and prioritize existing confirmed regions over expensive full-frame search.
- Gate: synthetic moved, resized, scaled, occluded, overlapping and visually similar panels; multiple grids; absent timestamps; ambiguous candidates; disappearance and reacquisition; exact rectangle and observation tests. Wrong-panel measurements never presented as valid; locator does not move or interact with the external application.

### P15 — Inventory, resources and consumable monitoring

Dependencies: P03/P04; P14 for dynamic layouts. References: ClientAnalyzer src/readers/, rust/clientcore/src/pixels.rs, rules.rs and desktop/Efficiency.cs.

- P15.01 Model multiple container grids with per-slot occupancy, capacity, free slots, item category and quantity quality; support hidden/closed containers and changing capacity. Keep occupied slots, item stacks and total units distinct.
- P15.02 Adapt color spread, frame contrast, icon signatures, stack-digit extraction and pixel difference primitives. Replace predecessor-specific colors, grid geometry and numerical thresholds with locally calibrated parameters. Use OCR for exact stack quantities when readable; color signatures are candidates, not definitive item identities.
- P15.03 Validate tooltips, overlays, partial occlusion, empty/occupied ambiguity, translucent backgrounds, resizing and stale data. Mark affected readings unknown; do not infer empty inventory from a closed panel.
- P15.04 Support configured food, potions, utility consumables, ammunition or other visible supplies, low-stock and full-container alerts, resource gauges (mana/energy or profile-defined resource), observed additions/depletions and supply usage rates. Distinguish supply count from observed consumption events.
- P15.05 Estimate fill rate and time to full from recent valid observations using bounded regression and uncertainty; reset on unloading, long gaps, layout changes and re-entry. Never convert slot changes into item quantities without evidence.
- P15.06 Add Inventory & Resources dashboard, bag breakdown, free/occupied slots, tracked supplies, resource trends, ETA and configurable Windows alerts. Share catch/loot ledger references rather than counting inventory changes twice.
- Gate: exact synthetic occupancy for supported calibrated grids; false-positive tests for tooltips and unrelated panels; variable capacity and stack counts; full/low-stock transitions; zero vs unknown; no duplicate loot events; estimator abstains when slope is untrustworthy.

### P16 — Experience, progression and goal tracking

Dependencies: P01, P03/P04 and P08. References: ClientAnalyzer desktop/Session.cs, Dashboard.xaml.cs, ThievingMetrics.cs and rust/clientcore/src/panel.rs.

- P16.01 Create generic progression metrics for observed experience gains, current/maximum progress, levels, professions, reputation, achievement counters and other profile-defined objectives; implement locale-aware grouping, abbreviations, duration and unit parsing.
- P16.02 Keep explicit event gains, measured cumulative panel deltas and optional user-configured estimates separate. Establish baselines on session start/re-entry, handle counter resets and rollover, reject implausible OCR jumps, and replace estimates with authoritative observations without double counting. Do not copy predecessor-specific conversion constants.
- P16.03 Implement whole-session rates and rolling 60-second rates over a configurable 15-minute chart, with a ten-second warm-up as initial reference defaults. Show insufficient evidence as unavailable and distinguish active-time and elapsed-time denominators.
- P16.04 Add session goals with positive finite targets, progress bars, remaining amount, ETA from a qualified recent rate, milestones, once-per-goal notification and clear measured/estimated labels. Do not present ETA when rate is zero or unsupported.
- P16.05 Dashboard Progression page, configurable metric selection, goal history, trend charts and local export; integrate with P19 historical comparisons.
- Gate: counter reset, missing values, exact zero, gain vs total, duplicate OCR lines, estimated-to-measured switch, bonuses, insufficient warm-up, changing goals, outage/resume and known fixture rates/ETA.

### P17 — Loot, currency and combat analytics

Dependencies: P03/P04, P01 events and P08; reuse P13 line deduplication and P15 observations. References: ClientAnalyzer desktop/Session.cs, rust/clientcore/src/chat.rs, rules.rs, text.rs and template.rs.

- P17.01 Generalize timestamp parsing, wrapped line joining, clipped-line filtering, normalization, count-sensitive deduplication and bounded history. Support timestamp rollover, scrollback, OCR variants, identical consecutive events and reconnect baseline. Extend event identity with session/source/sequence; preserve source provenance and uncertainty.
- P17.02 Build declarative event classifiers for named loot, item quantities, currency gained/spent where explicitly visible, completed activities, kills, deaths, and combat events such as damage dealt/received, healing, critical hits and encounter markers. Generic aggregators are reusable; target-specific event grammars and combat semantics must be newly calibrated and verified.
- P17.03 Separate named drops, observed inventory changes, item units, drop events, net observed currency changes and market value. Do not infer price, profit, kill attribution or damage/healing from unrelated indicators. Handle explicit units, signed amounts and overflow.
- P17.04 Maintain encounter boundaries from positive observable evidence; report duration, confirmed damage/healing totals, DPS/HPS, kills/hour, deaths, drops/kill and resource use when denominator and coverage are adequate. Indicate partial observation rather than claiming complete combat logs. Preserve interrupted encounters as interrupted.
- P17.05 Provide Loot & Currency and Combat Analytics dashboard views, searchable/filterable ledger, item quantities, rare/selected item alerts, rolling throughput and encounter comparisons; provide opt-in derived export without raw private messages.
- Gate: synthetic fixtures for valid and invalid messages, identical events, wrapped lines, timestamp rollover, large numbers, unrelated chat, stale frame, counter reset, partial encounter, zero denominator and multi-source deduplication. Reconcile expected ledger/totals exactly.

### P18 — AFK, capture health and stalled activity monitoring

Dependencies: P02, P01, P11/P12; pure timing and diagnostics may start during P01/P03. References: ClientAnalyzer desktop/IdleWatch.cs, ClientWatch.cs, PickpocketWatch.cs and rust/clientcore/src/health.rs.

- P18.01 Implement opt-in estimated inactivity monitoring from supported Windows last-input timing and target-window context. Record no keystrokes, mouse content or input history; never generate keep-alive input. Treat system-wide input timing as a heuristic, not authoritative server inactivity.
- P18.02 Configurable idle limit and lead warning (reference defaults: selectable 5/10/15 minutes and 60-second lead; off by default until calibrated). Once per idle episode, reset on reliable activity, pause during replay, interruption, minimized/unknown target state, or recovery. Separate activity notification from any execution adapter.
- P18.03 Build per-region capture-health diagnostics: blank/uniform frames, repeated content fingerprints, missing regions, occlusion, capture failure, stale timestamps, OCR provider failure and layout loss. Predecessor 30 blank/120 repeated comparison counts are starting test parameters only; use elapsed-time-aware thresholds and distinguish legitimate static panels from frozen acquisition.
- P18.04 Track scene motion and last confirmed activity using sampled visual change, fresh frame metadata and recent connection evidence; distinguish inactivity, stalled activity, frozen capture, unresponsive client, network loss and uncertain state. Do not label ordinary static content as failure or use motion as proof of connectivity. Generate diagnostic recommendations only; any external recovery follows P12/P09 authorization.
- P18.05 Add dashboard health matrix per region/provider, freshness and last confirmed activity, status transitions, actionable in-app and Windows warnings, one alert per episode, and recovery evidence. Coordinate with P14 locators and avoid invalid downstream observations.
- Gate: fake-clock idle boundaries and reset, foreground/other-window activity, no keep-alive, static valid panel, blank and recovered frames, stale/repeated frame, provider failure, network loss, minimized window and ambiguous scene. Verify no real input or OS probes/notifications during synthetic replay.

### P19 — Efficiency analysis and historical statistics

Dependencies: P13/P15–P18 and P08; storage design may start during P01. References: ClientAnalyzer desktop/Efficiency.cs, EfficiencyView.cs, Efficiency.md and Session.cs.

- P19.01 Define active, elapsed, interrupted, idle, gathering and transit/overhead time as distinct intervals with explicit coverage. Integrate time-weighted counters, configurable rolling windows and rate estimators with shared P16 metric definitions.
- P19.02 Adapt inventory-cycle inference: baseline, first/last gain, peak occupancy, confirmed unloading/depletion and gap reset; require repeated valid readings and sufficient timed gains. An occupancy decrease suggests unloading, not confirmed banking/travel. Support activity-specific cycle definitions, observed catches, supply usage and optional operator labels.
- P19.03 Provide active vs effective throughput, downtime share, time-to-full, completed cycles, mean cycle duration and estimated overhead. Distinguish inferred cycles and excluded return travel. Provide configurable observational warnings and suggestions without changing external application state.
- P19.04 Implement opt-in versioned local session summaries under AnalyzerII's own application-data directory; use a structured history store (SQLite is an option if warranted by measured requirements) with atomic writes/transactions, schema migrations, retention, delete/export controls, corrupt-record handling and session/profile isolation. Do not retain screenshots, private chat or credentials by default; exclude demo/replay runs from live records.
- P19.05 Historical dashboard: per-profile session comparisons, daily/weekly summaries, personal records, charts, activity-specific throughput and filters; CSV/JSON derived-data export with schema, units and provenance. Distinguish incomparable metric versions and incomplete sessions.
- Gate: known efficiency fixture calculations, false unloading from consumption, long gap, missing samples, single gain, interruption and return-time exclusions; persistence disabled, corrupt/migrated records, retention/deletion, profile isolation, no sample contamination and export round trip.

### P20 — Buffs, debuffs and status-effect monitoring

Dependencies: P03/P04, P05/P14 and P11. References: reusable presence, timer, counter, percent, color signature and template primitives in ClientAnalyzer rust/clientcore/src/rules.rs, pixels.rs and template.rs. This is a new domain module, not an existing complete predecessor feature.

- P20.01 Model effect identity, associated entity, polarity/category, stack count, observed presence, remaining duration, confidence and freshness. Support configurable effect aliases and icon signatures using locally authorized assets.
- P20.02 Recognize calibrated status-effect panels and icons using template/color evidence, OCR duration and stack labels; track moving/reordering icons and distinguish visually similar effects. Absence of readable evidence is unknown, not expiration.
- P20.03 Implement observed application, refresh, expiration and stack-change events, estimated countdown with explicit provenance, threshold alerts and optional recommendations. Account for permanent/unknown duration, multiple instances and target changes.
- P20.04 Dashboard Status Effects view and compact Overview summaries; filtering by entity/category, remaining duration, stack counts and customizable warning thresholds; correlate with cooldown, health and combat timelines without inventing causal effects.
- Gate: applied/refreshed/expired effects, identical icon ambiguity, hidden and moved panels, stack changes, unreadable duration, permanent effects, target switch, occlusion and stale frames. No action request on ambiguous or expired observation; optional execution remains governed by P09.

### P21 — Reusable cross-application engine and predecessor integration audit

Cross-cutting phase: start P21.01/P21.02 after P00, before detailed P01–P04 implementation; complete remaining work alongside relevant phases and before P10. Do not delay reusable foundational work until the numerical end of the roadmap.

- P21.01 Maintain docs/CROSS_GAME_REUSE.md as a source-to-destination inventory with reference revision, reuse class (adapt, independently reimplement, exclude), licensing/provenance, dependency, target-specific assumptions, integration task and test plan. Inspect actual source and upstream provenance, including code previously ported from other projects. No root license was visible at the inspected predecessor revision; owner must confirm applicable rights and third-party terms before copying/distributing code or models. Independent implementation remains possible.
- P21.02 Define shared boundaries: C++ native capture/replay library; Rust image/OCR/locator/typed-rule/event core; C# session analytics, notification, connectivity, persistence and UI components. Keep target identifiers, recognition patterns, geometry and thresholds in profile adapters and local configuration. Establish versioned contracts, capability discovery and reusable synthetic fixtures.
- P21.03 Adapt generic rule family inventory, overflow, item count, stack, frame/idle change, presence, activity, OCR matching, loot, counter, supply, item drop, timer, gauge, percent and total. Audit actual semantics against predecessor rules.rs/profile.rs; retain type-safe values, configurable hold/cooldown/hysteresis, bounded regex processing, missing-value handling, per-rule state, declarative template rendering and profile validation. Rules emit observations and alerts/recommendations; separate side effects as P09 specifies.
- P21.04 Reuse or independently reproduce OCR parsing helpers, image primitives, count-based chat dedup, panel search, region-health checks, bounded event transport, worker cancellation/session generation, diagnostics CLI and benchmark/fixture techniques. Avoid wholesale imports of target-specific code, assets, launch/login constants or unrelated interaction routines.
- P21.05 Establish modular CMake targets, Cargo crates/modules and .NET class libraries with explicit dependency direction and ownership. Prefer reusable libraries within AnalyzerII first; a standalone shared repository/package or migration of ClientAnalyzer requires separate owner approval. Do not modify the predecessor repository in this task.
- P21.06 Build at least two distinct synthetic profiles with different layouts and activity vocabularies sharing the same core; run identical ABI, rule, replay, diagnostics and UI contract tests. Audit dependencies and version compatibility (keep .NET 11 baseline unless approved change), model licensing, documentation, release packaging and portability.
- Gate: source audit recorded; no target-specific constants in shared layers; two independently configured synthetic profiles operate without source changes; shared modules have deterministic regression coverage, versioned interfaces and explicit reuse provenance; no unauthorized source/model redistribution or changes to the predecessor repository.

### P22 — Character, account-wide challenges and horizontal progression

Dependencies: P04/P16/P19; shared domain models may start after P01.

- P22.01 Model local pseudonymous character identity, class/specification, level, ruleset, faction and profile version. Support compound display names and optional hidden components; use stable local IDs, never assume a visible name uniquely identifies an account.
- P22.02 Add account-wide challenge and perk tracking across exploration, professions, adventures, competitive activities and instances. Distinguish shared earned points, per-character allocated points, unspent points and character-specific caps; limits are build-versioned configuration rather than constants. Track visible challenge completion and reward categories, including cosmetic rewards.
- P22.03 Provide an offline perk/talent planning worksheet with manually entered or permitted imported data, alternative builds, prerequisites and point-budget validation. No modification of external character state, hidden talents or inaccessible data.
- P22.04 Add character/account overview, per-character goals, challenge checklist and comparison across alternate characters; prevent cross-character duplication of shared unlocks.
- Gate: multi-character fixtures, shared/per-character separation, hidden name components, changed cap, point-budget/prerequisite validation, incomplete and reset challenges, and no fabricated account data.

### P23 — Competitive match, honor and seasonal analytics

Use separate reward and rank point identities, season and ruleset scope; UC20 includes user-selected bracket/eligibility and personal match review, not opponent tracking.

Dependencies: P04/P16/P17/P19.

- P23.01 Recognize user-visible match scoreboards and personal progression panels; distinguish honor-like rewards, rank points, ranks, reputation, seasonal objectives and holiday bonuses. Store their independent units, reset semantics and versioned reward rules.
- P23.02 Model match lifecycle (queued, entered, active, ended, interrupted, unknown), visible objective scores, capture-point/flag events and outcomes. Support team formats and different score limits as profile parameters, including mixed control-point and flag modes. Do not infer hidden enemy positions or private opponent information.
- P23.03 Provide post-match review: personal performance, outcome, duration, observed objective contributions, progression gains, rank progress, rate estimates and seasonal checklist. Match history remains opt-in and pseudonymized; prefer aggregates over names of other participants.
- P23.04 Include configurable manual reminders for weekly tasks and event periods based on verified local schedules; distinguish a forecast from actual earned progression. Do not automate queue entry, movement, target selection or competitive play.
- Gate: scoreboards with changed columns, ties, abandoned matches, incomplete objective evidence, personal vs team metrics, distinct currency balances, seasonal transitions, reward multiplier uncertainty and no duplicated match rewards.

### P24 — Professions, gathering and crafting laboratory

UC06/UC07/UC30 cover observed gathering yield, recipe bills of materials, skill milestones and trade-currency acquisition; integrate supply contracts through P38.

Dependencies: P13/P15–P17/P19.

- P24.01 Generalize fishing event recognition into profile-defined gathering, processing and crafting observations (resource nodes, harvesting, skinning, cooking, first aid and other production skills where visible). Separate completed actions, produced units, failed attempts, skill increases and material consumption.
- P24.02 Read visible profession panels and recipe lists when explicitly selected; model recipe output quantity, reagent requirements, skill level, skill-up evidence, known/unknown recipes and optional crafting queue estimates. Support changed recipe catalogs and versioned skill rules.
- P24.03 Add offline material bill-of-quantities and recipe planning with manual quantities or authorized imported catalog, cost assumptions and inventory reconciliation. Detect insufficient materials and explain estimates; no unattended gathering, crafting or purchasing.
- P24.04 Provide profession dashboard: skill gains/hour, yield, observed material cost, output, resource usage and time/cost scenarios. Include manual goals and local notes for route/recipe experiments, not automatic navigation.
- Gate: duplicate crafting messages, multi-output recipes, failed attempts, partial inventory, missing reagent prices, recipe updates, zero vs unknown quantities, skill-up without production and replay ledger reconciliation.

### P25 — Campsite, rested-state and preparation research

UC14 maps profession contribution, visible rest and effect state to contextual preparation guidance.

Dependencies: P14/P15/P20/P24.

- P25.01 Recognize locally visible camp features, rest indicators, effect names and remaining durations where supported; model campsite membership only from positive visible evidence. Treat shared campsite features and buffs as distinct from personal spell effects.
- P25.02 Track observed readiness, rest duration, preparation resources, buff uptime and cooldown/availability for configured camp features. Represent mutually exclusive effects and unknown stacking semantics using versioned configuration; do not assume stacking or apply effect math without evidence.
- P25.03 Provide a preparation checklist for group activities, including manually selected consumables and camp contributions, rest state and visible buff coverage. Support synthetic experiments comparing preparation time and subsequent observed activity metrics without implying causality.
- Gate: overlapping buffs, missing rest indicator, moved camp UI, effect expiry, mutually exclusive effects, contributor identity unknown, cooldown unknown and interrupted session. No placement or use of camp features by the application.

### P26 — Quest, exploration and instance progression

UC12/UC13 prioritize live journal reconciliation and instance access/lockout checklists; travel/service-stop workflows reuse P36.

Dependencies: P04/P14/P16/P19/P22.

- P26.01 Parse visible quest journal, objective counts, completion/turn-in markers, area labels and optional tracked-objective UI. Support multiple quests with similar names, partially visible lists and multi-stage objectives. Manual confirmation when OCR identity is ambiguous.
- P26.02 Maintain offline quest/challenge checklist, zone completion observations, manual waypoint/route notes and optional user-provided or permitted reference catalog. No reading hidden coordinates, pathfinding for automated navigation or inferred unseen objectives.
- P26.03 Model dungeon/raid access requirements, attunement or prerequisites, completion, difficulty, group size, lockout and reset metadata when visible or manually supplied. Version schedule data and distinguish planned releases from available content. Provide preparation and reset reminders from verified local inputs.
- P26.04 Add Adventure and Instances view with completed objectives, remaining requirements, session notes, encounter review links and leveling-route comparisons from observed elapsed time and gains.
- Gate: journal reorder, identical titles, progress rollback, hidden objectives, partial completion, changing access rules, timezone/reset boundaries, unavailable future content and offline route note import/export.

### P27 — Combat mechanics and group learning laboratory

UC04/UC21 include companion care, learned ranks and observed resource/cast-efficiency review; keep current state separate from references.

Dependencies: P05–P07/P17/P20; advanced analysis may proceed offline using synthetic fixtures.

- P27.01 Read visible built-in cooldown manager, cast/channel bars, swing indicators, damage/healing meters and role/resource panels when enabled. Adapt recognition to classic-style and enhanced interface arrangements; do not assume that optional panels are enabled.
- P27.02 Build retrospective combat timeline with observed cast starts/completions, interruptions, cooldown uptime, resource changes, damage/healing, status effects, threat transitions and encounter phase markers where evidence supports them. Distinguish event timestamps from OCR observation times and missed events from actual inactivity.
- P27.03 Analyze completed encounters for downtime, ability usage, resource efficiency, avoidable gaps only when evidence permits, group readiness, buff coverage and threat/health trends. Compare attempts and explain uncertainty; no automatic rotations, targeting or real-time competitive decision engine added by this phase.
- P27.04 Add pet/companion observation for visible health, resource, happiness/status, ability readiness and ownership association where available; support multiple entities and unknown states without assuming one class model.
- P27.05 Provide an isolated simulated combat laboratory: manually driven synthetic combat timeline, configurable abilities, resources, cast/shared cooldowns, effects and threat, deterministic virtual clock, replay and counterfactual scenario comparison. No external-client commands from the simulator.
- Gate: cast/channel cancellation, overlapping effects, shared cooldown, meter resets, partial encounter, duplicate events, unavailable pet panel, role changes, class/spec changes and deterministic simulator replay. No observed metric reported as complete without coverage evidence.

### P28 — Equipment, economy and preparation planner

UC15–UC17 include contextual equipment comparison, repair/readiness and personal market transaction journal; use observed own transaction data only.

Dependencies: P15/P16/P17/P19/P24.

- P28.01 Read selected visible equipment slots, item tooltips, durability, item requirements and stats where available; separate equipment identity from appearance/cosmetic changes. Support manually recorded gear sets and compare only explicitly known stats.
- P28.02 Track user-visible repair costs, durability changes, purchased/sold amounts and personal auction or trade summaries where explicitly observed or manually provided. Distinguish observed transaction, listed price, fee estimate and realized net result; no automated bids, listings, purchases or market manipulation.
- P28.03 Add offline budget, material cost and equipment comparison worksheet with configurable assumptions, provenance, uncertainty and scenario analysis. No price scraping of restricted sources or recommendation that assumes unverified market values.
- P28.04 Provide maintenance/preparation reminders, durability and supply checklist, manually selected equipment goals and historical cost summaries.
- Gate: cosmetic vs actual gear, missing tooltip fields, broken/unknown durability, currency conversion, fees, incomplete transactions, stale prices, quantity overflow and independent manual/scenario inputs.

### P29 — Interface variants, accessibility and ruleset-aware compatibility

UC26 requires current-build patch/reference review and live profile drift validation. Other editions are not compatibility targets.

Dependencies: P04/P08/P14/P18/P21; start compatibility fixtures early.

- P29.01 Provide profile variants for classic-style and enhanced UI, separated or combined inventory, centered or edge panels, optional quest/advanced combat displays, visual model differences, DPI and UI scale, locale and color-vision settings. Detect candidate variant from positive evidence and require manual calibration on ambiguity.
- P29.02 Model normal, competitive, roleplay and high-consequence/permanent-loss rulesets as configurable capability profiles, with explicit support status (planned, observed, verified, unsupported). Never assume planned rulesets are live; require versioned evidence. High-consequence sessions receive conservative warnings, clear uncertainty and no automatic execution.
- P29.03 Support controller-oriented UI and keyboard-only AnalyzerII navigation, non-color status cues, scalable text, reduced motion, accessible notifications, and configurable high contrast. Observe supported UI without intercepting or remapping external input.
- P29.04 Build compatibility matrix by client build/profile, language, layout, optional panels, display mode and ruleset. Regression-test profile drift after updates; invalidate unsupported calibrations, retain prior version history and provide manual repair.
- Gate: at least two synthetic preset families, split/combined inventory, optional panel absence, controller-style labels, locale variations, inaccessible/high-consequence states, patch-induced layout drift and accessibility review.

### P30 — Educational research, reproducibility and documentation

Cross-cutting: start with P01 and P21. Dependencies for final gate: all supported features. See docs/PURPOSE_AND_SCOPE.md and docs/RESEARCH_APPLICATIONS.md.

- P30.01 Document experiment design: question, observable inputs, hypothesis, ground truth, confidence, metrics, limitations and reproducible commands. Provide beginner-friendly C++ capture, Rust OCR/rule and C# visualization examples from synthetic fixtures.
- P30.02 Provide offline experiment catalog: parsing reordered fields, invalid/zero measurements, deduplication, alternate layouts, image degradation, state transitions, rate estimation, synthetic combat, networking failure and dashboard visualization. Use deterministic virtual time and expected outputs.
- P30.03 Provide data provenance, benchmark methodology, fixture authoring and privacy guidance. Keep training/test separation, report precision/recall, coverage and latency with denominators; publish no private recordings or proprietary assets without permission.
- P30.04 Explain clearly which behavior is implemented, simulated, planned or authorized in each module and release. Educational purpose describes actual reproducible learning features, not an exemption from applicable rules or a claim that external actions are harmless. Keep target-neutral terminology for portability, not concealment of behavior. Review external integration permissions before enabling any.
- P30.05 Produce educational walkthroughs and repeatable demo sessions, with annotated metrics, failure cases and expected outputs. Offline labs must work without external accounts, target application, real actions or network probes.
- Gate: at least one reproducible experiment per core layer and domain group; documented expected outputs, tests and measured limitations; clear simulation labels; no unverified compliance, accuracy or implementation claims.

### P31 — MaxDPS: target-dummy rotation research and training

Dependencies: P01/P03/P04 event and recognition contracts; P05 cooldowns, P17 combat events, P20 effects, P27 combat timelines, P19 history and P08 GUI. Begin the independent metrics model and synthetic test fixtures early after P01. See [MaxDPS specification](MAXDPS.md).

- P31.01 Define a target-dummy trial protocol, explicit manual start/stop, optional observed combat boundaries, configurable warm-up and fixed measurement duration (initial presets 60, 120, 180 and 300 seconds), target count and scenario metadata. Record character/specification, build, equipment, buffs, consumables, resource baseline and ability catalog when available; flag mismatched conditions and interruptions.
- P31.02 Measure total damage and DPS from calibrated visible damage meters and/or permitted user-provided combat records. Prefer reconciled event totals when coverage permits; otherwise use qualified meter deltas. Distinguish total, personal and companion damage, cumulative versus interval readouts, measured versus estimated DPS, and observation time versus event time. No double-counting, fabricated events or inference from a static meter. Use damage in the measurement window divided by its elapsed seconds as primary metric, with active DPS clearly separate.
- P31.03 Reconstruct observed rotation timelines from cast/completion, damage, resource, effect and cooldown observations, separating opener from sustained sequence, failed/interrupted casts, shared cooldown, periodic damage, auto-attacks and companion events. Track known ability identity, cast count, damage share, usage intervals, idle gaps, effect uptime and uncertainty; do not infer a cast order from aggregate damage alone.
- P31.04 Implement offline comparison of manually performed candidate rotations and priority policies. A user can name a baseline, label alternatives and perform repeated controlled trials. Rank comparable trials by mean sustained DPS with median, variability, sample count and uncertainty; report percentage change only when baseline is positive and conditions are comparable. Exclude invalid/contaminated trials by documented rules, preserve raw trial metadata and report exclusions. Avoid selecting a rotation solely from a lucky critical-hit run.
- P31.05 Analyze completed trials for supported improvement opportunities such as documented downtime, delayed ability usage, resource starvation/capping, observed effect uptime and opener-versus-sustained differences. Present evidence-backed post-trial coaching and candidate sequences for the operator to test manually. Use P27 isolated simulation for controlled counterfactual searches or configurable priority-policy experiments; label simulated predictions separately from observed target-dummy results. Do not autonomously execute rotations or issue external commands from MaxDPS.
- P31.06 Develop dedicated MaxDPS dashboard: live DPS, damage total, elapsed/remaining trial time, personal/companion breakdown, observed ability timeline, per-ability contribution, baseline/candidate comparison, trial quality, historical best and reproducibility notes. Show gaps for unavailable observations. Native trial-start/end and new validated personal-record notifications are optional; no OS notifications during synthetic replay.
- P31.07 Add local opt-in experiment history, versioned scenario and rotation descriptions, CSV/JSON derived-data export, deterministic replay and reproducibility report. No private chat or proprietary assets in tracked fixtures; use generic ability IDs and configurable local display labels.
- Gate: golden synthetic timelines with exact DPS, zero duration, no damage, periodic/companion damage, multiple targets, resets, duplicates, partial OCR, missing casts, clock skew and interruption; baseline vs candidate statistics and comparability tests; simulation/live separation; WPF sample/live/replay views and local history tests; document actual authorized target-dummy validation and limitations. No claim of maximum achievable DPS, optimal rotation or statistical improvement without sufficient comparative evidence.

### P32 — Unified OCR earnings and individual-drop rate dashboard

Dependencies: P01/P03/P04, P16 progression, P17 loot/currency, P19 history, P08 presentation. Start pure rate and reconciliation fixtures after P01; integrate with the first functional Overview dashboard. See [Earnings Dashboard](EARNINGS_DASHBOARD.md). This is a mandatory dashboard feature, not a separate duplicate OCR engine.

- P32.01 Recognize experience gains, gold/currency receipts and individual item-drop names and quantities through OCR of calibrated visible chat, loot notices, progression panels and currency readouts. Use local profile grammars, locale-aware numbers and denomination conversion. Preserve source, confidence and timestamps; distinguish item units from drop events, received gold from spending/net balance, and EXP gains from cumulative totals.
- P32.02 Reconcile the canonical P16/P17 event ledger across repeated frames, wrapped messages, identical legitimate occurrences, duplicate sources, baseline/reset, level rollover, reconnect, and partial recognition. Keep measured, estimated, stale and unknown separate. Do not equate observed item values with earned gold or infer missing quantities.
- P32.03 Implement synchronized whole-session and rolling rates: EXP/hour, gross gold received/hour, total drop events/hour, total known dropped units/hour and separately selectable per-item units/hour (with optional per-item events/hour). Use shared P19 time semantics and per-series coverage. Initial rolling window 60 seconds, minimum ten seconds valid observation warm-up, configurable 1/5/15-minute windows and 15-minute chart span. Provide active-time and elapsed-time modes, clearly labeled; a missing interval is a gap, not zero.
- P32.04 Make a prominent multicolored layered line chart on Overview and expanded Earnings & Drops view: EXP (blue), gold (gold/amber), aggregate drops (green), and stable distinct colors/line styles for selected individual items. Common time axis, explicitly labeled independent unit axes (EXP/h, gold/h, drops or units/h), optional normalized relative-to-baseline overlay and synchronized small-multiple fallback. Do not stack unlike units or imply equal magnitudes from different scales. Support legend toggles, item picker/search, pinned items, accessible patterns, tooltips with exact raw rates/totals and coverage, zoom/time range, and bounded series/sample count. Defaults show EXP, gold and aggregate drops plus user-selected named drops.
- P32.05 Provide live cards and sortable per-item ledger with total quantities, event counts, hourly rates and last observation; show gross/net currency separately where available. Persist opt-in derived time series and session summaries, support CSV/JSON export, historical comparison, replay and labeled synthetic demo data. Reuse shared event sources across fishing, professions, progression and loot views; no independent double counting.
- Gate: deterministic OCR/replay fixtures for all three metric families, exact denomination conversion, multiple quantities and identical drops, name ambiguity, zero vs missing, counter reset, reconnect, source overlap, rate window edges and time-mode transitions; synchronized chart axes, distinct series, item selection, accessible legend, unknown gaps, history round trip and resource bounds. Record actual Windows dashboard and OCR validation; no claim of live accuracy until measured.

### P33 — External reference database and contextual knowledge enrichment

Dependencies: P01/P03/P04/P08.08/P08.09, first observed entity stream (e.g. P17); integrate other domains as their evidence becomes available. Do not delay the first real lookup until every consumer is implemented. See [Reference Data](REFERENCE_DATA.md).

- P33.01 Design one provider-neutral, entity-typed interface with Wowhead as the primary edition-specific source. On a qualified live OCR observation of an item, NPC, spell, ability, quest, object or other supported entity, automatically enqueue a minimal lookup under operator opt-in. Verify supported/permitted access and edition coverage. No bulk crawl, unrelated prefetch, ID enumeration or mirroring; links/manual import for unsupported fields.
- P33.02 Resolve identity by edition, locale, entity kind, canonical ID, variant/rank and visible context. Distinguish identically named NPCs, items, spells, ranks and variants; keep ambiguous candidates unmerged and allow operator confirmation. Never overwrite the original observation or infer unseen entities from references.
- P33.03 Populate typed data sheets with sourced contextual fields: item quality/stats/requirements/acquisition/drop probabilities; NPC type, level range, documented zones, role, quests, vendors and known drops; spell/ability rank, documented costs, duration, cooldown, requirements and effects; quest/object/recipe/other supported entity metadata as available. Record source, edition, retrieval time, freshness, match confidence and unavailable fields. Reference values are not proof of current player state, actual cooldown, current NPC location or observed outcome.
- P33.04 Integrate a contextual live detail pane and Reference Library with the Overview, loot, inventory, combat, progression, quest and activity views. Display recent recognized entities, relevant source links, explanations, watchlists and opt-in alerts when qualified evidence supports them. Do not copy entire guides/comments or issue external actions from reference data.
- P33.05 Preserve the existing source-specific drop-probability methodology: distinguish quality from probability, matching eligible attempts from units, show uncertainty and assumptions, and keep reference vendor estimates separate from observed cash. See REFERENCE_DATA.md.
- P33.06 Nonblocking asynchronous cache-first service; per-entity typed keys, request coalescing, rate limits, bounded queue, cancellation, allowed TTL/retention, explicit stale/unavailable states and backoff. Send minimal public entity identifiers only; no screenshots, chat or player/session identifiers. No network in replay/demo tests. Offline observation remains usable without the provider.
- Gate: live OCR-to-reference-sheet demonstration from actual authorized gameplay for items and independently for NPC/spell/ability categories supported by the edition; additional types as visible and available. Validate canonical identity, ambiguity, source attribution, cache reuse, no repeated frame requests, provider failures, no double-counting, privacy, and drop-rate math. Document unsupported access or fields with link/manual fallback, never claim unrestricted API access. Mock tests do not replace real provider/edition validation.

### P33 extension — Prepopulated Game Database

Owner direction: prebuild versioned reference knowledge independently of live OCR and runtime requests. See [Game Database](GAME_DATABASE.md) and [seed packs](../game-data/README.md). Offline authoring is independent of P08 live acceptance.

- P33.07 Create versioned local reference schema and seed packs, provenance and an offline database builder/query with regression tests. First Hunter factual rank schedule and selected ability details; distinguish acquisition paths and unresolved patch compatibility.
- P33.08 Expand and verify class coverage (all ranks, talents, trainer offers/costs, companion families/training and mechanics), then other classes and ontology entity types, using permitted data exports and curated factual source research. Maintain pack diffs, source/build compatibility and conflicts; never assume a public page licenses bulk redistribution.
- P33.09 Integrate reference-pack-first lookup into P33/P35/P37, then runtime cache and permitted targeted requests. Compare documented requirements against observed state; only actual learned/owned/ready state is observed. No duplicate event store or external actions from reference facts.
- Gate: offline reference lookup without client/network; reproducible pack import, scope/identity/acquisition/build validation, source provenance and conflict handling; actual live trainer/level/learned-state reconciliation and P33 enrichment without repeated requests. Complete class coverage remains independently measurable.



### P34 — Battle.net launcher, character login and session entry

Dependencies: P01/P02/P04, P08 dashboard, P12 recovery, P22 character identity and P29 compatibility; design the independent state machine and mock launcher early after P01. Reference ClientAnalyzer desktop/GameLogin.cs, ClientWatch.cs, Recovery.cs and Dashboard.xaml.cs for its launch/selection/re-entry lifecycle, without importing predecessor launch identifiers. See [Login & Character Selection](LOGIN_AND_CHARACTER.md).

- P34.01 Implement a C# launcher/session coordinator and versioned local launch profiles: installed Battle.net desktop client, selected product/edition/channel, account-slot alias where needed, region, realm, character display name (including spaces/diacritics), stable local character ID and capture profile. Store no passwords, MFA codes or session tokens. Real product/edition/window identifiers remain in user-local configuration.
- P34.02 Provide Dashboard character management and a prominent Log in / Start session control: add/edit/remove profiles, select default character and realm, show selected versus verified active identity, launcher/client readiness and login progress. Selection changes while a session is active require explicit stop/switch confirmation; never silently combine characters' totals.
- P34.03 Detect the installed/running Battle.net desktop client using supported Windows process/install discovery and verified executable identity. Open or reuse the legitimate launcher, allow the user to authenticate in its own UI, select the configured edition/account/region and launch via the official client flow. Use supported launch integrations where available and user-confirmed UI steps otherwise. Wait for updates, installation, queues and authentication challenges; no password capture/entry, token extraction, MFA/captcha bypass, entitlement bypass or forced interaction with unrelated windows.
- P34.04 Recognize client screens via calibrated OCR/visible evidence: connecting, realm selection, character list, selected character, loading, active session and explicit failures. Match character and realm exactly using normalized identity plus corroboration when available; distinguish similar names, multiple realms/accounts, unknown or hidden text. Guide the operator to the selected character and entry; permitted explicit selection/entry integration may be used only after P09 authorization verification. Never select by stale list index or guess an ambiguous identity. Confirm positive active-session evidence and the intended character before attaching live analytics.
- P34.05 Integrate P12 recovery with the same state machine and immutable per-session selected character. On stable network restoration or confirmed client closure, re-evaluate existing launcher/client state, resume only if the intended character is verified, or re-enter through the supported login flow. Keep one operation per session generation, bounded retry/backoff, cancellation on stop/new outage/user override and clear manual assistance. Preserve session totals only for verified same-character continuation; a different character requires a new session.
- P34.06 Expose progress states, timeout/error descriptions and recovery controls on the dashboard and optional Windows notifications; keep auth screens out of recording/OCR logs, redact account details, and persist non-secret character profile preferences locally. Include a mock launcher and synthetic screen fixtures for independent testing; no actual launches, account interactions or network requests during replay/demo/tests by default.
- Gate: deterministic launcher/session state tests, already-running launcher/client, signed-out state, authentication interruption, missing edition, update/queue, realm ambiguity, similarly named characters, wrong-character entry, stale frames, timeout, cancellation, duplicate launch prevention, outage/re-entry, preserved same-character totals and separate new-character session. Verify actual installed launcher/edition flow on an authorized Windows test environment; document supported launch/selection methods and any manual steps rather than claiming unattended login where unavailable.

### P35 — Core learning curve, class knowledge and cross-character transfer

Use the ontology's account/character, class/ability/rank, companion and profession scope; consume trainer evidence from P37 and cross-character challenges from P22 (UC25).

This is a foundational architecture requirement, not a late optional feature. Start P35.01–P35.03 alongside P01/P04/P21 before implementing individual detectors; implement persistence alongside P19 and connect each new module as it becomes available. Final transfer validation depends on P05/P09/P16/P17/P20/P22/P27/P29/P31/P32/P33/P34. See [Learning Curve](LEARNING_CURVE.md).

- P35.01 Define versioned character snapshots, progression milestone events, observed ability and rank acquisition, training outcomes, equipment/talent changes, companion lifecycle, contextual rotation observations, user annotations and evidence provenance. Scope by edition/build, class, specialization, level/level band, known abilities, relevant ruleset and scenario. Keep character-specific state separate from reusable class knowledge. All relevant feature modules publish typed events through P01; do not build a parallel ingestion pipeline.
- P35.02 Implement an opt-in persistent local class knowledge store with schema migrations, deduplicated observations, source session identifiers, evidence quality, confidence, counts, outcome metrics and policy versions. Retain knowledge across sessions and application restarts independently of the current character's session totals. Support review, correction, export/import, reset, deletion, version rollback and re-derivation. No raw credentials, chat, input recordings or screenshots required; raw image retention remains separately opt-in.
- P35.03 Define deterministic learning from demonstrations: convert authorized visible observations and user-confirmed outcomes into candidate class-level milestones, ability availability and rank knowledge, rotation summaries and contextual progression playbooks. Distinguish observed, reference-derived, user-authored, inferred, simulated and validated knowledge. Do not equate repeated behavior with optimality. Use explainable rule induction and aggregation first, with optional offline statistical models only after measured benefit. Keep candidate knowledge separate from operator-approved reusable knowledge.
- P35.04 Integrate level-change recognition, a configurable class-specific trainer/skill progression schedule (including a suggested every-second-level review cadence, not a hardcoded rule), prerequisites, required resources/cost when known, learned ability/rank evidence, specialization/talent changes and completion confirmation. Automatically generate and update level-appropriate training checklists and reminders; use edition-matched P33 references or user confirmation for unobserved requirements. Unknown or changed availability must trigger review rather than silently apply a prior plan.
- P35.05 Integrate P31 MaxDPS/P27 rotation research into the class knowledge store: associate observed sequences and measured results with level, available abilities, specialization, equipment, resources and scenario. Preserve sample sizes, variance and trial comparability. Create candidate level-appropriate practice plans from comparable historical evidence and validate in the isolated simulator or manually performed trials. Do not transfer a max-level rotation to a low-level character or claim an untested rotation is optimal.
- P35.06 Implement a class-specific companion progression model for companion-using archetypes (including Hunter): observe acquisition/taming milestone, pet identity/type, prerequisite evidence, learned companion abilities, level, health, resource and visible status, and user-confirmed outcomes. Track a reusable checklist for initial acquisition and subsequent companion training; distinguish character-owned pet state from shared class knowledge. Do not assume a pet, acquisition quest, level unlock or training requirement is identical across rulesets or characters.
- P35.07 On creation or selection of another character of the same class, explicitly verify active identity via P34, load compatible approved knowledge, reconcile the new character's actual level, specialization, abilities, gear, resources, quests and companion state, and generate a fresh progression plan. Show transferred versus independently confirmed milestones, remaining requirements and incompatibilities. Never mark the new character's milestones completed solely because a previous character completed them. Automatically update the plan as fresh evidence arrives; preserve separate session and character totals.
- P35.08 Support automatic data collection, milestone detection, checklist generation, plan selection, recommendation scheduling and offline simulated execution as core features. Any real external-client action capability remains isolated behind P09's specific authorization gate, explicit operator activation, stop controls and current-state validation. No assumption that learned policies authorize unattended gameplay, automatic purchases/training, taming, targeting or rotations; unsupported live actions remain guidance or manual confirmation. Simulation must be disconnected from external controls. Keep learned knowledge portable without storing executable input sequences or relying on bypass techniques.
- P35.09 Dashboard Learning Curve view: class and level-band knowledge coverage, milestone timeline, known/unknown skill ranks, companion progression, compatible rotation experiment results, source characters, confidence and evidence counts, review/approve/reject controls, transferred plan, current character confirmation state and learning history. Include automatic knowledge update controls, pause/reset and opt-in local persistence; label synthetic evidence and keep it separate from live knowledge.
- P35.10 Validate transfer experimentally with at least two synthetic same-class characters progressing through different levels, plus another class, changed specialization/build and missing prerequisite cases. Compare a baseline non-transferred plan with the transferred plan using checklist completeness, valid recommendations, abstention, evidence coverage, manual correction burden and matched training performance. Hold out the second character's observations during initial knowledge construction; do not leak evaluation data. Require correction, rollback, migration, interruption/recovery, identity mismatch, duplicate events, incomplete observation, and mode isolation tests. Report real observed transfer results separately, never invent successful automation or learning gains.
- Gate: shared event and knowledge contracts available early; persistent class knowledge survives restart, transfers only compatible evidence to a new character, does not contaminate character-specific completion or totals, updates as new evidence arrives, and supports learning from progression, rotations and companions. Reproducible tests, UI validation and documented actual authorized integration limitations are mandatory before release.

### P36 — Travel, exploration and service-stop assistance

Dependencies: P08.08/P08.09, P16/P19/P26/P33, optional P15/P28. UC10–UC11.
- P36.01 Recognize visible map/zone context, coordinate text only when displayed, travel-node state and explicit travel transitions. Distinguish documented locations from observed visits and unlocked services.
- P36.02 Provide operator-requested itinerary notes, travel-node checklist, observed travel time/cost and service-stop preparation guidance using verified reference links. No automated navigation, hidden coordinates or route execution.
- P36.03 Reconcile manually completed travel and resupply stops with the activity ledger. Unknown gaps stay unknown.
- Gate: repeated actual travel/arrival and one service-stop scenario; verify node state, travel timing/cost and incorrect-identity/unknown behavior.

### P37 — Trainer, ability-rank, talent and proficiency assistance

Dependencies: P05/P16/P22/P27/P33/P35, verified character context. UC01–UC03.
- P37.01 Model class/level, learned ability/rank, trainer offer, skill/proficiency, talent tree and distinct point budget from visible panels and versioned references.
- P37.02 Show unlearned eligible candidate ranks, verified requirements, trainer locations/costs where known, unspent points and equipment proficiency gaps. Do not assume fixed unlock cadence, purchase skills, allocate points or equip items.
- P37.03 Reconcile manually learned skills/talents and observed skill gains; publish qualified evidence to P35 and clear fulfilled reminders.
- Gate: live level/trainer/spellbook or skill-panel transition, correct rank and currency identity, ambiguous or stale offers suppressed; separate published requirement from confirmed learned state.

### P38 — Reputation, supply contracts and trade-currency assistance

Dependencies: P15/P16/P17/P24/P28/P33. UC08/UC09/UC30.
- P38.01 Recognize visible reputation standings, supply contracts, required materials, turn-in status, trade currency and vendor recipe offers. Keep distinct reward types and character/account scope.
- P38.02 Provide material-deficit checklist, user-selected reputation goals and trade-currency recipe budget, sourcing requirements and expected rewards with provenance. Do not execute purchases or turn-ins.
- P38.03 Reconcile actual material consumption, currency/reputation changes and confirmed completion via shared ledger; no double counting or inference from a disappearing panel.
- Gate: real contract or vendor offer plus observed manual completion/purchase or explicitly unresolved state; validate distinct currency, requirements and scope.

### P39 — Collections, watchlists and seasonal agenda

Dependencies: P22/P26/P28/P33, P11/P19. UC18/UC19/UC29.
- P39.01 Read selected visible collection/appearance or unlock panels, reference eligibility and scope; distinguish possession, appearance and confirmed unlock.
- P39.02 Add goal-linked item watchlists and contextual relevance reminders; user selects goals. Never automatically dispose of, purchase or equip items.
- P39.03 Track dated published event periods and observed personal objectives; opt-in calendar reminders, explicit time zone and stale schedule handling.
- Gate: visible collection or objective status plus confirmed unlock/completion when available; distinguish eligibility, schedule and observed fact; no unsupported current-event claims.

### P40 — Interaction explanations, recovery diary and preparation briefing

Dependencies: P06/P09/P11/P12/P15/P20/P25/P26/P27/P28/P29/P33. UC22–UC24.
- P40.01 Recognize selected visible interaction errors and explicit state changes; map to sourced explanations and user-directed corrective checklists, no guesses about hidden mechanics.
- P40.02 Record observed death/recovery and personal costs in appropriate ruleset scope; present post-event review and documented ruleset cautions. Do not trigger unsafe or irreversible-loss experiments.
- P40.03 Compose existing qualified inventory, equipment, quest/access, preparation and effects facts into one user-selected activity briefing. Reuse shared policy/goal state rather than a second planner or event bus.
- Gate: benign live failed interaction and manual correction; safe recovery evidence and preparation sequence where applicable; no action from stale/unknown data, no claim of unobserved cause.

### P10 — Performance, reliability and release

P10 final acceptance depends on P00–P09 and P11–P40; phase IDs are stable. P36–P40 extend the existing sequence before final release rather than renumbering tasks. P21, P30, P35 and independent foundational tasks begin early according to their dependencies.

- P10.01 Instrument acquisition, preprocessing, inference, event transport and UI latency. Initial engineering targets on documented Windows x64 reference hardware: <=16 ms median full-frame capture at 4K when supported, <=250 ms p95 selected-region recognition on accelerated provider, <=500 ms p95 observation-to-dashboard latency at default cadence. Tune based on measured hardware and workload, not predecessor claims.
- P10.02 Bounded queues, latest-frame strategy, dropped-frame counters, backpressure, stale-value expiry, explicit resource cleanup, memory/CPU/GPU diagnostics and cancellation. Run 2-hour soak, restart/recovery and repeated start/stop tests.
- P10.03 CI configuration (Windows only): native, Rust, managed tests and WPF; integration/replay checks and Windows packaging smoke; OCR GPU benchmark optional, separately labeled. Run equivalent checks locally while hosted CI is unavailable due to billing; do not make a hosted green status a release gate under this exception.
- P10.04 Package x64 Windows release with versioned components, runtime dependencies, model manifest and license notices. Install/uninstall and portable distribution tests; keep user config separate from program files.
- P10.05 Publish release notes, user guide, supported layouts, known limitations, privacy details, troubleshooting, hashes and reproducible build instructions.
- Gate: all mandatory tests pass, including representative live gameplay acceptance for every applicable domain (LIVE_GAMEPLAY.md); no unresolved release-blocking defects; measured performance and known limitations recorded; clean-machine install/launch/stop verified; Windows notifications, connectivity/re-entry, fishing, dynamic layouts, inventory/resources, progression, loot/currency/combat, AFK/capture health, efficiency/history, status effects, shared-core tests and P22–P40 domain/educational acceptance gates pass (or an explicitly documented owner-approved scope exception for a feature unavailable in the designated edition).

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
| Continuous game observation and proactive feedback | P08.08/P08.09/P09/P11 | Repeated actual gameplay sessions, qualified end-to-end pipeline, measured latency and real notification delivery |

| Live dashboard | P08/P10 | Integrated replay, telemetry correctness, soak tests |
| Optional action execution | P09 | Authorization record and adapter tests, or documented unavailable status |
| Windows notifications and tray | P11 | Notification sink tests and real Windows toast/tray smoke |
| Internet cutoff and relog recovery | P12 | Fake-clock outage/recovery tests, authorized integration or documented manual relog fallback |
| Fishing helper | P13 | OCR fixture precision/recall, exact catch ledger, dedup and dashboard tests |
| Dynamic panel discovery | P14 | Moved/scaled/ambiguous layouts, locator lock/reacquisition fixtures |
| Inventory and supplies | P15 | Multi-grid occupancy, stack counts, occlusion, capacity and alerts |
| Progression and goals | P16 | Gain reconciliation, rates, ETA and milestone tests |
| Loot, currency and combat | P17 | Exact ledger, event classification, dedup and encounter fixtures |
| AFK and capture health | P18 | Fake-clock inactivity, blank/static/frozen/unknown frame tests |
| Efficiency and history | P19 | Cycle/time calculations, persistence isolation, migrations and export |
| Status effects | P20 | Icon, timer, stack, refresh/expiry and ambiguity fixtures |
| Reusable analysis core | P21 | Provenance audit, modular contracts, two synthetic profile parity tests |
| Account/character progression | P22 | Shared unlocks, distinct budgets, multi-character fixtures |
| Competitive analytics | P23 | Match lifecycle, score, distinct rewards and season fixtures |
| Professions | P24 | Recipe/material and gathering/crafting ledger tests |
| Campsite/preparation | P25 | Rest and effect evidence, preparation scenario fixtures |
| Quests and instances | P26 | Objective lifecycle, access and reset tests |
| Combat learning and companions | P27 | Retrospective timeline, pet fixtures and deterministic simulator |
| Equipment and economy | P28 | Tooltip, durability, budget and transaction reconciliation |
| Interface/ruleset compatibility | P29 | Variant, locale, accessibility and drift matrix |
| Educational research | P30 | Reproducible offline labs, ground truth and limitations |
| MaxDPS rotation training | P31 | Exact fixed-window DPS, rotation timeline, matched-trial comparisons, replay and UI tests |
| Unified earnings and individual drops | P32 | OCR ledger reconciliation, exact rolling rates, layered chart and selectable item series |
| Reference database enrichment | P33 | Live OCR-triggered item/NPC/spell/ability sheets, edition-safe identity, sourced fields, cache/privacy and permitted-access tests |
| Launcher and character login | P34 | Launcher state, realm/character verification, cancellation, same-character recovery and Windows integration tests |
| Class learning and transfer | P35 | Persistent knowledge, held-out same-class transfer, level/skill/companion evidence and mode isolation tests |
| Travel and service stops | P36 | Observed journey, visible travel-node state and manual resupply checklist |
| Trainer and proficiency | P37 | Live trainer/spellbook/skill evidence, rank and budget reconciliation |
| Reputation and supply contracts | P38 | Real contract/offer, distinct currency/reputation and observed turn-in |
| Collections and event agenda | P39 | Visible unlock/objective evidence, source-dated schedule and watchlist |
| Interaction/recovery and briefing | P40 | Benign failure/correction, safe recovery evidence and preparation checklist |

| Distribution | P10 | Package smoke and clean-machine verification |

## 6. Agent workflow and definition of done

1. Read AGENTS.md, this roadmap, docs/ARCHITECTURE.md, docs/DEVELOPMENT.md, docs/DEVELOPMENT_STATUS.md and docs/CROSS_GAME_REUSE.md, docs/PURPOSE_AND_SCOPE.md and docs/RESEARCH_APPLICATIONS.md and docs/MAXDPS.md and docs/EARNINGS_DASHBOARD.md and docs/REFERENCE_DATA.md and docs/LOGIN_AND_CHARACTER.md and docs/LEARNING_CURVE.md. Inspect current tree and git history; never assume a prior agent completed work.
2. Select the earliest unblocked task or an independent task with explicit dependencies. Record task ID, branch, expected files and acceptance test plan.
3. Inspect the corresponding predecessor layer if relevant; document reuse decisions and licenses. Implement the smallest cohesive vertical slice using production-quality code.
4. Add deterministic unit tests, negative paths, integration tests and fixtures as relevant. Run the exact commands and inspect actual exit status. Never weaken a test to obtain green CI.
5. Update development status with task ID, actual changes, commands and results, commit/PR links when known, remaining risks, next task and any skipped test reason. Mark DONE only with evidence.
6. Commit focused changes with a task ID in the message. Keep target identifiers out of tracked content. Do not force-push, overwrite unrelated changes or modify repository settings without approval.
7. For public release, verify all acceptance gates and distinguish planned, implemented, tested and authorized features.

Cross-cutting definition of done: correct behavior on supported input; explicit unknown/failure handling; tests for regression and edge cases; documented interfaces; no secret/private data committed; no claims without evidence; appropriate code review; successful applicable builds/tests or a BLOCKED status with a concrete reproduction.

## 7. Immediate queue — live-first

1. P08.08 / P02–P04: use GAME_ONTOLOGY.md and the UC catalog to attach to the actual authorized running game, perform a live UI/region inventory and record multiple distinct gameplay scenarios locally where consent permits. Calibrate enabled fields, verify identity/anchors and benchmark repeated live recognition. Do not treat synthetic windows as game validation.
2. P08.09 / P05–P07 / P09 / P11: implement one continuous capture → qualified observation → state/event → dashboard → live notification vertical slice using existing infrastructure. Start with a visible, verifiable numeric or state field, then extend to health/cooldown/threat and observed progression/loot. Reuse a persistent bounded OCR worker, invalidate stale evidence and demonstrate stop/recovery. Prioritize this over more offline-only UI work.
3. P33.07–P33.09 may proceed independently: build and expand vetted offline reference packs; integrate local-first lookup. P33.01–P33.04 / P17: connect the first real OCR-recognized item to an edition-specific Wowhead reference sheet; add NPC, spell/ability and other supported observed entity types incrementally. Verify permitted access; cache, coalesce, keep observed data independent and show link/manual fallback when unavailable.
4. P16/P17/P19/P32 and P35.01–P35.03: feed actual live events into the shared ledger, real-time rates and class learning evidence. Add live scenario-specific rules, notifications and contextual guidance; continue early P21 reuse and P30 reproducibility work.
5. P08.06/P08.07/P11/P12/P34: complete lifecycle, tray, safe shutdown, accessibility, supported session entry and interruption recovery in parallel with live validation; close outstanding P02/P03 gates and retain P10 as the final release gate. Advance other domain modules and P36–P40 by the UC catalog's prioritized live vertical slices, not isolated speculative infrastructure.

The numbered phases retain their dependency and acceptance contracts. P36–P40 are planned additions; select the smallest applicable slice from GAMEPLAY_USE_CASES.md after the shared live loop works. This live-first queue supersedes the earlier scaffold-first ordering. No completed task is reopened merely because the direction changed; live acceptance remains open where previously demonstrated only offline.
