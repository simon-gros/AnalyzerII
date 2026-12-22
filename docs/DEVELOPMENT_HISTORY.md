# Development history — archived handoffs and decisions

Archived on 2026-12-14 from the pre-consolidation Development Status at commit [24d8f8b](https://github.com/simon-gros/AnalyzerII/commit/24d8f8b5df438fcb1f344be567dc7d98fb692b6b). Historical snapshots, priorities and next-task notes below are retained for evidence, not current instructions. Use [Development Status](DEVELOPMENT_STATUS.md) and [Master Roadmap](MASTER_ROADMAP.md) for current state/order. Append detailed future evidence here when the active handoff would become unwieldy.

## Archived original development status

As of 2026-12-14. This file is the durable agent handoff; update after every completed or blocked task.

## Public README refresh (2026-12-14)

Reworked the repository landing page for nontechnical readers. Added original SVG banner, workflow diagram and explicitly labeled fictional dashboard concept under docs/assets. Current prototype limitations, reference-pack counts, local verification and hosted billing exception remain visible; technical documentation links preserved. No source, configuration, roadmap or test changes; no new runtime verification.

## Verified baseline

- Repository initialized with C++23/CMake, Rust 2024/Cargo, C#/.NET 11 and a minimal WPF shell.
- Initial scaffold commit: 761e3a51da764d8d96a02e3d348dd5983b7e0b18.
- CI workflow registered. Initial run https://github.com/simon-gros/AnalyzerII/actions/runs/49201418550 reported all six jobs failed without recorded steps; job logs were unavailable. Owner subsequently identified billing as the cause and instructed agents to ignore billing-related failures. Hosted checks remain unexecuted/unverified; Hosted compilation remains unverified; local Windows builds and tests pass (see P00.02 log).
- The original scaffold description is superseded: P01 contracts/replay, P02 capture, P03 OCR/pixels, P04 profile calibration, P05–P07 offline detectors and P08 desktop slices are present. No external action executor is implemented; tracked default detectors remain disabled.
- Reviewed source baseline: [39bed4d](https://github.com/simon-gros/AnalyzerII/commit/39bed4d24f6925184b81f98cf53aebae45716c86) (2026-12-14). Status below reflects that revision, not a release or independent execution of its tests. This documentation audit reconciles the committed code and prior recorded Windows checks; no new Windows builds or tests were run during the audit.

| Phase | Status |
| --- | --- |
| P00.01 | WAIVED — hosted CI billing investigation, by owner instruction |
| P00.02 | DONE - local Windows build and tests (Windows-only project, owner decision 2026-12-14) |
| P00.03 | DONE - scripts/check.ps1 one-command checks, toolchain versions recorded |
| P00.04 | DONE - Release/Debug artifact layout and artifacts/check report convention; CI not yet switched to the script (hosted runs unavailable, billing) |
| P01.01 | DONE - frame descriptor, regions, bounds and ordering contract v1 (C++ and Rust, shared fixture) |
| P01.02 | DONE - NDJSON event stream contract v1 (Rust producer, C# consumer, shared fixtures) |
| P01.03 | DONE - offline replay: strict BMP decoder, versioned manifest, deterministic player, analyzer-replay tool |
| P01.04 | DONE - versioned C ABI (rust/analyzer-ffi, analyzer_core.h), C++ CoreSession, cross-language tests |
| P01 gate | DONE - identical replay input gives identical ordered events (golden file, C++ and C# checks); invalid frames rejected; replay needs no external application or OCR download |
| P02.01 | DONE - CaptureBackend interface, ReplayCaptureBackend, window discovery/selection, per-monitor DPI v2 |
| P02.02 | DONE - WGC backend, live tests and benchmark |
| P02.03 | DONE - explicit GDI and desktop fallback with visibility checks |
| P02.04 | DONE - capture lifecycle, cancellation and bounded recovery |
| P02.05 | DONE - analyzer-capture CLI and replay-compatible local output |
| P02 gate | PARTIAL - 1080p/1440p/4K at 175% and 30-minute soak passed; WGC first-resize race and shutdown stall fixed; 100/125/150% DPI and multi-monitor pending (single display here) |
| P03.01 | DONE - Rust contract, Windows baseline and optional PP-OCRv6 Medium adapter |
| P03.02 | DONE - per-region OCR, grouped client boxes and exact numeric normalization |
| P03.03 | DONE - offline model readiness, CPU recovery and Release device comparison |
| P03.04 | DONE - guarded pixel measurements, icon search and percentage cross-checks |
| P03.05 | Synthetic v1 complete; representative v1 measured on one local session (holdout 90/90, agent labels, unreviewed by owner decision); acceptance open: needs label consistency checks and same-resolution held-out overlay/displaced cases |
| P04.01 | DONE - profile v2 schema and Rust validation |
| P04.02 | DONE - attachment-relative placement, declared scaling modes, layered inheritance and digest-pinned local overrides (Rust) |
| P04.03 | DONE (recordings) - profile ABI, recording reader, draft model, WPF editor, out-of-process OCR value/confidence preview, saved-override auto-load; live capture source deferred to P08 session wiring |
| P04.04 | DONE - neutral tracked defaults (demo, demo-scaled, starter; all detectors disabled, enforced by test), user-local profiles via ProfileCatalog, editor New local profile |
| P04 gate | DONE (fixture scope) - see P04 gate review below; live capture source and on-client anchor guard measurement remain with P08/P03 |
| P05.01 | DONE - per-ability state and countdown model |
| P05.02 | DONE - core cross-frame icon and timer recognition; synthetic validation |
| P05.03 | Offline ability board complete; live session routing pending |
| P05.04 | DONE - isolated simulated scheduler and outcome records |
| P06.01 | DONE - identity-guarded health evidence in Rust |
| P06.02 | DONE - locale-aware units and health evidence reconciliation |
| P06.03 | DONE - offline health cards and persistent threshold alerts |
| P06.04 | DONE - opt-in recommendations and offline request simulation |
| P07.01 | DONE - guarded single-frame threat rows and independent metrics |
| P07.02 | DONE - configured role association, trends and threat warnings |
| P07.03 | DONE - offline party threat panel and contextual advice |
| P07.04 | DONE - defensive request validation in synthetic trials |
| P08.01 | DONE - WPF shell MVVM foundation and cancellable demo checks |
| P08.02 | DONE - dark/light palettes, contrast-tested; themed button, input, checkbox, combo box, list, slider and scrollbar templates; reference/BasedOn guard; persisted theme and reduced-motion preference |
| P08.03 | DONE (shell scope) - grouped sidebar for all 19 views with honest planned states, session bar, profile selector, disabled P34 character selector, remembered view/profile; live status waits for P08.06 session wiring |
| P08.04 | DONE (no-session and sample scope) - Overview cards for 14 metrics with provenance labels, always-visible data-source banner, opt-in deterministic sample mode (never persisted), P32 layered rate chart with independent axes, gaps, legend toggles and keyboard readout, activity timeline; live/replay data waits for P08.06 and the metric phases |
| P08.05 | IN PROGRESS - event log, sortable ability tiles, rolling health chart, party threat history, alert configuration and masked offline capture preview done; fishing panels pending P13 |
| P08.06 | IN PROGRESS - offline health demo lifecycle, Overview integration, derived JSON/CSV export and WGC status with opt-in live region and numeric OCR snapshot done; tray, notifications and P34 integration open |
| P08.07 | TODO — UI acceptance |
| P08.08 | TODO — representative live game inventory and repeated session evidence |
| P08.09 | TODO — continuous live analysis, dashboard and proactive feedback vertical slice |
| P09 | TODO — live rule evaluation and separate authorization boundary |
| P11 | TODO — Windows notifications and tray |
| P12 | TODO — connectivity and relog recovery |
| P13 | TODO — fishing OCR and analytics |
| P14 | TODO — dynamic interface discovery |
| P15 | TODO — inventory, resources and supplies |
| P16 | TODO — experience, progression and goals |
| P17 | TODO — loot, currency and combat analytics |
| P18 | TODO — AFK and capture/activity health |
| P19 | TODO — efficiency and historical statistics |
| P20 | TODO — buffs, debuffs and status effects |
| P21 | TODO — cross-application engine/reuse audit (start early) |
| P22 | TODO — character/account-wide progression |
| P23 | TODO — competitive match and seasonal analytics |
| P24 | TODO — professions, gathering and crafting |
| P25 | TODO — camping/rest/preparation research |
| P26 | TODO — quest, exploration and instance progression |
| P27 | TODO — combat and companion learning laboratory |
| P28 | TODO — equipment and economy planning |
| P29 | TODO — interface/ruleset compatibility |
| P30 | TODO — educational research and reproducibility |
| P31 | TODO — MaxDPS target-dummy training and rotation comparison |
| P32 | PARTIAL (presentation foundation only) — P08.04 synthetic EXP/gold/aggregate-drop chart; measured ledger, exact rate engine, selectable per-item series and history TODO |
| P33 | PARTIAL — P33.07 reference seed/schema/offline builder added; P33.08 partial — High Order Skyborne starter-region pack added; P33.09 integration pending; live OCR-triggered enrichment TODO |
| P34 | TODO — disabled character selector in P08.03; launcher coordinator, identity verification and recovery absent |
| P35 | TODO — foundational evidence/knowledge contracts, persistence and transfer (start early); navigation/specification only |
| P36 | TODO — travel, exploration and service-stop assistance |
| P37 | TODO — trainer, rank, talent and proficiency assistance |
| P38 | TODO — reputation, supply contracts and trade-currency assistance |
| P39 | TODO — collections, watchlists and seasonal agenda |
| P40 | TODO — interaction explanations, recovery diary and activity briefing |

| P10 | TODO — release after all feature gates |

## Owner-directed change of aim (2026-12-14)

Live-first development is now the primary product and acceptance model. AnalyzerII must continuously observe an authorized running game, interpret visible state in its edition/build and activity context, update the dashboard and provide timely, useful feedback during play. Replay and synthetic fixtures are supporting regression and research tools, not substitutes for representative live validation. Reuse existing capture, OCR, profile, event, chart and rule components; avoid duplicate pipelines or speculative systems detached from observed game behavior.

Reviewed baseline: [878b237](https://github.com/simon-gros/AnalyzerII/commit/878b23733c1116255dbd9abfb0a253d9524a2601), a documentation commit over P08.06. The only documented representative real-game recording remains the P03.05 session; synthetic windows and fixture checks do not constitute additional gameplay validation. The manual numeric snapshot is not continuous live analysis. P08.08 and P08.09 are new TODO tasks for actual-game discovery and live feedback integration; P33 is expanded to entity-specific sheets. No code, capture or runtime tests were performed in this scope revision. See LIVE_GAMEPLAY.md.

## Single-edition ontology and use-case expansion (2026-12-14)

AnalyzerII supports one designated game edition only. Neutral domain terminology and reusable engineering components do not imply a multi-game product, a compatibility target for other editions, or a need for a universal game engine. Validate every game-specific semantic rule against the designated edition, current build, ruleset and actual visible evidence.

Reviewed publisher release/system guides, edition-specific reference database and guides, and December hotfix documentation. Added GAME_ONTOLOGY.md (source register, evidence levels, typed domain model, relations, events, channel map) and GAMEPLAY_USE_CASES.md (30 proposed workflows with evidence and acceptance). P36–P40 are planned additions; existing P13/P23–P29/P35 are refined. The baseline remains P08.06, one documented real-game recording. No new capture, game access, provider API verification, code or tests occurred during this research/documentation pass. Source descriptions are not live-confirmed mechanics. Immediate priority remains P08.08/P08.09 and the first qualified OCR-to-feedback/lookup slice.

## Prepopulated reference database (2026-12-14)

P33.07: added game-data/schema.sql, build_database.py, test_database.py and a versioned Hunter JSON pack containing 71 definitions, 277 rank/level records, 3 selected detailed spell records and 7 unresolved conflicts. Sources: Talents Forever CC BY 4.0 data compilation and selected Wowhead factual references, not a bulk Wowhead export. The source export was viewable via web but direct download in the review environment failed (DNS); the seed is a manually normalized partial snapshot. No live game or Windows checks run. Python/SQLite tests supplied; independent execution not yet recorded. Build applicability and full Hunter coverage are not established. P33.08/P33.09 remain TODO; the live OCR pipeline is unchanged.

## Starter-region data expansion (2026-12-14)

P33.08: 220 definitions (93 quests, 85 NPCs/quest targets, 20 areas, 4 zones, 4 racial abilities, 3 travel nodes, 9 items, one race and one faction), 269 relations and 36 source records; 21 quests have confirmed Wowhead IDs. Added skyborne-alliance-zephras-2026-12-14-v1, source-specific quest details and distinct Hunter taming chain IDs, Alliance racial mechanics, trainer/service records and travel handoff. Added offline entity query and regression coverage; existing Hunter pack unchanged. Static record/relationship validation performed before commit; Python/SQLite execution not performed because this review environment cannot retrieve the GitHub files into its local execution environment (DNS failure). No live game or Windows checks. Build compatibility remains unverified. See docs/SKYBORNE_STARTER_DATA.md.

## Requirements expansion

2026-12-14: owner decision - the owner will not review OCR labels and will not record at another resolution or UI scale; more recordings at the current client setup are available on request. P03 gate in docs/MASTER_ROADMAP.md updated: representative fixtures are single-resolution, resolution/UI-scale variation comes from the synthetic corpus, and unreviewed agent labels must pass automated consistency checks and be reported as unreviewed. Do not ask the owner for label review or other-resolution sessions again.

2026-12-14: roadmap extended with P11 Windows native notifications and tray integration, P12 predecessor-style internet cutoff monitoring and relog recovery, and P13 OCR fishing catch recognition and dashboard analytics. Documentation only; implementation and tests are pending. Existing task identifiers and immediate P00 priority retained.

2026-12-14: owner requested all cross-game reuse audit findings be incorporated. Added P14–P21, source mapping in docs/CROSS_GAME_REUSE.md, expanded dashboard and release acceptance. The audit is source-level only; implementation, licensing review and benchmarks remain pending. Existing IDs and hosted CI billing exception preserved.

2026-12-14: expanded the roadmap with P22–P30 following a review of public feature descriptions. Added purpose/scope and research applications documents in the predecessor's methodological spirit. These are planned capabilities and reproducibility requirements, not verified support or implemented functionality. Target remains unnamed; existing billing exception and P00.02 priority retained.

2026-12-14: added P31 MaxDPS and docs/MAXDPS.md, with fixed-window DPS, observed rotation timelines, matched repeated trials, post-trial analysis and offline simulation. Specification only; no implementation or live accuracy claimed. Existing roadmap priorities and billing exception remain unchanged.

2026-12-14: added P32 and docs/EARNINGS_DASHBOARD.md, consolidating existing progression, currency and loot requirements into a mandatory multicolored Overview chart, individual item rate series and historical analytics. Specification only; implementation and OCR validation pending. Billing exception preserved.

2026-12-14: added P33 and docs/REFERENCE_DATA.md, with Wowhead-first edition-specific references, permitted data integration, identity resolution, source-specific drop rates, rarity, contextual tips and offline caching. Public database and tooltip documentation verified; unrestricted structured API/access rights not verified. Implementation and permitted integration validation pending. Billing exception preserved.

2026-12-14: owner clarified P33 is targeted on-demand enrichment only, driven by OCR-observed item identities, not a bulk database collection project. Updated lookup triggers, cache/coalescing and acceptance tests; bulk dataset availability is not a development prerequisite. Actual item-level access and returned fields remain to be verified; no implementation claimed.

2026-12-14: added P34 and docs/LOGIN_AND_CHARACTER.md, specifying the launcher-to-designated-character workflow, dashboard character profiles, identity verification and P12 recovery integration. Documentation only; actual supported launcher and character entry capabilities remain unverified. Billing exception preserved.

2026-12-14: owner designated learning from leveling and reuse of class-specific knowledge for future characters as a core design requirement. Added P35 and docs/LEARNING_CURVE.md, early shared evidence/knowledge architecture, level/skill/rotation/companion progression, transfer validation and dashboard. Specification only; implementation and measured transfer results pending. Billing exception preserved.

2026-12-14: owner decision - AnalyzerII is built on Windows, for Windows; there will be no Linux build. Removed scripts/check.sh and the ubuntu-latest CI jobs (all CI jobs now run on windows-latest only, desktop build unconditional), Linux prerequisites and wording in README.md, docs/DEVELOPMENT.md and docs/MASTER_ROADMAP.md (P00.02, P10.03). P00.02-P00.04 are complete; earlier handoff entries that list Linux as NOT RUN are superseded.

## Next task

1. P08.08 / P02–P04: use GAME_ONTOLOGY.md and UC channel inventory to attach to the actual authorized running game, perform a live UI/region inventory and record multiple distinct gameplay scenarios locally where consent permits. Calibrate enabled fields, verify identity/anchors and benchmark repeated live recognition. Do not treat synthetic windows as game validation.
2. P08.09 / P05–P07 / P09 / P11: implement one continuous capture → qualified observation → state/event → dashboard → live notification vertical slice using existing infrastructure. Start with a visible, verifiable numeric or state field, then extend to health/cooldown/threat and observed progression/loot. Reuse a persistent bounded OCR worker, invalidate stale evidence and demonstrate stop/recovery. Prioritize this over more offline-only UI work.
3. P33.07–P33.09: expand curated reference packs and integrate local-first resolution in parallel; P33.01–P33.04 / P17: connect the first real OCR-recognized item to an edition-specific Wowhead reference sheet; add NPC, spell/ability and other supported observed entity types incrementally. Verify permitted access; cache, coalesce, keep observed data independent and show link/manual fallback when unavailable.
4. P16/P17/P19/P32 and P35.01–P35.03: feed actual live events into the shared ledger, real-time rates and class learning evidence. Add live scenario-specific rules, notifications and contextual guidance; continue early P21 reuse and P30 reproducibility work.
5. P08.06/P08.07/P11/P12/P34: complete lifecycle, tray, safe shutdown, accessibility, supported session entry and interruption recovery in parallel with live validation; close outstanding P02/P03 gates and retain P10 as the final release gate. Advance other domain modules and P36–P40 using GAMEPLAY_USE_CASES.md, not isolated speculative infrastructure.

Windows only; hosted billing exception remains. Live access must be available to perform representative validation; no claim of completion from replay-only work.

## P04 gate review (2026-12-14)

- Profiles validate: Rust `Profile::parse`/`resolve` with Draft-07 schema for editors; every tracked profile resolves (test `tracked_profiles_resolve_with_detectors_disabled`); merged result always revalidated.
- Errors identify exact fields: every error carries the merged field path and the source document (`profiles/...`, `local/...`, `local draft`), covered by Rust layer tests, FFI tests and managed profile/calibration/catalog checks.
- Scaling and anchors pass fixtures: tests/fixtures/profile_layout.tsv (25 hand-computed cases incl. anchors, all attach points, rounding, collapse, out-of-bounds, fixed refusal), reference identity for every mode, C# P/Invoke equal to the fixture, editor overlay matching the rounding rule on a real 3840x2036 frame.
- User changes never silently overwrite baselines: overrides pinned to baseline digest (stale refused on load/import), saves/exports refuse tracked folders, local profiles cannot reuse tracked ids (error), tracked files byte-identical after all catalog/draft operations (managed check), tracked detectors disabled by test.
- Not covered: live capture as an editor source (P08 session wiring); anchor colour guard measured on the real client (P03 guarded evaluation); hosted CI not run (billing).

## Handoff log

- 2026-12-14 / documentation reconciliation / main: reviewed recent commit history, source tree, desktop session/preview and chart models, and existing handoffs at 39bed4d. Updated README, master roadmap, architecture and relevant domain specifications; no code or workflow changes. Latest recorded local Release check: eight stages passed, including 27 OCR preview and 91 shell checks; synthetic numeric snapshot 12345, expiry and hide behavior verified by prior implementation handoff. No new runtime verification performed in this review. Latest hosted run [49349399100](https://github.com/simon-gros/AnalyzerII/actions/runs/49349399100) reported failure; under the existing owner billing exception hosted checks are treated as unavailable, not passed. P02/P03/P08 gates remain open. Next: P08.06/P11.03 tray lifecycle and parallel foundational work listed above.

- 2026-12-14 / P08.06 (live numeric snapshot) / main: manual profile-aware Medium preview for one enabled numeric field within the authorized WGC crop. See OCR.md. Next: tray lifecycle.
- scripts/check.ps1 Release passed all eight stages including 27 OCR preview checks and 91 shell checks. Isolated synthetic 640 x 360 window, test-only calibrated profile, 320 x 180 visible crop and local Medium service: WPF read 12345 correctly, expired to unknown and suppressed a second reading after hide. Not representative accuracy evidence. Hosted CI not run (billing).

- 2026-12-14 / P08.06 (live region preview) / main: WGC monitor supports opt-in physical pixel crops, hidden by default. See CAPTURE.md. Next: calibrated OCR preview.
- scripts/check.ps1 Release passed all eight stages including 87 shell checks (17 new). WPF against a second AnalyzerII window verified 320 x 180 display, hide, invalid bounds, edits, navigation, collapse, source resize, manual restart and Stop. Hosted CI not run (billing).

- 2026-12-14 / P08.06 (live window status) / main: explicit PID selection and WGC delivery status in Overview. No images delivered to WPF, disk recording, OCR, network or character status inference. Next: opt-in masked live preview.
- scripts/check.ps1 Release passed all eight stages including 70 shell checks (20 new) and native CLI invalid PID cases. WPF automation against a second synthetic AnalyzerII window verified WGC active, demo lockout, Stop, manual restart, window closure and capture helper exit on shell shutdown. Hosted CI not run (billing).

- 2026-12-14 / P08.06 (derived replay export) / main: Overview exports played frames only while paused or complete. See ARCHITECTURE.md for v1 JSON/CSV fields. Next: session source and connection status.
- scripts/check.ps1 Release passed all eight stages including 50 shell checks (16 new). WPF Save dialog verified paused JSON (2 frames), complete JSON and CSV (17 frames), and export disabled after Stop. Hosted CI not run (billing).

- 2026-12-14 / P08.06 (offline demo lifecycle) / main: Start demo runs the bundled health replay in Overview. Pause/resume, stop, completion, restart and cancellation are wired. No live capture, login, OS delivery or simulated actions. Next: local derived metric export.
- scripts/check.ps1 Release passed all eight stages including 34 shell checks (18 new). WPF smoke passed at normal and narrow (1340 x 1000 physical pixels) sizes: frame held while paused, resumed, final replay value, restart, stop and clean exit during playback. Hosted CI not run (billing).

- 2026-12-14 / P08.05 (offline capture preview) / main: Diagnostics opens a local recording on request, covers each frame by default and renders only explicitly selected pixels. See CAPTURE.md. Next: P08.06 session lifecycle.
- scripts/check.ps1 Release passed all eight stages including 29 preview checks. WPF automation with the synthetic basic replay verified masked/full display, invalid bounds, edits, frame stepping, hide, close and release on navigation. No live capture or private recordings used. Hosted CI not run (billing).

- 2026-12-14 / P08.05 (alert preferences) / main: Settings now edits 11 independent alert policies with silent repeat previews and explicit save. Windows delivery, session routing and deduplication remain P11. Next: capture preview with optional privacy masking.
- scripts/check.ps1 Release passed all eight stages including 64 preference checks (25 new). WPF automation with an isolated settings file verified invalid input, preview at the cooldown boundary, save, draft reset and restart. Hosted CI not run (billing).

- 2026-12-14 / P08.05 (party threat history) / main: Rust-qualified chartValue, bounded WPF role traces and original decimal readouts. See THREAT.md and ABI.md. Next: P08.05 alert configuration.
- scripts/check.ps1 Release passed all eight stages including 33 managed threat checks (13 new). Windows UI Automation verified reorder, retained legend selection, target switch, stale gap, recovery and restart on the synthetic demo. Hosted CI not run (billing).

- 2026-12-14 / P08.05 (ability sorting and HP history) / main: resumed the incomplete local panels after 66e83b5. AbilityView sorts by priority, name, state or time remaining without changing the replay board. HealthTrend shows up to six role/ID traces over the last 60 half-second frames. Gaps remain missing; tiny positive values read as <0.01 HP %. Shared RateChartView retains independent Overview axes and refreshes current gap summaries.
- scripts/check.ps1 Release: all eight steps passed including 12 ability sort and 21 health trend checks. Windows UI Automation verified alphabetical ordering with original priority ranks, legend retention through playback and current stale gap announcement. Synthetic replay only. Hosted CI not run (billing). Next: P08.05 threat role trends.

- 2026-12-14 / P08.01 / main: offline WPF shell with injected navigation, dispatcher and demo readers, observable state, cancellation and design preview. See ARCHITECTURE.md. Existing tools remain separate windows. Next P08.02.
- scripts/check.ps1 Release passed all eight stages including 16 new managed shell checks. Windows UI Automation verified unchecked initial state, synthetic validation and all four tool windows. Hosted CI not run (billing).

- 2026-12-14 / P07.04 / main: Rust DefensiveTrial joins the threat tracker and closed ability simulator. Self tank, current low threshold, fresh matching readiness and confirmation required. No live execution. See THREAT.md. Next P08.01.
- cargo test --locked --offline -p analyzer-core defensive_trials passed seven synthetic tests. scripts/check.ps1 Release passed all eight stages (126 Rust tests passed, one ignored). Hosted checks not run (billing).

- 2026-12-14 / P07.03 / main: Rust tracker-backed threat replay ABI and WPF party panel with contextual advice. See THREAT.md and ABI.md. No live execution. Next P07.04.
- scripts/check.ps1 Release passed all eight stages including 20 managed threat checks after correcting the demo stale timeout. Windows UI Automation verified stepping, trend, warning entry, hold, restart, missing meter, weak evidence, stale state and recovery. Synthetic only; hosted CI not run (billing).

- 2026-12-14 / P07.02 / main: Rust threat::tracking uses configured roster evidence, metric-specific trends and exact low-value or margin warnings. See docs/THREAT.md. No live input or recommendations. Next P07.03.
- scripts/check.ps1 Release passed all eight stages (119 Rust tests passed, one ignored, ten new synthetic tracker tests). Hosted checks not run (billing).

- 2026-12-14 / P07.01 / main: Rust threat meter v1, guarded slot and field extraction, exact alias matching, independent raw/percent/rank, shared OCR field reader. See docs/THREAT.md. Next P07.02.
- scripts/check.ps1 Release passed all eight stages (109 Rust tests passed, one ignored, nine new synthetic threat tests). Representative OCR accuracy not measured. Hosted checks not run (billing).

- 2026-12-14 / P06.04 / main: opt-in Heal/Control suggestions and next-tick synthetic rechecks in the health replay, no execution adapter. See HEALTH.md and ABI.md. Next P07.01.
- scripts/check.ps1 Release passed all eight stages including 37 managed health checks. Windows UI Automation verified queued, confirmed and suggestion-only states after fixing a label separator. Synthetic evidence only; hosted CI not run (billing).

- 2026-12-14 / P06.03 / main: Rust health::dashboard + analyzer_health_replay ABI, WPF offline health cards, HP/percent thresholds, persistence and hysteresis. See docs/HEALTH.md and docs/ABI.md. No live binding. Next P06.04.
- scripts/check.ps1 Release passed all eight steps including 18 new managed health checks. Windows UI Automation verified the synthetic demo, confirming/stale/alert states, pause, threshold change and restart. Hosted CI not run (billing).

- 2026-12-14 / P06.02 / main: Rust health::reconcile, HP suffix and locale grouping, checked pairwise comparisons and separate estimate sources. Eight new synthetic tests, 17 health tests total. See docs/HEALTH.md. Next P06.03.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (108 tests). Native/managed not rerun for Rust-only change. Hosted CI not run (billing).

- 2026-12-14 / P06.01 / main: Rust health::Layout::read, per-frame identity templates, pair/separate HP fields, abbreviated values, percent and masked fill counts. Nine synthetic tests with scripted OCR, not live recognition. See docs/HEALTH.md. Next P06.02.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (100 tests). Native/managed not rerun for Rust-only change. Hosted CI not run (billing).

- 2026-12-14 / P05.04 / main: Rust cooldown::simulation, bounded outcome history, per-cycle deduplication, priority revalidation and cancellation. Eleven synthetic tests. See docs/COOLDOWNS.md. No live execution, application wiring or external inputs. Next P06.01.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (91 tests). Native/managed not rerun for Rust-only change. Hosted CI not run (billing).

- 2026-12-14 / P05.03 / main: Rust presentation export and synthetic fixture, WPF Ability replay window, manual activity suppression, session-local priority and optional alert previews. No live routing or execution. See docs/COOLDOWNS.md. Next P05.04.
- scripts/check.ps1 Release passed all eight steps including 19 new managed ability checks. cargo run --offline --locked -p analyzer-core --example ability_demo verified fixture. Windows UI Automation verified demo, play, pause, recommendation changes, priority and restart. Sound playback not verified. Hosted CI not run (billing).

- 2026-12-14 / P05.02 / main: cooldown::recognition, guarded templates, timer deadline intersection and independent context. Eight synthetic tests with injected OCR; no real-client accuracy claim or live UI binding. See docs/COOLDOWNS.md. Next P05.03.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (80 tests). Native/managed not rerun for Rust-only change. Hosted CI not run (billing).

- 2026-12-14 / P05.01 / main: Rust cooldown::Tracker, observed vs estimated durations, confidence and freshness, six deterministic synthetic tests. See docs/COOLDOWNS.md. No live recognition, UI or scheduling. Next P05.02.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (72 tests). Native/managed not rerun for Rust-only change. Hosted CI not run (billing).

- 2026-12-14 / P04.04 + P04 gate / main: profiles/defaults/starter.json; Rust tracked-profile rule test (negative check: enabling a tracked detector fails it); desktop/AnalyzerII.Core/Profiles/ProfileCatalog.cs; tests/managed/ProfileCatalogTests.cs (15 checks: tracked ids, local-inside-tracked refused, starter disabled/live, bad/duplicate/unknown ids, local write location, inherited disabled detectors, tracked-id shadowing reported with local source, override separate, tracked tree byte-identical); smoke copies all tracked profiles; editor uses the catalog and adds New local profile (UIA-verified, test file removed). profiles/README.md and docs/CALIBRATION.md updated. Next: P05 smart cooldown tracking per roadmap order, or owner priority among P08.01 (MVVM architecture), P11 notifications, P12 connectivity; P03 representative acceptance still needs owner label review and a second session.

- 2026-12-14 / P04.03 slice 4 / main: analyzer_core::ocr::service (preview protocol v1, 4 tests with a fake provider), analyzer-ppocr bin analyzer-ocr-service (medium), AnalyzerII.Core/Ocr/OcrPreviewClient.cs (8 managed checks: crop bytes, bounds, parse reading/blank/error, id pairing), editor Preview OCR panel with scale and models folder, service stopped on close, saved override auto-load (stale reported, file unchanged). Verified: service on real crops (frame 20: 43.8, 25.9 / 11:51 / 1), C# client e2e frames 20 and 45 all matching labels, missing models gives a clear error with no process left, and a UI Automation GUI run of auto-loaded override, select region, Preview OCR showing '43.8, 25.9' conf 0.957 with no leftover service. Temporary override removed. Next: P04.04 neutral defaults and user-local profiles (local catalog layers that extend tracked profiles), then the P04 gate review; P08.01 MVVM architecture replaces Mvvm.cs.

- 2026-12-14 / P04.03 slice 3 / main: WPF calibration editor (desktop/AnalyzerII.Desktop/Calibration/*, Mvvm.cs minimal helpers until P08.01, App.xaml.cs `--calibrate` development entry, MainWindow button; desktop csproj copies analyzer_ffi.dll). Frame canvas in client pixels with zoom, overlay from the resolved layout, click-to-sample anchors, drag-to-select regions, add anchor/region, detector toggles, diagnostics, save/reset/import/export guarded against the tracked folder, unsaved-changes prompt. Verified: Release build (warnings as errors); launched on the local recording with demo-scaled and captured with analyzer-capture: frame 20 rendered, scale 509/270, meter overlay 158,121 604x181 (matches the rounding rule by hand). Pointer gestures not automated. Note: exec sessions terminate child GUI processes on completion; launch, capture and close in one command. Next: OCR value/confidence preview through the core (P04.03 remainder), then P04.04 neutral defaults and user-local layout for the recorded client.

- 2026-12-14 / P04.03 slice 2 / main: desktop/AnalyzerII.Core/Replay/Recording.cs (manifest v1 + documented BMP subset, on-demand decode, FNV-1a) and Profiles/CalibrationDraft.cs (digest-pinned local override draft: set/sample/select, adopt reference, enable detector, reset, export/import, atomic save refusing protected roots; preview re-resolved through the Rust ABI after every edit). docs/CALIBRATION.md. tests/managed/CalibrationTests.cs: 26 checks; negative check fails as expected. Managed/native digest parity on real 3840x2036 recording frames 1 and 60. Next: slice 3, WPF editor view (frame canvas with zoom, rectangle selection, anchor sampling, overlay of laid-out bounds, diagnostics list, save/reset/import/export), then OCR value/confidence preview via the core.

- 2026-12-14 / P04.03 slice 1 / main: `analyzer_profile_resolve` (rust/analyzer-ffi/src/profile.rs, lib.rs, analyzer_core.h) takes a JSON request (catalog, id, optional local override and target) and returns the merged profile, chain, base digest and laid-out client-pixel geometry. Profile/layout errors are returned as data, malformed requests as INVALID_ARGUMENT, with buffer negotiation as for events. analyzer-ffi now also builds a cdylib (analyzer_ffi.dll); profile types derive Serialize. Managed wrapper desktop/AnalyzerII.Core/Profiles/ProfileResolver.cs; tests/managed/ProfileTests.cs (15 checks through P/Invoke) copies the DLL from the native build. docs/ABI.md documents the contract. Negative check: a wrong expected region fails the smoke test. Next: slice 2, editor view model (recording frame source, rectangle/anchor editing, override save/reset/import/export), then the WPF view.

- 2026-12-14 / P03.05 representative v1 / main: rust/analyzer-ppocr/examples/representative.rs scores a local recording against local labels (whitespace-free text match, abstentions and negative-case false positives separate, per split/field/condition, p50/p95). The tool parses analyzer-capture BMP V4 and has a dev-only `--scale FIELD=N`. 180 draft labels (agent transcription, owner review pending) on the 60-frame recording, fixed split 1-30 dev / 31-60 holdout. Dev raw: clock 29/29, clean coordinates 27/27, overlay 1/2, level 0/29, displaced HUD false positives 2/3. Level scale 3 chosen on dev (sweep 1-4: 0, 4, 29, 0 of 29). Frozen holdout, run once: 90/90 exact, CER 0/450, p50/p95 40.4/44.9 ms. Details and limits in docs/OCR.md. Not the P03 gate: correlated frames, one resolution/UI scale/session, no holdout overlays or displaced cases, guard unmeasured. fmt and Clippy (all targets, medium, -D warnings) passed; example-only change, no library code changed. Next: owner label review, second session at another resolution/UI scale, guarded evaluation; P04.03 can start on this recording.

- 2026-12-14 / P02 soak + capture CLI / main: capture-acceptance --soak passed: 1800 s, 16218 verified updates, handles 375-383 and GDI 4 per minute, exit 0, backend released. Added `record --every-ms MS` (tools/capture_cli.cpp, CLI tests for invalid/missing intervals, record-only use and honoured spacing; docs/CAPTURE.md). .\scripts\check.ps1 passed all eight steps.
- First target recording (owner logged in, owner-authorized): WGC, 3840x2036 client at DPI 168, 60 frames at 3 s spacing, 1.75 GB, under %LOCALAPPDATA%\AnalyzerII\recordings; `analyzer-capture replay` reads all 60 to end_of_stream. A private scene index sits beside the frames (travel/idle HUD, quest dialogs, open panels, combat, loot windows). Not ground truth yet; no frames, crops or selectors committed. Next: label representative held-out OCR regions from these frames for P03 acceptance, then P04.03.

- 2026-12-14 / P04.02 / main: rust/analyzer-core/src/profile/layout.rs (Target, Layout, Profile::layout) and layers.rs (Document, resolve, Resolved, digest); profile.rs adds optional `scaling` (default fixed) and `attach` (default topLeft), Error::source, and rejects layered documents in Profile::parse. profiles/demo/scaled.json, profile-v2.schema.json and profiles/README.md updated; tests/fixtures/profile_layout.tsv has 25 hand-computed layout cases (1080p/1440p/4K, UI 125/200%, ultrawide and 4:3 fit, all attach kinds, half-up rounding, collapse, outside, fixed). Existing v2 files keep their meaning.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (58 tests; 49 analyzer-core). Negative check: altering one fixture expectation fails the layout test. Ajv Draft-07 (scratch install, removed): demo and scaling/attach variants accepted, bad enum values and `extends` rejected (6/6). Scaling is a declared model and is not verified against any real client; scaled anchors still need on-client verification. Hosted CI not run (billing).

- 2026-12-14 / P02.02 shutdown stall / main: committed the P04.01 work (5994433) and first-resize fix (cfdfb47) left uncommitted by the previous session. Reverified P04.01 Rust checks, 46 passed. Rust tests with analyzer-ppocr/medium need ORT_LIB_LOCATION, otherwise they fail at link with OrtGetApiBase unresolved (local ORT cache dir under %LOCALAPPDATA%\ort.pyke.io\dfbin).
- Stall: 4/50 serial wgc-tests launches hung >20 s after reset output. cdb on a hung process: main thread in GraphicsCaptureSession::Close -> ServerCaptureSessionCore::StopCapture, blocked in a synchronous ALPC/COM call from the backend destructor after DestroyWindow. Fix in src/native/wgc.cpp close_capture: session/pool Close on a worker thread; the caller waits with MsgWaitForMultipleObjectsEx(QS_SENDMESSAGE) and dispatches only sent messages, bounded at 2000 ms, then detaches and counts Stats::close_timeouts (new field). Temporary tracing showed exactly one sent message dispatched during the live-target close in every run; mechanism consistent with a sent-message deadlock but not fully proven (no unpumped worker control run). Tracing removed; test asserts close_timeouts == 0. docs/CAPTURE.md documents the semantics.
- After the fix: 100/100 wgc-tests launches exit 0 (p50/max 459/793 ms, 20 s bound), 100/100 session-tests exit 0, 0 close timeouts. .\scripts\check.ps1 passed all eight steps (11/11 native, 37+1 Rust, managed smoke, WPF build). Hosted CI not run (billing). Pre-existing: Clippy warns about unused analyzer-core dependency in analyzer-ppocr without the medium feature. Next: P02 soak rerun, then P04.02.

- 2026-12-14 / P04.01 / main: profiles/profile-v2.schema.json, disabled replay demo and analyzer-core Profile::parse. See profiles/README.md for units, bounds and semantics. No live routing. Ajv Draft-07 accepted demo and rejected six malformed variants.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (46 tests). Native/managed not rerun for Rust/profile change. Hosted CI not run (billing). Next P04.02.

- 2026-12-14 / P03.05 / main: cargo run --release --offline --locked -p analyzer-ppocr --features medium --example validate (180 synthetic samples). Clean 36/36, readable degraded 72/72; raw covered false positives 36/36 vs exploratory anchor replay 0/36. No general occlusion claim. See docs/OCR.md for CER, latency and limits. Original compare --holdout still 72/72 Medium.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --all-targets --features analyzer-ppocr/medium -- --include-ignored passed (40 tests). Native/managed not rerun for Rust-only change. Hosted CI not run (billing). Next P04.01.

- 2026-12-14 / P03.04 / main: analyzer-core pixels v1. See docs/OCR.md for color masks, bounded template matching, anchor limitations and same-frame percentage fusion. Six new synthetic tests, including overlay recovery and ambiguous readings. No live routing or representative accuracy claim.
- cargo fmt --all -- --check; cargo clippy --workspace --locked --offline --all-targets --features analyzer-ppocr/medium -- -D warnings; cargo test --workspace --offline --locked --features analyzer-ppocr/medium -- --include-ignored passed (39 tests). Native/managed not rerun for Rust-only change. Hosted CI not run (billing). Next P03.05.

- 2026-12-14 / P03.03 / main: analyzer-ppocr cache manifest, check-cache, bounded CPU recovery and explicit compare device modes. See docs/OCR.md. Release --holdout p50/p95 DirectML requested 41.919/44.159 ms vs CPU 57.867/59.200 ms; each matched 106/106 across two synthetic sets. GPU activity observed separately. No physical device failure induced.
- Offline locked workspace test with analyzer-ppocr/medium and --include-ignored: 33 passed. Clippy all targets with warnings denied and fmt checks passed. Cache checks verified valid, absent and unset paths; same-size corruption tested. Rust-only change; native/managed not rerun. Hosted CI not run (billing). Next P03.04.


- 2026-12-14 / P03.02 / main: Rust ocr::region settings, levels/scale, client boxes, line grouping, provider language validation and exact decimal parsing. Raw strings opt-in. See docs/OCR.md and analyzer-ppocr/examples/compare.rs.
- cargo fmt --all -- --check, offline locked workspace Clippy (all targets, medium, -D warnings) and cargo test --workspace --offline --locked --features analyzer-ppocr/medium -- --include-ignored passed (28 tests). Ran compare with and without --holdout and --enhance. Default Medium 106/106 synthetic labels, 74/74 numbers; enhanced 103/106 and 72/74 with no wrong numeric emissions. Kept enhancement opt-in. Native/managed not rerun for Rust-only change; hosted CI not run (billing). Next P03.03.


- 2026-12-14 / P03.01 / main: analyzer-ppocr optional Medium adapter, pinned offline files, explicit Windows fallback and synthetic comparison. Commands in docs/OCR.md. Feature tests and Clippy passed. Exact development/second-set results: Medium 34/34 and 72/72; Windows 29/34 and 56/72. Both blank controls passed for Medium. Local models only; no runtime or model redistribution. P03.05 and device profiling remain open.
- .\scripts\check.ps1: first run failed native.wgc on growth; unchanged rerun passed all eight steps (11/11 native). Intermittent resize issue remains open. Hosted CI not run (billing). Next P03.02.


- 2026-12-14 / P03.01 / main: Rust provider contract, test-only fake and separate Windows OCR adapter. See docs/OCR.md. .\scripts\check.ps1 passed all eight steps (11 native, 22 Rust, 1 opt-in ignored). The separate installed-engine test passed blank and clean 28739; block-tail 28739 was misread as 28733. No accuracy claim. Hosted CI not run (billing). Next: local accelerated adapter comparison.


- 2026-12-14 / P02 acceptance harness / main: added tests/native/capture_acceptance.cpp, CMake target and docs/CAPTURE.md instructions. Fixed the cover check to verify relative stacking and equal bounds rather than immediate adjacency.
- .\scripts\check.ps1 passed all eight Release steps (11 native, 17 Rust tests). capture-acceptance --matrix verified 8 markers on one 3840x2160 display at 168 DPI, including movement, cover, 1080p/1440p/4K, shrink and minimize/restore. --smoke verified 28 updates in 3109 ms and exited cleanly.
- --soak stopped at 54 seconds, NOT passed. 100/125/150% DPI and multi-monitor not tested. Hosted CI not run (billing). Next independent task: P03.01.


- 2026-12-14 / P02.05 / main: DONE. Added analyzer-capture in tools/capture*.cpp and capture_cli.hpp, shared replay_output.hpp with analyzer-replay, CMake targets, tests/native/cli_tests.cpp and docs/CAPTURE.md usage.
- .\scripts\check.ps1 passed all eight Release steps (11/11 native, 17/17 Rust, managed smoke and WPF build). CLI test used a temporary synthetic GDI window for shot, record (3 frames), bench and replay; verified BGRA orientation, manifest order, Unicode path, invalid input and no bench output. Ran info, backends, windows (count only), --help and compared replay against analyzer-replay on all five basic fixture frames: identical output.
- Limits: local uncompressed recording capped at 2 GiB pixel data. Explicit capture only. No full P02 acceptance claim. Hosted CI not run (billing).
- Next: P02 gate.


- 2026-12-14 / P02.04 / main: DONE. Added capture_session.hpp/cpp, selectable-window guard, native.session and CMake wiring. See docs/CAPTURE.md for lifecycle and retry semantics. WGC now retains complete shrink frames rather than waiting for another repaint.
- Initial tests exposed a static-window shrink timeout and an unready GDI fixture. Added explicit fixture painting and compositor synchronization. A standalone WGC run also stalled after printing its timings and was stopped. CTest --repeat until-fail:5 then passed five runs each of native.session and native.wgc. Added title-drift coverage; final .\scripts\check.ps1 passed all eight Release steps (9/9 native, 17/17 Rust, managed smoke and WPF build).
- Tests cover idle, explicit selection, duplicate suppression, pinning across minimization/title changes, ambiguous and successful reconnect, retry exhaustion, in-flight cancellation and resource release. Cancellation is cooperative. WGC shutdown stall not reproduced in repeat runs; monitor during P02 soak. Full display matrix/soak pending. Hosted CI not run (billing).
- Next: P02.05.


- 2026-12-14 / P02.03 / main: DONE. Added GdiCaptureBackend in gdi.hpp and gdi.cpp, untrusted_frame in capture.hpp/cpp, CMake wiring, tests/native/gdi_tests.cpp and docs/CAPTURE.md.
- .\scripts\check.ps1: all eight Release steps passed, including CTest 8/8, Rust 17/17, managed smoke and WPF build. Both live fallback modes rejected partial obstruction and accepted the adjacent clear crop on synthetic windows.
- Limits: visibility snapshots are not atomic, PrintWindow can block, and black crops are conservatively rejected. P02 multi-display/DPI/resolution matrix and soak pending. Hosted CI not run (billing).
- Next: P02.04.


- 2026-12-14 / P02.02 / main: DONE. Added wgc.hpp, wgc.cpp, CMake wiring, tests/native/wgc_tests.cpp and docs/CAPTURE.md. Fixed a crash when the WinRT apartment was torn down between probe and startup by keeping it alive per thread.
- Three consecutive standalone runs passed, then .\scripts\check.ps1 passed all eight Release steps (CTest 7/7, Rust 17/17, managed smoke and desktop build).
- Synthetic window: open + first ROI 223.4 ms, mean cached-capable ROI readback 0.0128 ms, grow/shrink + full grab 30.9/31.5 ms, forced device rebuild + grab 174.7 ms. Actual hardware loss not induced. Full P02 matrix and soak pending. Hosted CI not run (billing).
- Next: P02.03.


- Date / task ID / branch or commit: 2026-12-14 / P08.05 (event log) / main
- State: IN PROGRESS. Event log done; other detailed panels open.
- Changes and paths: desktop/AnalyzerII.Core/Shell/EventLog.cs: EventLogRow (from AnalyzerEvent; null value stays missing and renders as a dash; Problem = missing value, non-valid quality, abnormal session end or unsupported type; AutomationText says "missing" instead of reading a dash), EventLogData.Parse (EventStreamValidator per line, keeps the newest N in a ring and counts dropped, stops at the first contract/stream error and keeps the valid prefix with "Stopped at <code>@<line>"), EventLogViewModel (text search over entity/signal/value/source/type/correlation, type and quality filters, problems-only, SortBy with toggle direction and sequence tie-break; numeric values sort numerically and missing values last; summary with shown/total, dropped and unterminated stream). ShellViewModel.EventLog. Desktop: Diagnostics page gains an Event log card (Open events file..., Load example events from the bundled event-contract example copied as event-demo.ndjson, filters, summary, error line, virtualised ListView with sortable headers and arrow indicator, "check" marker column). MainWindow reads files off the UI thread with a 64 MiB limit; only the newest load request is shown; I/O errors become a visible message. Controls.xaml adds keyed Ui.Table/Ui.TableHeader/Ui.TableRow styles (opt-in; tool windows unchanged).
- Commands and observed results: .\scripts\check.ps1 -> 8/8 pass; managed smoke adds 30 event log checks (shared examples and replay golden stream, sequence gap, invalid JSON, missing session start, unterminated and empty streams, ring of 25 over 100 events, filters, numeric/missing/tie sorting, filter reset on new data); design checks 275 (adds Warning on Highlight). Negative check: changing the expected drop count fails the run. UI Automation on the Release build: example loads 6 of 6 with row 3 announced as "Check: #3 ... value missing, occluded"; problems-only shows rows 3, 4, 5; Value header sorts and reverses with an arrow; search "activity" shows 1 of 6; a generated 30,002-event, 10 MB file opened through the real file dialog shows "10000 of 10000 events shown, 20002 oldest dropped" with ~31 realised rows (virtualised); a truncated file shows 3 events and "Stopped at invalid_json@4"; exit 0. WGC capture of the page reviewed and deleted.
- Acceptance criteria evidence: bounded memory for large logs, missing never shown as zero, contract violations reported with line numbers instead of silently skipped.
- Risks / skipped tests / blockers: the event log reads files only; live session events arrive with P08.06. Text values (for example chat text from future detectors) are shown unmasked; masking belongs with the capture-preview privacy work. Non-numeric values sort before numbers when sorting by value. Hosted CI not run (billing).
- Next unblocked task: P08.05 continued - sortable abilities table and health time series with bounded rolling window and gap rendering (reusing ChartScale.Runs).

- Date / task ID / branch or commit: 2026-12-14 / P08.04 / main
- State: DONE for the no-session and labelled-sample states. Real values need P08.06 session wiring and the metric phases (P05-P35).
- Changes and paths: desktop/AnalyzerII.Core/Shell/Overview.cs: Provenance (None/Sample/Replay/Live), OverviewTile (null value renders as a dash, never 0; source label "SAMPLE"/"REPLAY"/"LIVE" or "No data - <phase>"; automation name includes value and source), RateSeries/RateChart (one point per minute, null = gap; bounded to 8 series / 240 points), TimelineEntry, OverviewSnapshot. Overview.Empty: 14 cards (duration, observation rate, active time, abilities, lowest HP, threat margin, fish, bags, progression goal, gold received, status effects, connectivity, alerts, recognition quality) each naming its delivering phase, no chart, no timeline. Overview.Sample(seed): deterministic synthetic values (own LCG, no Random, no file or capture access), all marked Sample, a banner "SAMPLE DATA - ... Nothing here was observed.", EXP/gold/drops per hour over 15 minutes with a two-minute gap, six timeline entries. ChartScale: NiceMax (1/2/2.5/5 x 10^n, ignores gaps and non-finite values), culture-aware compact labels, Runs (splits at gaps, never bridges). ShellViewModel: Overview snapshot and ShowSample toggle (opt-in, not persisted, ignored after shutdown). Desktop: Design/RateChartView.cs draws the P32 layered chart: common minute axis, EXP axis left and gold/drops axes right in their own units, distinct colour and dash per series, shaded gap bands, legend checkboxes, mouse/keyboard (Left/Right/Home/End) cursor with an exact-value live readout, theme-following brushes, focus ring, centred no-data message. Overview page: sample toggle, banner (warning border while sample), adaptive tile grid (CardColumns now accepts a minimum card width), chart card, activity card, replay tool cards. Palette adds Ui.SeriesExp/Gold/Drops in both themes.
- Commands and observed results: .\scripts\check.ps1 -> 8/8 pass; managed smoke adds 39 overview checks; design checks 252 (series colours need 4.5:1 on every surface because axis labels use them; the first light green failed at 4.33 and was darkened). UI Automation on the Release build (isolated settings): empty state shows the no-session banner, 14 no-data tiles and "Rate chart, no data"; sample on shows the SAMPLE banner and 14 SAMPLE tiles; chart name summarises latest values; keyboard readout at minute 6 reports "no data (gap)" for all series and exact values at minute 9; hiding Gold removes it from the readout; Ctrl+T re-renders the chart in the light palette; sample off returns to the empty state; restart starts with sample off; exits 0; real settings file not created. WGC captures (maximised dark empty/sample, light sample, default-size empty) reviewed and deleted.
- Acceptance criteria evidence: no metric is shown as real; sample values are labelled per tile and by banner and cannot survive a restart; unknown is a dash and a chart gap, never zero.
- Risks / skipped tests / blockers: fixed during testing: the readout had a fixed automation name that hid its changing text from screen readers; tile source labels truncated titles at the default width (moved to their own line). Not yet: per-item drop series, normalized overlay and small multiples (P32.04), zoom/time range, rolling-window selection, chart bitmap regression fixtures (P08.07). Hosted CI not run (billing).
- Next unblocked task: P08.05 detailed panels (sortable abilities, health time series, threat table, event log with filters, alert configuration, capture preview with privacy masking).

- Date / task ID / branch or commit: 2026-12-14 / P08.03 / main
- State: DONE for the shell; live session status and the character/realm selector depend on P08.06 and P34.
- Changes and paths: desktop/AnalyzerII.Core/Shell/Navigation.cs: the 19 P08.03 views in fixed order with stable ids, group, delivering phase, summary, optional tool window and an Available flag (only views backed by working functionality: Overview, Cooldowns, Health, Threat, Profiles / Calibration, Settings, Diagnostics). ShellViewModel adds Sections, SelectedSection (ignores null/foreign values), OpenSection, Next/PreviousSection (wrapping), Profiles (sorted, distinct, invalid ids dropped), SelectedProfile, ProfileNote (missing saved profile or unreadable catalog, without paths), a session state that says no session is running, a permanently disabled StartSession and a P34 character note. IShellMemory/IProfileSource keep persistence and file access out of the view model; the old constructor still works. UiPreferences gains optional validated section and profile ids (same schemaVersion 1; the writer refuses unsafe ids). Desktop: MainWindow is now a session bar (status, profile combo with placeholder, disabled character/realm combo, disabled Start session with explanation) + grouped sidebar + pages (overview cards, tool page with Open button, planned page that shows phase and no data, Settings with appearance, Diagnostics with the demo check). Ctrl+PageDown/PageUp move between views (handled in PreviewKeyDown because the list consumes PageDown), Enter in the sidebar opens the view's tool, Ctrl+1..3 and Ctrl+T unchanged. ShellServices.cs: ShellMemory (stores section/profile via Appearance) and DesktopProfiles (tracked + local catalog); the calibration editor now uses the same tracked-profile finder. Controls.xaml adds themed ComboBox/ComboBoxItem templates with Tag placeholder; the design guard covers them.
- Commands and observed results: .\scripts\check.ps1 -> 8/8 pass; managed smoke adds 26 navigation checks, preferences now 39, design 218. UI Automation on the Release build with an isolated settings file: starts on Overview with "No session" and Start session disabled; selecting "Fishing, planned for P13" shows "Planned for P13" and hides the overview cards; Threat page "Open Threat" opens the threat window; profile list demo, demo-scaled, starter; selecting starter and Settings, then switching theme, saves {"schemaVersion":1,"theme":"light","reduceMotion":true,"section":"diagnostics","profile":"starter"}; restart restores Diagnostics and starter; a saved missing profile shows "Saved profile 'deleted-profile' was not found..."; Ctrl+PageDown/PageUp navigate and wrap; character combo disabled; all runs exit 0; real per-user settings file never created. Calibration editor still loads demo-scaled regions. WGC captures of overview, planned page, light settings and the session bar checked visually and deleted.
- Acceptance criteria evidence: no section shows sample or placeholder metrics; only non-sensitive identifiers are persisted.
- Risks / skipped tests / blockers: found and fixed during the smoke run: the tool page button rendered and was announced as only the section title (StringFormat does not apply to Content), and Ctrl+PageDown was swallowed by the sidebar list. Session status is static text until P08.06; selected profile is not yet used by any live pipeline. Hosted CI not run (billing).
- Next unblocked task: P08.04 overview dashboard (labelled sample data mode, no live metrics yet).

- Date / task ID / branch or commit: 2026-12-14 / P08.02 (controls and persistence) / main
- State: DONE except a themed ComboBox template.
- Changes and paths: desktop/AnalyzerII.Core/Shell/UiPreferences.cs: versioned appearance preferences (theme, reduceMotion; defaults dark + reduced motion) in %LOCALAPPDATA%\AnalyzerII\settings\ui.json. Loading never throws; missing file gives defaults, a malformed, oversized, duplicate-key, wrong-type or newer-version file gives defaults plus a diagnostic naming the file and field and is not rewritten. Unknown fields ignored. Saves are atomic (temp + replace) and report failure instead of throwing. desktop/AnalyzerII.Desktop/Design/Appearance.cs applies palette and Ui.MotionAllowed (Windows animation setting still wins) and persists changes; the main window reflects loaded values, saves on theme/motion change and shows load/save problems in an assertive live region. App: --ui-settings PATH for tests; --calibrate is now found at any argument position (it previously had to be first). Controls.xaml adds implicit themed CheckBox (focus ring, checked/indeterminate marks), ListBox/ListBoxItem (hover, selection highlight, focus border), Slider and thin ScrollBar (thumb uses Ui.Muted for contrast) templates. AbilityWindow's implicit CheckBox style now uses BasedOn.
- Commands and observed results: .\scripts\check.ps1 -> 8/8 pass. Managed smoke: 27 preference checks (round trips, 10 rejected documents, untouched bad file, oversized file, failed save, stable serialization) and 183 design checks (palette contrast, every Ui.* reference in desktop XAML defined, window-level implicit styles for templated controls use BasedOn). Negative checks: a misspelled Ui.* key and a removed BasedOn each fail the smoke run. UI Automation on the Release build with an isolated settings file: first run shows the defaults; switching to light and clearing Reduce motion writes {"schemaVersion":1,"theme":"light","reduceMotion":false}; the second run restores both; a file with theme "purple" shows "Appearance settings ignored: ...", falls back to defaults and stays unchanged; all runs exit 0. The real per-user settings file was not created. WGC captures of the main window and calibration editor in both themes checked visually; captures deleted.
- Acceptance criteria evidence: theming is enforced by tests (contrast, key coverage, BasedOn), not only screenshots; preferences contain no sensitive data.
- Risks / skipped tests / blockers: ComboBox (calibration profile picker) still uses the default WPF template and stays light in the dark theme. Other DPI and scaling checks remain for P08.07. Owned tool windows are not listed by analyzer-capture windows. Hosted CI not run (billing).
- Next unblocked task: P08.03 navigation shell (sidebar, session bar, live status, profile selector).

- Date / task ID / branch or commit: 2026-12-14 / P08.02 (foundation) / main
- State: IN PROGRESS.
- Changes and paths: desktop/AnalyzerII.Desktop/Design/ adds Dark.xaml and Light.xaml (identical Ui.* palette keys), Controls.xaml (window, input, button, primary, card, caption, heading and vector icon styles; Abilities/Health/Threat geometries) and CardColumns (1/2/3 card columns from the available content width). App.xaml merges palette + controls and defaults Ui.MotionAllowed to False. Main, ability, health, threat and calibration windows use DynamicResource palette brushes instead of literal colours (the calibration frame backdrop stays neutral on purpose). Main window: theme switch button and Ctrl+T (palette dictionary swapped in place, open windows follow), Reduce motion checkbox (on by default; ability flash also requires Windows client-area animation), accelerator keys and screen-reader names on card buttons, polite live region for demo status. Threat rows get a keyboard focus ring and per-row automation names. Fixed the ability window title, which contained a broken character, and its "Open replay..." label. tests/managed/DesignTests.cs checks palette key parity and WCAG contrast (text 4.5:1, focus 3:1) on canvas, surface and raised backgrounds for both themes.
- Commands and observed results: .\scripts\check.ps1 -> 8/8 pass; managed smoke includes 34 design checks. UI Automation smoke on the Release build: Reduce motion starts on and "Flash on ready" is disabled; clearing it enables flash (Windows animations on); the theme button switches to Light and relabels; ability window title reads correctly; closing exits with code 0. WGC window captures of the main window in both themes checked visually (readable, no clipping); captures deleted afterwards.
- Acceptance criteria evidence: palette contrast is enforced by test, not by eye; reduced motion is the default.
- Risks / skipped tests / blockers: chosen theme and Reduce motion are not persisted (belongs with P08.06 settings persistence). Checkbox, slider, list box and scrollbar still use default WPF templates (the checkbox box stays white in dark theme). Owned windows (ability, health, threat) are not listed by analyzer-capture windows, so only the main window was captured. Other DPI and scaling checks remain for P08.07. Hosted CI not run (billing).
- Next unblocked task: finish P08.02 (remaining control templates, theme/motion persistence), then P08.03 navigation shell.

- Date / task ID / branch or commit: 2026-12-14 / P02.01 / main
- State: DONE.
- Changes and paths: docs/CAPTURE.md. include/analyzer/capture.hpp + src/native/capture.cpp: CaptureBackend (client_size, grab(region) without clipping, grab_client), CaptureError, ReplayCaptureBackend over ReplaySource, monotonic_now_ns (QPC). include/analyzer/windows.hpp + src/native/windows.cpp: list_windows (visible, uncloaked, unowned, titled), describe_window, WindowQuery with ASCII case folding, matches/select_window (pure; ambiguous instead of guessing), enable_per_monitor_dpi_awareness. frame.hpp: OwnedFrame and copy_region; ReplayFrame is now an alias of OwnedFrame. analyzer_native links user32 and dwmapi. docs/CROSS_GAME_REUSE.md gains a reuse log entry (reference to ClientAnalyzer src/capture at b5c2660, independently reimplemented).
- Commands and observed results: .\scripts\check.ps1 -Clean -> all steps pass; CTest 6/6 including native.capture. The live test window on this machine: DPI 168 (175% scaling), client measured exactly 320 x 200 physical pixels; minimized windows are not selected; describe_window returns nothing after destroy.
- Acceptance criteria evidence: frame/region/backend abstractions exist and replay runs through them; selectable windows are enumerated with physical client sizes and per-monitor DPI.
- Risks / skipped tests / blockers: no live pixel backend yet (P02.02/P02.03), so the P02 gate is not run. /WX caught a narrowing wstring-to-string conversion in the new test before it ran. Hosted CI not run (billing).
- Next unblocked task: P02.02.

- Date / task ID / branch or commit: 2026-12-14 / P01.04 and P01 gate / main
- State: DONE.
- Changes and paths: docs/ABI.md. Rust: analyzer-core session.rs (AnalysisSession: frame validation and ordering, bounded 1024-event queue with a reserved end slot, mean-luma observation via integer Rec. 601, events validated before queuing); new crate rust/analyzer-ffi (staticlib; all unsafe code; opaque session handles, ABI version check, struct_size-versioned frame descriptor, borrowed pixels, buffer-size negotiation for events, catch_unwind on every export with session poisoning, analyzer_debug_panic test hook). C: include/analyzer/analyzer_core.h. C++: include/analyzer/pipeline.hpp + src/native/pipeline.cpp (CoreSession RAII, replay_events), analyzer-replay --events. CMake builds the Rust library with cargo (release/dev per configuration) and links it with its native system libraries; CMAKE_MSVC_RUNTIME_LIBRARY = MultiThreadedDLL for all configurations. tools/FixtureGen adds an independent luma_sum oracle column to expected.tsv; tests/fixtures/replay/basic/expected_events.ndjson is the golden event stream. tests/native/ffi_tests.cpp (CTest native.ffi); tests/managed/ReplayEventTests.cs.
- Commands and observed results: .\scripts\check.ps1 -Clean -> all steps pass; CTest 5/5; cargo test 17 passed (6 new session tests); managed smoke 47 measurement + 162 event cases + 5 replay observations. .\scripts\check.ps1 -Configuration Debug -Only native,managed -Clean -> pass, no linker warnings. Mean luma of all 5 replay frames equals the FixtureGen oracle bit-exactly in C++ and C#. Negative check: altering one golden value fails both native.ffi and the managed smoke test.
- Acceptance criteria evidence (P01 gate): identical fixture input produces identical ordered events (two runs equal and byte-identical to the golden file); invalid frames are rejected at the replay, frame-contract and ABI layers; replay needs no external application or OCR download.
- Risks / skipped tests / blockers: the managed side reads events from a file; the live process boundary (Rust/C++ to C#) is P08 work. analyzer_debug_panic ships in the library for now. Hosted CI not run (billing).
- Next unblocked task: P02.01 with P21.01/P21.02 and P35.01-P35.03 design.

- Date / task ID / branch or commit: 2026-12-14 / P01.03 / main
- State: DONE (BMP only; PNG not supported yet).
- Changes and paths: docs/REPLAY.md. C++ include/analyzer/bmp.hpp + src/native/bmp.cpp: strict BMP decoder (24/32-bit BI_RGB, 32-bit BI_BITFIELDS with standard masks, 40/108/124-byte headers, bottom-up/top-down, 16384 px limit, 64-bit size checks before any read) to BGRA8 top-down. include/analyzer/replay.hpp + src/native/replay.cpp: versioned manifest (# analyzer-replay v1; plain file names only; frame-contract ordering), ReplaySource with on-demand decoding and a file size cap, ReplayPlayer (virtual clock: play/pause/advance/next_due/step/rewind, saturating, end-of-stream), fnv1a64. tools/replay.cpp: analyzer-replay <dir> prints per-frame digests and end_of_stream (stdin measurement mode kept). tests/native/replay_tests.cpp (CTest native.replay) and CTest native.replay_tool. tools/FixtureGen generates tests/fixtures/replay/basic (5 synthetic BMPs, manifest, expected.tsv with independently computed digests). .gitignore allows *.bmp only under tests/fixtures; .gitattributes marks *.bmp/*.png binary after the fixtures text rule.
- Commands and observed results: .\scripts\check.ps1 -Clean -> all steps pass; CTest 4/4 (native.snapshot, native.frame, native.replay, native.replay_tool). replay-tests covers 7 valid BMP layouts, 21 rejected BMPs, every truncated prefix of a valid file, 26 manifest cases, player state machine incl. equal timestamps, pause, step, end, rewind, saturation and empty replay, fixture digests vs expected.tsv twice, and on-disk missing/truncated files. Negative check: a wrong expected digest fails native.replay. Regenerating the fixtures gives byte-identical files.
- Acceptance criteria evidence: replay is deterministic (virtual clock, no wall time; identical output on repeat), rejects invalid frames and needs no external application or OCR download.
- Risks / skipped tests / blockers: PNG decoding not implemented (roadmap allows BMP or PNG). Semantic-event determinism (P01 gate) needs the analysis path wired through the P01.04 C ABI. Hosted CI not run (billing).
- Next unblocked task: P01.04.

- Date / task ID / branch or commit: 2026-12-14 / P01.02 / main
- State: DONE.
- Changes and paths: docs/EVENTS.md specifies event stream contract v1: NDJSON framing (UTF-8, 64 KiB lines, CRLF accepted), strict JSON (no duplicate keys, depth <= 8, finite numbers, no unpaired surrogates), integer/id/type-name rules, envelope (schema_version, type, sequence, session_id, monotonic_ms, correlation_id), session.started/session.ended/observation payloads, value-vs-quality and timing consistency, ordered line error codes, stream rules and forward compatibility (unknown fields ignored, unknown types skipped). Rust: rust/analyzer-core/src/events.rs (parse_line, Event::to_json_line which validates its own output, split_lines, StreamValidator) with serde 1 / serde_json 1 (new dependencies, Cargo.lock updated). C#: desktop/AnalyzerII.Core/Events/ (EventModel, EventParser, EventStream) on System.Text.Json. Shared fixtures in tests/fixtures/events/: event_lines.tsv (141 cases), event_streams.txt (21 cases), examples.ndjson. tests/managed now runs measurement and event contract tests (EventTests.cs). C++ produces frames only and has no event code.
- Commands and observed results: .\scripts\check.ps1 -Clean -> all steps pass; cargo test 11 passed (events: line cases, stream cases, examples round trip, exact 65536-byte limit, invalid UTF-8 and BOM, CRLF splitting, writer refusing NaN and inconsistent events); managed smoke 47 measurement + 162 event cases. Negative check: flipping one expectation fails both suites.
- Acceptance criteria evidence: before writing the spec, a probe showed serde_json and System.Text.Json disagree on 1e400, unpaired surrogates, duplicate keys and nesting limits; the spec makes all of these invalid_json and both implementations agree on every shared case.
- Risks / skipped tests / blockers: no process-boundary transport yet (P08 wiring). Hosted CI not run (billing).
- Next unblocked task: P01.03.

- Date / task ID / branch or commit: 2026-12-14 / P01.01 / main
- State: DONE.
- Changes and paths: frame contract v1 - include/analyzer/frame.hpp + src/native/frame.cpp (C++) and rust/analyzer-core/src/frame.rs (Rust): FrameDescriptor (frame_id, monotonic_ns, width, height, stride_bytes, format BGRA8=1), signed Region, ordered validation errors, frame-order check, bounds-checked region views. Limits: 16384 px per side, 1 GiB per frame, stride a multiple of 4 and >= width*4, buffer >= stride*height. Shared fixture tests/fixtures/frame_contract.tsv (45 cases incl. 32-bit overflow, truncation, negative and wrapped regions, id/timestamp regressions) read by tests/native/frame_tests.cpp (CTest native.frame) and Rust frame::tests. docs/FRAME_CONTRACT.md documents fields, units, check order, ownership and threading; linked from README and ARCHITECTURE. CMake now requires MSVC and builds every target with /W4 /WX /permissive- /utf-8. C# does not handle raw frames, so it has no frame code yet.
- Commands and observed results: .\scripts\check.ps1 -Clean -> all steps pass (CTest 2/2: native.snapshot, native.frame; cargo test 4 passed). frame-tests reports 45 cases; a temp fixture with one wrong expectation makes it exit 1.
- Acceptance criteria evidence: invalid frames (format, size, stride, overflow, truncation) and regions (negative, empty, out of bounds, overflow) are rejected identically in C++ and Rust.
- Risks / skipped tests / blockers: no C ABI yet (P01.04), so the two implementations are kept in step by the shared fixture rather than shared code. Hosted CI not run (billing).
- Next unblocked task: P01.02.

- Date / task ID / branch or commit: 2026-12-14 / P00.04 / main
- State: DONE on Windows; Linux script NOT RUN; CI workflow unchanged.
- Changes and paths: CMakePresets.json adds a `debug` preset (build/native-debug); `default` stays Release in build/native. scripts/check.ps1 gains -Configuration Release|Debug and writes artifacts/check/ (cleared per run): <step>.log, ctest-junit.xml (ctest --output-junit) and summary.json (schema analyzerii.check-summary.v1). A summary that cannot be written fails the run. scripts/check.sh mirrors this with --debug. docs/DEVELOPMENT.md "Artifacts and reports" defines the output layout, report files, pass criterion, CI upload convention (artifact check-<os>-<component>) and the no-model-download rule for mandatory unit-test jobs; artifacts/package/<version>/ reserved for P10.04.
- Commands and observed results: .\scripts\check.ps1 -Clean -> 8/8 pass, exit 0, summary.json result pass with toolchain and commit; .\scripts\check.ps1 -Configuration Debug -Only native,managed -> 4/4 pass, build/native-debug and bin/Debug produced; fake cargo returning 3 -> rust steps fail/3, summary result fail, exit 1. Found and fixed during verification: Windows PowerShell 5.1 throws "Argument types do not match" for @() over a generic List[object]; the script had printed the error but still exited 0, so summary errors now fail the run.
- Acceptance criteria evidence: documented release/debug artifact convention and a machine-readable test-report convention produced by a single command; mandatory checks download nothing.
- Risks / skipped tests / blockers: scripts/check.sh not executed or syntax-checked (no Linux, no bash on this host). CI does not yet upload artifacts/check; switching the workflow is deferred until hosted runs can be verified. Rust and managed suites have no JUnit output (no extra test-runner dependency added).
- Next unblocked task: P01.01.

- Date / task ID / branch or commit: 2026-12-14 / P00.03 / main
- State: DONE on Windows; Linux script NOT RUN.
- Changes and paths: scripts/check.ps1 (Windows PowerShell 5.1+; native/Rust/managed/desktop, -Only and -Clean, automatic VS developer shell via vswhere, caller environment restored, redirected stderr printed as plain text, PASS/FAIL summary, exit 1 on any failure); scripts/check.sh (Linux equivalent without WPF, --clean and step selection). docs/DEVELOPMENT.md documents both plus pinned and last-verified toolchain versions. .gitattributes pins *.sh to LF and *.ps1 to CRLF. No dependency or toolchain upgrades.
- Commands and observed results: .\scripts\check.ps1 -Clean -> 8/8 steps PASS, exit 0; caller PATH and working directory unchanged afterwards and cl.exe not left on PATH. Redirected run contains no NativeCommandError records and keeps step output in order. Failure path: with a fake cargo returning 3 on PATH, .\scripts\check.ps1 -Only rust,managed -> 3 FAIL + 1 PASS, exit 1.
- Acceptance criteria evidence: one documented command builds and tests every Windows component and records exact tool versions.
- Risks / skipped tests / blockers: scripts/check.sh has not been executed or syntax-checked (no Linux environment and no bash on this host); hosted CI not run (billing). CI workflow intentionally unchanged.
- Next unblocked task: P00.04.

- Date / task ID / branch or commit: 2026-12-14 / P00.02 / main (toolchain commits 5d356a4, f041ae0; contract fix 23dbbc6)
- State: DONE on Windows; Linux NOT RUN.
- Changes and paths: owner moved the managed baseline to .NET 11 (global.json SDK 11.0.101, all projects net11.0 / net11.0-windows, CI setup-dotnet reads global.json). Found and fixed a cross-language measurement parsing divergence: C++ rejected a leading '+' ("+5", "+.5") and treated underflow ("1e-400") as unknown, whereas Rust and .NET accept the sign and round underflow to signed zero. src/native/snapshot.cpp now matches. Added tests/fixtures/measurement_contract.tsv (47 cases, bit-exact including -0), consumed by tests/native/snapshot_tests.cpp (path passed by CTest), rust/analyzer-core/src/lib.rs (include_str!) and tests/managed/Program.cs (copied to output). *.tsv pinned to LF.
- Commands and observed results (Windows 11 x64, VS 18 Community developer shell): cmake --preset default / cmake --build --preset default / ctest --preset default -> 1/1 passed, 47 contract cases, 0 failures; cargo fmt --all -- --check -> clean; cargo clippy --workspace --all-targets --locked -- -D warnings -> clean; cargo test --workspace --locked -> 2 passed; dotnet run --project tests/managed/AnalyzerII.Smoke.csproj -c Release -> passed (47 contract cases); dotnet build desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release -> 0 warnings, 0 errors. Regression check: the previous C++ parser fails the new native test with 5 mismatches.
- Toolchain versions: CMake 4.3.1-msvc1, Ninja 1.13.2, MSVC cl 19.52.37032 (toolset 14.52.37025), Windows SDK 10.0.28000.0, rustc/cargo 1.100.1 (stable via rust-toolchain.toml), rustfmt 1.11.0, clippy 0.1.100, .NET SDK 11.0.101.
- Acceptance criteria evidence: C++ build + CTest, Rust fmt/Clippy/locked tests, managed core + WPF shell build and smoke test all pass locally on Windows.
- Risks / skipped tests / blockers: Linux C++/Rust/managed checks not run - WSL has no installed distribution and no container runtime is available; hosted CI not run (billing). tools/analyzer-replay reads stdin only.
- Next unblocked task: P00.03.


### 2026-12-14 — P02.02 first resize (Release, synthetic window only)

- `cmake --build --preset default --target wgc-tests`; `ctest --preset default -R '^native\.wgc$' --repeat until-fail:20`: 17 passes then `FAILED: resized frame` before the first resize timing (1.22 s process time).
- Temporary GetTickCount64 tracing in a second failing run: 480→800 outer width, client 456×276→776×256. At grab entry DWM already reported 780×310 (previously 460×330). At +31 ms WGC reported 780×310 content on a 460×330 texture; Recreate returned that tick. At +47 ms the same clipped dimensions arrived despite the 780×310 pool, prompting another rebuild. At +1000 ms DWM still matched the requested size, with no complete cached frame. No evidence of lagging DWM bounds in this failure. Suppressing only the redundant rebuild still reproduced once in 30 launches. Trace removed.
- Grow the pool from DWM bounds before draining rather than depending on another repaint after clipped delivery. Invalidate the cache on growth, reject undersized textures even after recreation, keep exact frame-size matching and retain complete shrink crops. No extra sleep, fixture repaint or timeout extension. Test logs each transition and checks both client dimensions, advancing IDs and new acquisitions.
- Final build and single filtered CTest passed. 50 serial launches of `build\native\wgc-tests.exe` (Node spawnSync, 3000 ms per process): 50/50 completed both resize checks and reached reset output, 48 exited successfully, 2 exceeded the process bound after reset output. These are not full passes. Separate shutdown issue remains open (also saw CTest's 20 s timeout after reset during investigation). No soak or display matrix; hosted checks not run (billing). Next P02 check: isolate the post-reset stall separately.

## December 14–21 implementation log

The entries below were moved from [Development Status](DEVELOPMENT_STATUS.md) at the [9ef6c39 checkpoint](https://github.com/simon-gros/AnalyzerII/commit/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94). Each result and next step refers to its original revision. The current queue lives in the [Master Roadmap](MASTER_ROADMAP.md).

## Current handoff

- **Task:** documentation consolidation (2026-12-14, baseline 24d8f8b).
- **State:** documentation reorganized; application and database source/data unchanged. Existing task/phase statuses above preserved; no new runtime acceptance claims.
- **Changes:** active roadmap and handoff shortened; complete phase/task requirements and acceptance matrix split into indexed catalogs; old test/decision history archived; streamlined agent workflow, dependency and verification rules; local-first reference semantics and first-session identity boundary clarified.
- **Verification:** repository task ID/phase preservation and relative link consistency checked in the consolidation pass; no Windows, gameplay or database runtime tests run.
- **Next:** A1/A2 in [Master Roadmap](MASTER_ROADMAP.md#immediate-queue--live-first). If live access is unavailable, record the missing evidence and take an independent useful task such as P33.07 tests/P33.09 offline reader, not another speculative scaffold.
- **Blockers:** representative live input, remaining capture/OCR gates, database runtime tests, provider access/compatibility, hosted CI billing.

## Source audit follow-up (2026-12-14)

- **Task:** static implementation audit against consolidated roadmap, baseline 5c5be48.
- **State:** no code or pack changes, no new gates passed. [Source Audit](SOURCE_AUDIT.md) records ten findings (SA01–SA10) mapped to existing task IDs: separate preview/analysis authorization, persistent OCR, frame identity/cancellation, reusable qualification, canonical events, incremental domain logic, shared lifecycle, measured ledger, reference reader, build dependencies.
- **Verification:** source inspection of relevant native/Rust/managed/SQLite paths, build definitions and regression tests; not a Windows build, live session or independently executed database test.
- **Next:** A1/A2 as before; implement SA01–SA05 at the smallest useful seam, not a broad refactor. SA09 is independent useful work if game access is blocked. See roadmap for exact order.

## GUI review (2026-12-14)

- Static review of WPF sources and existing UI tests: [GUI Review](GUI_REVIEW.md). User-directed maximized default implemented in MainWindow.xaml with a new static DesignTests guard; Windows rendering/build and runtime checks not run. Restore dimensions retained.
- P08.03–.09/P05–P07/P11 refinement: embedded Health/Threat/Cooldowns summary and detail views with shared live session state, no automatic popups/focus stealing, responsive hierarchy and diagnostic separation. Migration pending; existing replay windows still function and are not live monitors. No new acceptance gates passed; existing P08.02 status is historical and new startup behavior awaits verification.
- Next: A1/A2 per Master Roadmap; implement GUI integration alongside first actual field, not a standalone UI rewrite.

## Combat grinding profiles (2026-12-14)

- Added P17.06, P27.06/.07 and UC31, dedicated planned Combat navigation entry (existing IDs preserved), [Combat Profiles](COMBAT_PROFILES.md), one supplemental NPC reference pack and first manual grind profile (Juvenile Vuldren, level 3→4).
- Offline exact-reference inspector and regression test added; runtime integration, current build compatibility, observed profile matching, goals and metrics remain pending. No new live acceptance or Windows tests; original reference packs unchanged. Prior counts describe original two packs; supplement adds one NPC definition and four source entries.
- Next remains A1/A2, then A3/A4 as above; independent reference/profile testing useful while live access blocked.

## Time to Level metric (2026-12-14)

- Added pure Rust P16 arithmetic helper and unit tests; requirement integrated into P16/P32/P08, Overview, Progression, Earnings & Drops and Combat. The calculation uses current-level remaining XP and paired qualified rolling EXP/hour; UI/source integration remains pending A3. No new phase or duplicate rate engine.
- Static review only in this commit; Rust workspace tests, Windows build and actual game validation not executed. No measured ETA claimed.

## A1 blocked; SA03 OCR client cancellation (2026-12-14)

- **A1 live gate: BLOCKED** at this checkpoint. No game window was open (`analyzer-capture windows` listed only a browser, ChatGPT and the NVIDIA overlay), so no field could be calibrated on the live client.
- **Independent A2 work (SA02/SA03, P08.09):** `OcrPreviewClient` is now safe for persistent use. Cancelling before a request is sent keeps the client usable. Any interruption after sending begins (caller cancellation, timeout, I/O failure, malformed or mismatched response) retires the client and stops the service, so a late answer can never be paired with the next request. A retired client refuses reads; existing callers already restart on `OcrPreviewException`. Also: the crop is capped at 1 Mi pixels before sending, response lines at 1 Mi characters, and malformed responses become `OcrPreviewException` instead of a raw `JsonException`. `StartAsync` accepts optional arguments (used by the test fake) and `ServiceProcessId` and `IsUsable` are exposed. No persistent analysis worker or scheduling yet.
- **Tests:** `tests/managed/OcrWorkerTests.cs` adds a model-free fake service (`AnalyzerII.Smoke.exe --fake-ocr echo|slow|wrongid|garbage`) and 10 checks: 25 reads on one process; cancel before send; oversized crop; mid-request cancel returns in under 1.5 s and retires and stops the process; refusal after retirement; wrong id and garbage retire; a fresh client starts at id 1; bounded dispose. Negative check: removing the retirement on caller cancel fails 2 checks.
- **Also:** applied `cargo fmt` to `rust/analyzer-core/src/progression.rs` (the P16 time-to-level commit failed the fmt step); its 2 unit tests pass, so that helper is now test-verified.
- **Commands:** `.\scripts\check.ps1`: all 8 stages pass after the fmt fix (native 11/11, Rust 124 + 3 + 1, managed smoke including 10 OCR worker checks, desktop build 0 warnings).
- **Next:** A1 as soon as the game is running (calibrate one health or progression field on the live window). Until then, continue SA03/SA01 at the same seam: a session-owned persistent OCR worker that carries frame identity through the monitor crop protocol.

## A1 first live calibration; spaced-record freshness fix (2026-12-14)

- **A1 (P08.08): partially accepted.** On the owner's live window (3840x2036, 168 DPI, one character and session) the visible fields were inventoried: player frame with health and mana bars and a level badge, but no numeric HP; an XP bar above the action bar; minimap coordinates and a clock. Two bar fields were calibrated as fill end along one pixel row, each guarded by a border anchor:
  - **XP bar (progression):** 2074 px track; fill colour plus tolerance; the segment dividers mean raw pixel counts under-read, so fill end is used. Both anchors matched on 38 of 38 frames. One real transition was observed: **11.6% to 17.6% on a quest turn-in**, with no false change on the 37 frames before it.
  - **Player health bar:** 208 px; it read 100% throughout. No combat happened, so its damage transition is **not yet observed**.
  - Selectors, coordinates and evidence are kept locally under `%LOCALAPPDATA%\AnalyzerII\calibration`. No character identity is claimed or stored in git.
- **Gap found (SA04):** profile v2 `colorCoverage` detectors cannot express the fill colour, the fill direction or a divider mask, although Rust `pixels::coverage` already supports a colour and a mask. A narrow schema extension is needed before either field can run from a profile.
- **Bug found and fixed (P02.05):** `analyzer-capture record --every-ms` saved, after each wait, the frame the WGC pool had buffered just after the previous save, so every saved frame was about one interval old (game: about 3,000 ms at 3 s spacing; own test window: 1,464-1,492 ms at 1.5 s). Spacing now uses the frames' own capture timestamps and stale buffered frames are skipped; on the same test window the saved frames are 0-9 ms old. `native.cli` now also checks the spacing between captured timestamps (GDI fixture; the WGC freshness was verified manually on an animated test window, which was closed afterwards). Native 11/11 pass.
- **Risk to check next:** the desktop WGC monitor (500 ms request loop) may return equally stale crops for the same reason. Measure this together with SA03 frame identity before A2 latency claims.
- **Recorder ended early:** the 60-frame recording stopped after 38 frames with `target_gone` because the game window closed. Correct behaviour; the partial recording replays cleanly.
- **Next:** A1 health damage transition (needs one fight); profile `colorCoverage` fill/mask fields (SA04); then A2 using the XP bar as the first continuous field.

## A1 / P08.08 / SA04 - bar calibration contract (2026-12-21)

- Resumed at 7c9eb51. Existing XP transition, OCR cancellation and recording freshness work retained. Profile v2 now supports fill RGB, tolerance, direction and physical divider columns. Rust measures exact-layout anchored endpoints on a supplied crop; ambiguous evidence stays unknown. See profiles/README.md.
- Focused bar tests passed. After fixing a managed test string, scripts/check.ps1 -Only managed and final scripts/check.ps1 Release exited 0; all eight stages passed. Seven Ajv schema cases passed. Hosted CI not run (billing). No private data added.
- Live acceptance remains partial: no new authorized gameplay transition in this run. Health damage evidence still needs combat. Next: verify the XP row and divider mask against authorized evidence and carry original WGC identity/age through SA03 before continuous publication.

## P08.09 / SA03 - identified WGC crops (2026-12-21)

- Desktop requests identified crops and preserves the per-helper generation, native frame ID and original QPC time through numeric preview. Legacy diagnostic requests remain supported. Bound the pipe wait and pass cancellation to the underlying read.
- After correcting legacy header rejection, scripts/check.ps1 -Only managed and full Release scripts/check.ps1 exited 0 (8/8 stages, 105 shell and 28 OCR preview checks). Local build/sa03-smoke.ps1 exited 0 on the app-owned 640 x 360 fixture: three regions shared frame 1 and timestamp, then two shared frame 2 and its later timestamp. Measured ages 22-432 ms, not a latency guarantee. No game capture or live acceptance claimed.
- Next: use identity for one qualified XP field with bounded per-field deduplication and freshness. A1 private divider validation and combat remain open. The observed 2074 px XP row exceeds the 1920 px diagnostic width cap; require explicit bounded strip authorization including anchors, never silently widen a preview. Awaited retirement on rapid restart remains open.

## P08.09 / SA03 - explicit horizontal strip capture (2026-12-21)

- Overview now offers Show bar strip. Identified WGC command s fits the observed 2074 px track plus nearby anchors without widening ordinary preview permissions. Managed and native limits: 4096 x 32; no automatic expansion or clipping.
- Fixed a test-local name collision. scripts/check.ps1 -Only managed and full Release scripts/check.ps1 exited 0 (8/8 stages, 112 shell checks). Local build/strip-fixture/test.ps1 exited 0: on an app-owned WPF/WGC test with a 2300 x 360 synthetic client, ordinary preview rejected 2074 x 16, strip displayed it, editing revoked, height 33 failed, reauthorization, hide and stop passed.
- Capture only, not live XP acceptance. Next: connect the Rust anchored endpoint reader to identified strips with freshness, field deduplication and unknown state. Private divider calibration, combat evidence and rapid restart retirement remain open.

## P08.09 / SA03-SA04 - continuous anchored strip reading (2026-12-21)

- Overview Watch bar now drives Rust live_bar_bp through a bounded raw BGRA ABI on identified strips. One detector per watch, no analysis backlog. Typed CurrentBar retains source identity, original time and fill basis points. Duplicate frames cannot renew expiry; lost evidence or cancellation clears the reading. Manual OCR remains separate.
- Fixed a test variable collision; scripts/check.ps1 -Only managed and final full Release scripts/check.ps1 exited 0 (8/8 stages including 27 managed profile ABI and 114 shell checks). Tests include silent expiry and ABI errors leaving output untouched. Local build/watch-test/test.ps1 exited 0 on the final Windows build: synthetic 2074 px divided row, one click, 50% -> 100% -> unknown on anchor loss -> 50%, hide without late publication, stop. No private captures used.
- Not XP acceptance. Next: verify the exact row, color and divider mask on authorized gameplay and measure freshness/coverage before qualifying progression events. Still open: preview-independent monitoring, pause/re-prime, worker retirement, event projection and notification.

## P08.08/P08.09 - live XP calibration and SA07 lifecycle (2026-12-21)

- Owner confirmed the running client. Native window enumeration matched the private selector even when the process main-window check missed it. On the calibrated 3840 x 2036 layout, trimmed one border pixel per side and masked 19 five-column dividers. Preliminary row endpoints near 17.6% and 30.5% preceded the measured run. Local build/xp-measure.ps1 exited 0: 16 distinct WGC strips, 16 matching anchors, Rust ABI 39.14% on all 16 (capture ages 164-1320 ms). Saved an experimental local-only geometric profile. Two follow-up script attempts timed out; after reading profile text without PowerShell metadata, build/xp-verify.ps1 exited 0: 12/12 subsequent frames unknown, independent scan found no matching fill. No inference of zero, level change, character identity or earned XP. No private pixels, selectors or coordinates tracked.
- Live Pause keeps pinned status checks but revokes pixels and readings. Resume requires fresh authorization and a newer capture. Stop gates restart on helper retirement; close awaits cleanup. After fixing a test name collision, scripts/check.ps1 -Only managed and full Release scripts/check.ps1 exited 0 (8/8 stages, 124 shell checks). Lifecycle verified with fake monitor; interactive WPF shutdown not retested during gameplay.
- Next: verify renewed fill and a complete transition through the same reader, measure coverage before event qualification. Combat evidence, monitoring without visible preview, event projection and notification remain open.

## P08.09 / SA07 - live Overview coverage (2026-12-21)

- Watch bar projects geometric fill, per-watch usable / analyzed counts and publication-time frame age into the existing Overview cards. Duplicate or superseded results cannot inflate coverage; expiry invalidates the value without inventing a sample. Revoking the grant clears the projection. No progression or notification inferred.
- Local build/xp-check.ps1 and build/xp-verify.ps1 exited 0 on the authorized window: matching anchor, then 12 distinct unknown results (109-507 ms frame age); independent row scan found no calibrated fill. This is not a measured zero or a verified transition. scripts/check.ps1 -Only managed,desktop and full Windows Release scripts/check.ps1 exited 0 (8/8 stages, 127 shell and 43 Overview checks). Projection tested in managed code; no foreground UI test during gameplay.
- Next: verify renewed fill and a complete transition within one watch. Keep evidence separate from event qualification. Preview-independent monitoring and notification delivery remain open.

## P08.08/P08.09 / SA04 - rested and normal XP (2026-12-21)

- Owner clarified blue means rested XP and purple means normal XP after the rested bonus drains. Earlier missing blue readings are not evidence of zero progress. The calibrated purple edge is on a different row in the same authorized strip. Added opt-in normalXp calibration, Rust exclusive-color checks, additive ABI and separate Overview status. The previous local profile was backed up and updated outside Git.
- Local build/xp-compare.ps1 exited 0 on the running client: 20 distinct normal XP readings at 9.16%, then 3 at 10.08%, then 1 unknown. A separate hue-based endpoint check agreed on 23/23 accepted frames. Capture ages 124-518 ms. build/xp-installed.ps1 reloaded the saved profile and returned 17.76% normal on 6/6 later frames. No claim about XP amounts, cause, character, multiplier or level. No private pixels or calibration coordinates tracked.
- After correcting a test-only Clippy warning, scripts/check.ps1 Release exited 0 (8/8 stages, 129 core tests, 30 profile ABI and 44 Overview checks); six Ajv schema cases passed. Equal-position mode changes, mixed evidence, absent fill and missing rows covered. Rested return with the dual profile and an in-game mode switch still need observation. Next: preview-independent monitoring and gap-aware event qualification before notification delivery.

## P08.09 / SA07 - calibrated monitoring without preview (2026-12-21)

- Review strip derives the minimum bounding rectangle from exact-layout field, alternate XP row and anchors. Watch without preview authorizes only the reviewed strip. Same pinned monitor, Rust reader, expiry and Overview; no preview publication. Edits, pause, resize and Stop watching revoke the grant. Visible diagnostic workflows retained.
- scripts/check.ps1 -Only managed,desktop, focused managed and full Release exited 0 (8/8 stages, 134 shell checks). Local build/private-probe/run.ps1 exercised the built desktop monitor and resolver on a dispatcher without a foreground window. Authorized gameplay: 10/11 usable at 40.39% Normal XP, one unknown, publication ages 469-504 ms. Preview remained null, pause cleared, resume stayed masked and helper retired. No rendering or button-interaction claim.
- Next: qualify changes across consecutive fresh observations without crossing gaps, mode switches or resets; integrate existing event session and policy before notifications. No new gameplay transition claimed here.

## P08.09 / A2 - qualified XP bar rises (2026-12-21)

- Rust checks four ordered same-mode positions across fresh intervals. Overview Activity retains eight typed rises with source evidence per watch. Unknown/expiry/drop breaks continuity; no absolute gain, rollover or character inference.
- Focused managed and final scripts/check.ps1 Release exited 0 (8/8, 140 shell checks) after separating test dispatcher queues and moving the ABI export above tests. Synthetic no-preview path confirmed 50% to 75% once, unknown gap rejection, bounded history and cancellation. Local build/private-probe/run.ps1: 20/22 usable at 7.38% Normal XP, two unknown, 464-489 ms publication ages, zero rises, masked resume and retirement. Separate sessions are not comparable.
- Positive live transition with this qualifier still pending. Next: connect qualified evidence to shared event/session policy and configurable notification; no OS notification or UI interaction tested here.

## P11.01/.02/.04 / A2 - opt-in XP rise notifications (2026-12-21)

- Confirmed live rises route after Activity publication to a bounded Windows sink. Saved xpRise policy defaults off/silent; sound, priority, cooldown and temporary mute independent of recording. Explicit per-user registration and silent test controls. Desktop targets net11.0-windows10.0.19041.0 for Windows SDK APIs.
- scripts/check.ps1 -Only managed,desktop and full Release exited 0 (8/8, 149 shell and 65 preference checks). Fake delivery covered mute, throttling, failure, cancellation, no backlog and non-live exclusion. Local dotnet run --project build/toast-dry -c Release exited 0: native WinRT objects, escaped text, expiration and four priority/audio combinations. No registration or Show call.
- Pending explicit permission for actual registration and test toast, Win+N/DND verification, packaged identity/icon/activation, and positive live rise. No claim of OS delivery or complete P11 acceptance.

## P11.01 - first Windows delivery (2026-12-21)

- Authorized per-user registration succeeded. Before first Show, ToastNotifier.Setting returned HRESULT 0x80070490. Handle only that missing settings row; explicit disabled settings still stop delivery. Windows retains final policy control.
- Local build/toast-once Release probe called the desktop test action. Windows history for AnalyzerII.Desktop went from zero to one matching silent test (text and silent audio attribute verified). No additional submissions. Full scripts/check.ps1 Release exited 0 (8/8). Banner visibility, DND behavior, packaged activation and a live XP transition remain unverified.

## P08.09 / A2 - embedded live watch and evidence (2026-12-21)

- Overview swaps the empty rates chart for live fill, analyzed/unknown counts and a watch-wide XP rise count. Each of the latest eight rises expands to mode, relative times, positions and frame IDs. No additional capture, timer, recording or notification.
- scripts/check.ps1 -Only managed,desktop and full Release exited 0 (8/8, 150 shell, 48 Overview). Local dotnet run --project build/watch-probe -c Release exited 0: offscreen WPF sample, valid, unknown and cleared bindings plus expanded four-reading layout. Synthetic evidence only; no matching game process or window. Positive live confirmation and real gameplay UI verification remain pending.

## P08.09 / A2 - prepared strip reader and live rise confirmation (2026-12-21)

- One immutable Rust plan per reviewed or manually selected watch. Full strip geometry checked at preparation; every frame still checks pixels, anchors, ambiguity and freshness. SafeHandle lifetime covers cancellation and superseded setup. No OCR behavior change.
- Native/managed/desktop and full scripts/check.ps1 Release exited 0 (8/8; 33 profile ABI and 150 shell checks). One-shot vs prepared parity includes both XP modes, missing anchors, mixed colors and truncated buffers.
- Local build/watch-probe/run.ps1 exercised pinned WGC and offscreen WPF, no alerts or preview. Before: 47.00% to 48.84% Normal XP confirmed once. Prepared: one stable 77.99% run, then a separate 79.87% to 81.70% Normal XP rise confirmed once. Each run 33/34 usable, one unknown; masked resume and helper retirement verified. No cross-watch progress, absolute XP, speedup or real gameplay notification claim. Next: persistent numeric recognition integration and further authorized field evidence.

## P08.09 / A2 / SA02 - continuous numeric watch without preview (2026-12-21)

- Commit d93c33a (missing task-ID prefix; not rewritten, no force push). Review number resolves one enabled exact-layout ocrNumber detector to a bounded analysis-only field crop that includes its anchors; Watch without preview starts one persistent local OCR worker per watch. Every frame is anchor-checked before inference; failed anchors count unknown without OCR. Frames are deduplicated by identity and throttled by the profile pollIntervalMs; duplicates cannot renew expiry; stale values expire to unknown. Typed CurrentNumber keeps source frame, capture time, score and inference time. Manual Read number waits for watch retirement. Hide/stop/pause retire the worker.
- Focused managed checks and full scripts/check.ps1 Release exited 0 (8/8; 130 Rust core, 157 shell, 48 Overview, 10 OCR worker checks). Fake worker: one process across readings, duplicate expiry, anchor-failure unknown, hide retirement. Local build/number-probe (real PP-OCRv6 Medium via ANALYZER_OCR_MODELS, synthetic 155 x 73 "12345" field, fake monitor, offscreen dispatcher): 10/10 read 12345 at score 1.00, one worker start (ready 1.7 s), first inference 796 ms (warm-up), then 12-23 ms; publication age 14-31 ms after warm-up; worker exit verified.
- Synthetic only: no game capture, no live numeric field calibrated. The A1 inventory found no numeric HP; candidates are minimap coordinates and the clock. Next: authorized live calibration of one numeric field, then A3 (qualified XP rises into a shared progression ledger with rate and Time to Level).

## P16.03/P16.04 / A3 - XP bar pace and Time to Level (2026-12-21)

- Commit e089263. Pure Rust bar_pace: confirmed-rise basis points per active hour plus paired Time to Level via time_to_level_seconds; additive analyzer_xp_bar_pace export (ABI.md). Managed BarPaceTracker counts active time only between consecutive fresh same-mode samples, gains only from confirmed rises, restarts its baseline on a drop. Five active minutes warm-up (not the P16.03 ten-second default: one discrete step over 17 s extrapolated to ~1000%/h). Bar-relative units only; no absolute XP, no level table. Overview pace/ETA tiles appended after existing indices; the evidence list intentionally keeps the latest eight rises (LiveBar.cs).
- Full scripts/check.ps1 Release exited 0 (8/8; 157 shell, 58 Overview checks); new pace checks failed under a deliberate mutation. Live build/watch-probe (18 s): 33/34 usable, one rise 47.00% to 48.84%, pace and ETA unavailable during warm-up. Live build/pace-probe (7 min, owner actively gaining XP): 756/816 usable, 60 unknown, 21 confirmed rises (13.27% to 22.44% across the last eight), first pace about 6 min in, 245-261%/h and 17-18 min to level, consistent with 77.56% remaining. No preview, masked resume, retirement verified.
- Per-watch only: no shared ledger, multiplicity reconciliation, cross-watch totals, rolling 60-second rate or chart. Next: A3 canonical observed-event ledger (P17.01/.06) and route confirmed XP rises through it.

## P17.01/P17.06 / A3 - canonical observed-event ledger (2026-12-21)

- Pure Rust ledger::reconcile plus additive analyzer_ledger_reconcile (ABI.md, 40-byte entry, 56-byte summary). Identity (source, sequence, kind) per signal: repeats are duplicates (first wins), equal amounts at different frames stay separate events; malformed, unknown-kind or decreasing-sequence entries rejected; gaps never change totals; baselines restart only the running total; totals saturate. Managed ObservedLedger: session-scoped, append-only, 65536-entry bound with explicit overflow; each watch gets its own source. BarPaceTracker now records confirmed rises, coverage gaps (break, time gap, mode switch) and rollover baselines in ShellViewModel.SessionLedger and derives its gain from the ledger. Behavior change: a drop is detected against the last fresh position even across unknown frames, so a rollover during a gap no longer mixes levels. An overflowed ledger reports no pace.
- scripts/check.ps1 -Only native,managed,desktop and full Release exited 0 (8/8; 157 shell, 66 Overview checks; 5 Rust ledger and 1 FFI test). Mutants without duplicate detection or baseline reset each failed 2 of 5 ledger tests.
- Synthetic only; no new live run, no level rollover observed live. Ledger is in-memory (no P19 persistence), one signal (bar basis points). Next: exact XP per kill from floating combat text (owner-reported live source; P16.02 explicit event gains) as a second ledger signal in XP units, calibrated on the live client; transient moving text needs per-event identity so one number seen over several frames counts once and two equal kills count twice.

## P33.08 / P16.04 / A3 - level experience reference pack (2026-12-21)

- game-data/packs/forever-progression-2026-12-21-v1.json: 59 per-level XP-to-next values (400 to 209,800; 4,084,700 total), corroborated_reference from three published tables that agree on every value; compatibility reference_only_until_build_review. New typed level_experience and level_experience_corroboration tables, builder import, read-only xp_to_next query and --xp-level CLI. Fixed the offline tools leaving SQLite connections open (`with sqlite3.connect()` commits but does not close), which made every reference test error on Windows temp cleanup; now closing() as in grinding_profiles.py.
- `python -I -m unittest discover -s game-data -p test_database.py` (UE-bundled Python 3.13.17, SQLite 3.50.4; no system Python on this host): 5/5 OK, previously 4 errors. Full build of all four packs and --xp-level 3 query succeeded. Checks: 59 strictly increasing rows, published cumulative checkpoints at 10/20/30/40/50/60, 118 corroborations, cap returns none, invalid level and unknown pack rejected. No application code changed.
- Not yet used at runtime: needs an observed (or explicitly user-entered, labelled) character level and a managed reference reader (P33.09). Live gates deferred by owner (not in game): verify one value against the XP bar tooltip; floating kill-XP text as an exact second ledger signal; Health and Mana bars (owner reports both visible for Hunters) as the next bar fields to calibrate. Next without game access: P33.09 managed pack reader for this table and a labelled absolute-XP Time to Level once the level is known.

## A3 - combat HUD discovery and detectors (2026-12-22)

**Discovery.** All 226 frames of four local recordings (two 3 s sessions from 2026-12-14, two 2 Hz kill bursts from 2026-12-22) were inspected and measured. Combat is the player portrait ring (red/gold), not the crossed swords (auto-attack, seen before combat). The target frame's name band gives hostile/neutral/friendly, its bar is replaced by Dead text, and its border shows presence. Health and mana are gradient bars without numbers. Damage dealt floats above the target in white (physical) and yellow (spells, ticks), enlarged for crits; damage taken shows on the portrait. Inventory and semantics: [Combat HUD](COMBAT_HUD.md).

**Implementation.** Profile kind `colorState` (Rust validation, schema, README). `HudPlan` reads named bar and state detectors from one crop; `find_numbers` finds digits-only floating numbers sharing the award blob code; the award tracker gained a value gate. ABI additions: analyzer_hud_prepare/read/release, analyzer_number_lines/advance. Managed: `HudReader`, `NumberTracks`, `CombatTracker` (fights, kills, damage, level changes, XP attribution) and `HudWatch` (alternating unit-frame and floating-text crops, OCR only when needed). User-local profile `hud-v1` holds the measured selectors.

**Evidence.** `hud_scan` over the recordings read every level and target name correctly. The replay fixture reproduces four kill fights with exact read damage (93, 119, 123, 79), crits, damage taken, seven session-A fights with four kills, and the level 1 to 2 change. Replay found and fixed three defects before commit: a thin "1" split from its number, a real number adopting an unread sparkle track (double count), and equal hits 1.9 s apart merging (life 2 s to 1.5 s). Not live-verified: the game was not running.

**Next.** Live probe with the game; wire HudWatch into Overview with a fight panel and alerts (low health, kill, level-up); record fights in the ledger.

## Handoff log template

- Date / task ID / branch or commit:
- State: TODO / IN PROGRESS / BLOCKED / DONE
- Changes and paths:
- Commands and observed results:
- Acceptance criteria evidence:
- Risks / skipped tests / blockers:
- Next unblocked task:

### 2026-12-21 review handoff (archived)

**2026-12-21 · P08.09 / P16 / P17 / P33.07 review.** [Source Audit](SOURCE_AUDIT.md#review-findings) records code locations, failure cases and proposed regression checks. Documentation synchronized with the implementation. All seven findings remain open. No application behavior or acceptance gate changed.

**Verification.** `python3 -I -m unittest discover -s game-data -p test_database.py -v` exited 0 (5/5, Python 3.12.16). The four-pack build and explicit progression query exited 0. Temporary malformed packs exposed validation gaps. Relative Markdown links and archived handoff preservation checked. Windows, Rust, WPF and gameplay checks were not repeated during this review.

**Next eligible work.** Follow the [active queue](MASTER_ROADMAP.md#immediate-queue--live-first). Recheck a real XP rise through notification delivery when authorized gameplay is available. Offline work can cover pace discontinuities, slow OCR, draft loss and pack validation before the managed reader.

### 2026-12-21 review fixes handoff (archived)

**2026-12-21 · review findings fixed offline.** All seven [review findings](SOURCE_AUDIT.md#review-findings) have code changes and regression checks (commits ce44da7 to eb1b988). Behavior changes: a single lower XP reading pauses pace instead of rebaselining; slow numeric OCR still publishes ordered fresh readings; unsaved calibration edits prompt Save / Discard / Cancel; the shell profile list follows the editor; malformed level-experience rows are rejected; the native DLL is a required build output.

**Verification.** Full `scripts/check.ps1` Release exited 0 (8/8; 165 shell, 75 Overview checks). `python -I -m unittest discover -s game-data -p test_database.py` exited 0 (8 tests, bundled Python 3.13.17). Disposable Debug and Release CMake builds regenerated a deleted DLL. No gameplay, interactive WPF dialog or Windows notification check was run.

**Next eligible work.** With game access: confirm a level rollover and an isolated low frame in gameplay, one level-experience value against the XP tooltip, floating kill XP, Health and Mana. Offline: P33.09 managed read-only lookup of the progression pack with labelled user-entered level, and rolling 60-second rates.

### 2026-12-21 managed reference read handoff (archived)

**2026-12-21 · P33.09 / P16.04 first managed reference read.** `LevelExperienceTable` reads the shipped progression pack JSON (copied to `reference/` in the desktop and test outputs) with the builder's validation; no network, cache or SQLite dependency. Overview adds an `XP to level` card after the pace cards for XP watches, labelled REFERENCE ESTIMATE: remaining XP, current / required and, once pace exists, approximate XP/h, from the measured bar, the reference requirement and a level the player types (`Your level`, session-only, not tied to a character). The card states that the table is not verified for this build. A confirmed bar restart clears the entered level instead of guessing the next one. Measured pace and Time to Level stay in bar units; no absolute EXP/hour is published as observed.

**Verification.** Full `scripts/check.ps1` Release exited 0 (8/8; 171 shell, 75 Overview, 26 reference checks). Reference checks: 59 rows summing to 4,084,700, level 3 provenance, cap, 15 malformed-row probes matching the Python suite, conversion arithmetic and card labels. Shell: no table, out-of-range level, cap, 75% of level 3 leaves about 350 XP, unconfirmed drop keeps the level, confirmed restart clears it. A mutant that keeps the level after a restart fails. The WPF level box was built, not exercised interactively.

**Next eligible work.** With game access: confirm one requirement against the XP tooltip (then the pack can be marked verified for the build), rollover and isolated low frames, floating kill XP, Health and Mana. Offline: rolling 60-second rate (P16.03) and an Activity entry for confirmed restarts.

## December 22 implementation checks

### A3 / P32.01–02 · Optional second XP field

Release scripts/check.ps1 exited 0 (8/8; 15 award and 48 HUD checks). Synthetic fields verified cross-region identity, grant and resize rejection, and one 114 XP ledger gain attributed to the closing fight. The 226-row HUD replay still passes. No new capture; live acceptance blocked offline. Next: compare award recovery and damage coverage with an explicitly reviewed second region; [limits](COMBAT_HUD.md#optional-second-xp-field-offline-2026-12-22).

### A3 / P17 · Combat dashboard

[Review combat](COMBAT_HUD.md#combat-in-overview-2026-12-22) now connects Overview to the HUD and primary award field. Release scripts/check.ps1 exited 0 (8/8; 178 shell, 49 HUD, 15 award checks). Synthetic frames exercised approval, one shared worker, 114 XP confirmed once, expiry and hide. The 226-row replay passed. A local offscreen WPF probe resolved all eight HUD detectors and laid out 11 tiles at widths 760 and 1180. No gameplay or capture. Next: verify end-to-end live timing, target swaps, missed damage and XP attribution; the optional secondary field remains outside this UI.

### A3 / P17.04–05 · Combat totals and fight comparison

[Settled combat statistics](COMBAT_HUD.md#settled-combat-statistics) passed scripts/check.ps1 -Configuration Release (exit 0, 8/8; 57 HUD checks). K2 replay: 212 dealt, 16 taken, two kills; 70 synthetic fights retained all totals after history eviction. Offscreen WPF at 760 and 1180 verified the chart panel collapsed before settlement, visible afterward with the expected series. No live capture. Next: verify attribution and missed hits during gameplay; low-health alert qualification remains independent offline work.

**2026-12-22 · P16.03 rolling recent pace.** Pure Rust `rolling_rate` (additive `analyzer_rolling_rate`, [ABI](ABI.md)) computes one trailing-window rate from covered spans and credited gains, with two labelled denominators: covered (active) time, and wall time since the window start with gaps included. `BarPaceTracker.Recent` keeps only a 15-minute working window of coverage and of the gains it appended to the ledger; totals stay in the ledger. Defaults: 60-second window and 10 seconds of covered time before a value, selectable up to 15 minutes. The window is clamped to the watch start or the last confirmed restart, so two levels never mix. A pending lower reading pauses it. An overflowed ledger, or coverage that aged out of the window, shows unavailable, never an old value. Overview appends a `Recent pace (60 s)` tile after the XP reference card (existing indices unchanged). Activity now records a confirmed bar restart (`XP bar restarted: a% to b% (level-up or reset)`) without counting it as a rise. The five-minute warm-up of the whole-watch Level pace is unchanged. The rolling rate remains bar-relative. The separate XP reference card can estimate XP/hour for a manually entered level.

**Verification.** Full `scripts/check.ps1` Release exited 0 (8/8; 173 shell, 86 Overview, 26 reference checks). Rust: window edges, scope clamp, active vs elapsed denominators, warm-up on covered time, aged-out coverage, measured zero, unordered/overlapping/future input, saturation, ABI layout and null/size/version checks. Managed: 1% in 30 s, a 10-second gap (7200 vs 6000 bp/h), a gain leaving the window, the 15-minute window, pending drop, restart scoping, overflow, tile labels and the shell Activity restart entry. A mutant without the level scope fails three checks. Not run live; the 15-minute chart (P32.03) is not drawn yet.

**Next eligible work.** With game access: confirm one requirement against the XP tooltip, rollover and isolated low frames (now visible in Activity), floating kill XP, Health and Mana, and watch Recent pace during real kills. Offline: P32.03 measured 15-minute recent-pace chart from the same tracker, then P16.04 session goals.

### A3 · Low health and mana warnings (P09/P11 slice)

[Low health and mana](COMBAT_HUD.md#low-health-and-mana-offline-2026-12-22) passed scripts/check.ps1 -Configuration Release. Two-frame confirmation, inclusive threshold, 5-point reset gap, latch across unknown frames, stale restart and 10 s forget are covered by synthetic checks; a mutant clearing the latch on unknown frames fails five. Shell test: two 20% unit frames through the real HUD plan produce one low-health alert, a LOW card and an Activity entry. Settings: threshold row, validation and ui.json round trip. No live capture. Next: observe a real low-health dip in gameplay and confirm Windows delivery.
