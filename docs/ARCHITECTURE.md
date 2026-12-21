# Architecture

AnalyzerII uses the same broad separation of responsibilities as its predecessor, with independent implementation and target-neutral terminology.

| Layer | Language | Responsibility |
| --- | --- | --- |
| Native | C++23 | Capture abstractions, frame buffers, region geometry, offline replay, native diagnostics and performance instrumentation |
| Analysis core | Rust | Deterministic parsing, OCR adapter interfaces, pixel measurements, generic locators, profile validation, typed rule evaluation, activity detectors, capture-health checks and event deduplication |
| Presentation | C# / WPF | Session lifecycle, dashboard, charts, settings, accessible notifications, export |

## Single-edition semantic model

AnalyzerII supports one designated game edition only. Neutral domain terminology and reusable engineering components do not imply a multi-game product, a compatibility target for other editions, or a need for a universal game engine. Validate every game-specific semantic rule against the designated edition, current build, ruleset and actual visible evidence.

The versioned [game ontology](GAME_ONTOLOGY.md) specifies domain identities (definition vs instance, account vs character, rank/variant, ruleset), relationships, conceptual events and visible source channels. Implement only needed typed extensions to the existing observation and state contracts, with reference records separate from observed state. One ledger, one reference resolver, one goal/rule path; P36–P40 are domain workflows consuming those shared services. No generic ontology runtime or extra capture subsystem.

## Foundational learning architecture

P35 is cross-cutting: typed observations feed an opt-in local evidence store, from which Rust derives versioned candidate class knowledge and compatibility checks. C# manages approval, persistence, progression plans and transfer to verified new characters. Separate immutable source evidence, derived class knowledge and character-specific progress; P01/P04/P19/P21 must account for these boundaries from the outset. Plans and simulated policies do not grant execution permissions. See [Learning Curve](LEARNING_CURVE.md).

## Research and domain modules

Use the common observation/event contracts for character/account progression, competitive review, professions, camp preparation, quests/instances, combat/companions, MaxDPS trial metrics and rotation analysis, equipment/economy and interface/ruleset compatibility. Keep domain adapters independently testable, configuration versioned and unsupported observations explicit. The offline laboratory uses a virtual clock and synthetic or authorized replay inputs; it is isolated from live integrations and external commands. See [Purpose & Scope](PURPOSE_AND_SCOPE.md) and [Research Applications](RESEARCH_APPLICATIONS.md).

MaxDPS shares P17/P27 combat events and P19 session storage. C++ supplies captured frames and timestamps; Rust reconstructs observations and computes pure trial metrics; C# coordinates trials and comparison UX. See [MaxDPS specification](MAXDPS.md). No external-command path is part of this module.

P32 Earnings Dashboard consumes the shared P16/P17 event ledger and P19 time semantics; Rust recognizes and reconciles OCR events and calculates pure rate samples, while C# renders synchronized multi-unit chart series, filters and history. No parallel capture or event bus. See [Earnings Dashboard](EARNINGS_DASHBOARD.md).

P33 adds an asynchronous, provider-neutral reference enrichment service, with C# owning permitted network/cache operations and Rust owning pure identity/statistics. Reference records join observed events by edition-scoped typed entity identity, never mutate measured totals, and do not block capture/OCR. See [Reference Data](REFERENCE_DATA.md).

P34 adds a C# launcher and character-session coordinator shared with P12 recovery. C++ supplies window discovery/capture, Rust supplies calibrated state/identity recognition, and C# owns local profiles, lifecycle and dashboard controls. Verified active character gates character-attributed metrics, persistence, learning and same-character recovery; explicitly selected window/profile monitoring may operate without claiming character identity. No credentials in configuration or telemetry. See [Login & Character Selection](LOGIN_AND_CHARACTER.md).

## Data flow

Primary live path (planned integration): authorized running game → native WGC frame source → calibrated crop/anchor checks → bounded persistent OCR and pixel recognition → versioned observations → temporal game-context state/event ledger → real-time metrics and rules → dashboard, notifications, contextual reference sheets and player-facing guidance. Replay/synthetic inputs use the same analysis contracts through a separate clock and side-effect-disabled source.

