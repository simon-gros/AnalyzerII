# Development status

As of 2026-12-21. This is the active handoff and evidence index, not a roadmap. Use [Master Roadmap](MASTER_ROADMAP.md#immediate-queue--live-first) for the single active queue; task requirements are linked there. [Development History](DEVELOPMENT_HISTORY.md) retains the full previous handoffs, decisions and exact test output summaries.

## Current checkpoint

- Historical application-source baseline: [39bed4d](https://github.com/simon-gros/AnalyzerII/commit/39bed4d24f6925184b81f98cf53aebae45716c86), P08.06. Later work includes the OCR cancellation and spaced-recording fixes and the A1 bar reader below. Continuous gameplay analysis is not yet wired.
- Windows Release check (2026-12-21): all eight stages passed, including 128 Rust core tests and 18 managed profile ABI checks. Hosted CI unavailable (billing; owner waiver).
- Live evidence: one representative recorded game session with unreviewed agent labels; synthetic window tests are not additional game sessions. Explicit WGC window monitoring/manual numeric crop reading exist; general live event routing, actual notifications and verified character session remain open.
- Reference database: [Hunter pack](../game-data/README.md) (71 definitions, 277 rank/level records, 3 detailed spell records, 7 conflicts) and [starter-region pack](SKYBORNE_STARTER_DATA.md) (220 entities, 269 relations, 93 quests, 85 NPCs/targets, 36 sources). Schema/CLI and packs are committed; static integrity previously checked. Python/SQLite runtime tests were not independently executed; current-build compatibility and complete coverage are unverified. No managed runtime reader or external lookup service yet.
- Prior owner decisions: Windows only; do not investigate billing; no owner OCR label review or different game resolution/UI scale; more local recordings at current setup are available on request. Capture acceptance remains partial for additional DPI/multi-monitor and post-fix soak. Reference research may proceed without game access.

## Task and phase status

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
| P08.03 | DONE (shell scope) - grouped sidebar (20 views including the new planned Combat entry) with honest planned states, session bar, profile selector, disabled P34 character selector, remembered view/profile; live status waits for P08.06 session wiring |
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
| P27 | PARTIAL (offline profile seed/inspector only) — combat/companion live workspace, learning and simulation pending |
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

## Future handoff format

Append a short entry with date, task ID, commit/branch, implementation status and changed paths; commands and actual results; relevant acceptance evidence; limitations/blocked checks; next eligible queue item. Update the status row only when warranted. Move detailed logs to [Development History](DEVELOPMENT_HISTORY.md) when they exceed the needs of the next coding task. Do not append a second roadmap or repeat all prior results.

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
