# Roadmap task catalog — Core runtime, recognition, feedback and lifecycle

**Requirements, not status or scheduling.** Read [Master Roadmap](MASTER_ROADMAP.md) for the sole active queue and dependency interpretation; [Development status](DEVELOPMENT_STATUS.md) for completion evidence. IDs and phase gates are preserved from the pre-consolidation roadmap. Read only the phase/subtask needed. A phase's dependency means the relevant capability for the selected slice, not all unrelated subtasks; final phase acceptance still requires its complete gate. Domain-specific specifications remain authoritative for field semantics.

### P00 — Stabilize baseline (historical initial task)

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

The shell foundation already exists. Extend it only as needed for a working live slice; do not wait until all detectors or all P08 subtasks are complete. P08.08/P08.09 and the shared P09/P11 path are the next delivery milestone.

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