The desktop starts idle in an offline workspace. Capture and OCR do not start automatically. Explicit WGC monitoring and manual numeric preview are now attached to the shell in P08.06, separately from the synthetic health replay and layout sample. Demo data is never a substitute for live observations. The live preview does not feed the general observation/event pipeline or derived metrics yet.

## Live-first integration architecture (P08.08/P08.09; planned)

Use existing native capture and Rust recognition, profiles and ABI, rather than a second capture engine or dashboard event bus. Replace per-request preview startup for continuous analysis with a bounded long-lived worker; preserve the manual preview as a calibration diagnostic. A single session coordinator owns cancellation, source identity, frame time, lifecycle and quality. Separate immutable observations, derived temporal state, reference enrichment and policy decisions. Schedule only necessary calibrated regions by measured cadence and state changes; bound queue size, drop obsolete frames, publish freshness/coverage and invalidate state at discontinuities. Do not hardcode unobserved game rules.

The reference provider consumes deduplicated entity-resolution events asynchronously and updates typed contextual sheets; no network dependency in acquisition. P09 evaluates qualified observations and produces recommendations/application-side actions, P11 routes notifications. External game control is not part of this default path and requires the separate authorization boundary.

Instrument capture-to-observation-to-feedback latency and live CPU/GPU/memory use. Prove the loop on the running game before expanding domain subsystems. See [Live Gameplay](LIVE_GAMEPLAY.md).

## Desktop shell (P08.01)

- App.OnStartup composes the shell with constructor-injected tool navigation, bundled replay validation and UI dispatch. The direct --calibrate entry remains separate. MainWindow binds commands rather than handling navigation clicks. ToolWindows owns WPF window construction and assigns the shell as owner.
- AnalyzerII.Core.Shell contains the observable base shared with calibration, the shell view model, explicit command invalidation and service contracts. Calibration retains WPF automatic command requery. ShellPreview supplies XAML designer data only; it performs no I/O.
- UI state and commands belong to the dispatcher thread. Check demos runs the three bounded synthetic files through their existing readers on a worker. No recording discovery, target access or model downloads. Counts are ticks, not durations or measured activity. Only complete results are published through IUiDispatcher; failed checks leave counts unknown and allow retry.
- One check at a time. Cancellation is cooperative between reads and decodes, not an interrupt of an in-progress native call. Cancellation before dispatcher publication discards the result. Closing the window cancels work, disables commands and ignores late callbacks without blocking shutdown. See tests/managed/ShellTests.cs for deterministic lifecycle tests.

## Interface principles

- Frames and regions follow the versioned [frame contract](FRAME_CONTRACT.md), shared by C++ and Rust.
- Observation and session events follow the versioned [event stream contract](EVENTS.md): NDJSON produced by Rust and consumed by C#.
- [Offline replay](REPLAY.md) produces contract-valid frames from synthetic BMP fixtures on a virtual clock, with no capture device or OCR model.
- C++ passes frames to the Rust analysis core through the versioned [C ABI](ABI.md) (static library, opaque handles, panic containment); Rust returns contract events.
- Live capture and replay share the [capture backend interface](CAPTURE.md); windows are measured in physical pixels under per-monitor DPI awareness.
- Prefer versioned, explicit records and stable identifiers. Use timestamps and units; distinguish measured values, estimates and unavailable observations.
- Native/Rust interoperability should use a narrowly scoped, versioned C ABI with documented buffer ownership, error codes, lifetime and threading guarantees. Introduce interop tests before enabling it.
- A managed process boundary using versioned NDJSON is an initial integration option. Keep diagnostics separate from machine-readable stdout.
- Keep observational analysis separate from recommendations, simulated action scheduling and any explicitly authorized execution adapter. Follow the mode and authorization gates in the Master Roadmap; no injection, private traffic interception, protected process-memory access or restriction bypass.
- Keep data local by default. Persist user data only with explicit opt-in; redact personal text in diagnostic reports.
- Offline fixtures are the reference for regression tests. Uncalibrated regions and unavailable observations must not generate confident alerts.

## Reusable cross-application boundaries

P21 defines reusable C++ capture/replay, Rust analysis and .NET session/infrastructure libraries inside AnalyzerII, with target-specific semantics isolated in declarative profiles and adapter modules. The [reuse inventory](CROSS_GAME_REUSE.md) records source candidates, constraints and acceptance dependencies. Shared repository extraction or predecessor modification requires separate owner approval.

## Delivery sequence

[Master Roadmap](MASTER_ROADMAP.md) is the only sequencing authority. Read the selected task catalog and current handoff; do not implement a whole architecture diagram as a prerequisite. Build one live vertical slice through the existing pipeline; extend the same components incrementally. A manually authorized window/profile may initially publish unattributed session readings; verified identity is mandatory before character-specific persistence, learning or same-character recovery. P21/P30/P35 evolve the minimum relevant shared contracts as part of each slice.

## Alert preferences (P08.05)

The managed shell owns optional ui.json v1 field alerts, keyed by AlertSettings category ID. Each entry requires enabled, sound and highPriority booleans and cooldownSeconds (integer 0-3600). Missing categories use defaults: 15 seconds, sound only for connection loss, high priority for connection loss and sign-in required, fishing milestones and XP bar rises off. Invalid documents use the existing diagnostic/default path.

WPF edits dispatcher-local drafts; Reset changes only the draft. Save validates every row before applying an immutable snapshot and atomically replacing the preferences file. A disk error leaves the change in memory and shows a warning. Preview illustrates a same-category repeat five seconds later using text only. Only a newly confirmed live XP bar rise routes to Windows (P11); other categories remain preview-only. Activity records the event first. Per-watch deduplication and cooldown use the confirming frame identity and capture time, including failed attempts. One outstanding request, no retries or backlog. Mute or watch cancellation cancels pending submission; an already submitted toast cannot be recalled. No replay or sample delivery.

The unpackaged WPF sink uses Windows.UI.Notifications. Explicit registration adds DisplayName under HKCU\Software\Classes\AppUserModelId\AnalyzerII.Desktop. Startup, preview, test and rule evaluation never create this key. XP notifications contain only fixed copy and two percentages; no selectors or profile text. Submission is not proof of display or sound. The OS controls notification settings and Do Not Disturb. This slice does not implement click activation, custom icon or packaged registration.

## Shell demo session (P08.06)

Start demo reads only the bundled synthetic health replay through the managed health v1 adapter on a worker. Rust evaluates the 30% threshold, 5 percentage point reset gap, two-sample confirmation and 1500 ms age limit. No recommendations, simulation, notification delivery or connection probes. The selected profile does not affect the demo. Independent replay tool windows retain their own controls.

The dispatcher owns session transitions. Playback starts at frame zero and advances one frame per 500 ms timer tick. Time is replay position, not wall time. Pause freezes the current frame. Completion retains the final values until Stop or restart. Stop and shutdown invalidate pending loads; failure clears results and permits retry. No automatic replay on startup.

Overview displays replay time, lowest available non-stale HP percentage with source, and cumulative low-health crossings. Unrelated metrics stay unknown. The synthetic layout sample cannot replace an active or completed replay.

## Derived replay export v1 (P08.06)

Pause or finish the bundled demo, then choose Export metrics in Overview. The dispatcher snapshots played frames only. The worker writes UTF-8 to a temporary sibling and moves it to a new .json or .csv file without overwriting existing files. Failure is reported in Overview. Export is explicit, never automatic.

JSON carries schemaVersion (1), provenance (synthetic-health-replay), complete (true only at the end), and rows. CSV repeats these three fields per row. frame is one-based; replayMs starts at zero. lowestHpBp is the lowest fresh percentage in basis points (10000 = 100%). Null or blank means unavailable unless belowOneBp is true, indicating a positive reading below 0.01%. Zero is a real zero. hpSource is hpRatio, displayed, barEstimate, approximate or absent. newCrossings and totalCrossings count low-health rule entries, not notifications. No frames of imagery, identifiers, paths, free text or absolute HP are included.

## Live desktop integration (P08.06; partial)

Reviewed source baseline: [39bed4d](https://github.com/simon-gros/AnalyzerII/commit/39bed4d24f6925184b81f98cf53aebae45716c86) (2026-12-14). Status below reflects that revision, not a release or independent execution of its tests.

- `AnalyzerII.Core.Shell.WindowStatus` and `AnalyzerII.Desktop.WindowMonitor` coordinate explicit PID selection through the native `analyzer-capture.exe monitor-v1` process. Status and timestamped crop requests use the documented bounded protocol in [Capture](CAPTURE.md#overview-live-window-status-p0806). Status-only operation does not deliver imagery to WPF; opt-in crops are bounded and revoked on hide, navigation, edits, resize or stop.
- `LiveOcr`, `NumericPreview` and `LiveReading` resolve local profile layers via the Rust ABI and run a single manually requested, anchor-guarded numeric field through the local Medium OCR service. Capture time governs freshness; stale or unqualified results remain unknown and late completions cannot restore revoked results. See [OCR](OCR.md#live-numeric-snapshot-p0806).
- The snapshot text is explicitly not a live metric. There is no continuous OCR/event dispatch, automatic reconnect, character verification, raw image export or external action path in this shell slice. General detector routing and session persistence remain open.
- `Overview` and `RateChartView` implement bounded chart presentation with distinct units and gaps. The current EXP, gold and aggregate drop lines are synthetic sample data; P32 requires exact shared ledger rates and individual item series. Health and threat histories use separate qualified offline replay evidence.
- P31, P34 and P35 remain architectural specifications; P33 has offline pack/builder tooling and curated data, but its managed local reader and live enrichment remain planned. Existing navigation, profile and observation contracts provide prerequisites but do not implement trials, reference requests, launcher coordination or persistent class knowledge. P35 evidence contracts and P21 boundaries remain early parallel work.

## Offline Game Database

P33.07–P33.09 add immutable versioned reference packs and a generated SQLite lookup projection, distinct from the existing P19 observations, runtime P33 cache and P35 learned evidence. See GAME_DATABASE.md. Resolve compatible pack data locally before network. The authoring builder is offline and separate from the planned C# runtime reader. No additional event stream; a reference requirement cannot prove learned state or trigger external inputs.

## Implementation economy

One logical owner for each state: native capture owns frames, Rust owns qualified observations and deterministic interpretation, managed session coordinator owns lifecycle and presentation, reference service owns definition lookup, and the canonical observation ledger owns measured events. Extend existing records and adapters only when needed. Use SQLite projection for curated references; do not build a second reference framework or a separate ledger per feature. Reference lookup is compatible pack → permitted cache → targeted provider lookup; no network dependency on capture. Use the existing UI, dispatcher, configuration and notification primitives. Do not introduce a new queue, scheduler, store or library without a concrete reason and tests.

## Prototype-to-live implementation audit

[Source Audit](SOURCE_AUDIT.md) maps current code to the required integration seams. Preserve the existing native backends, Rust recognizers, profiles, ABI/event contract and WPF views. Extend the session-scoped analysis authorization independently of preview visibility; reuse a persistent OCR worker and original frame identity; publish through the canonical sequencer. Do not feed complete offline replays into the live loop or add a second ledger. Read only the finding relevant to the selected roadmap task.

## Integrated monitoring workspace

[GUI Review](GUI_REVIEW.md) specifies maximized normal-window startup and the same-window Health, Threat and Cooldowns summary/detail design. All live panels are projections of one session state; navigation cannot open a live tool window, start a separate worker or stop separately authorized monitoring. Retain explicit offline replay and setup tools during migration. No unsolicited focus changes or modal monitoring alerts. Existing UI design and charts are reused; live wiring remains pending.

## Combat profiles

P27 Combat is a same-window activity workspace. Versioned grinding JSON selects reference context and P16 goal; P17 ledger tags measured segments and P32 derives rates. Use one managed reference reader, shared session and monitoring state, no independent capture/recognition/timer or external game command path. See [Combat Profiles](COMBAT_PROFILES.md).
