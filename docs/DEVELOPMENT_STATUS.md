# Development status

Reviewed on 2026-12-21 against [9ef6c39](https://github.com/simon-gros/AnalyzerII/commit/9ef6c39b07c3dd2011320912f3f8e9b9c8403f94). This page records implementation and evidence. The [Master Roadmap](MASTER_ROADMAP.md#immediate-queue--live-first) owns delivery order. The [implementation log](DEVELOPMENT_HISTORY.md#december-1421-implementation-log) preserves individual runs, limitations and earlier handoffs.

## 2026-12-22 ? A3 / P32.01?02 ? Optional second XP field

Release scripts/check.ps1 exited 0 (8/8; 15 award and 48 HUD checks). Synthetic fields verified cross-region identity, grant and resize rejection, and one 114 XP ledger gain attributed to the closing fight. The 226-row HUD replay still passes. No new capture; live acceptance blocked offline. Next: compare award recovery and damage coverage with an explicitly reviewed second region; [limits](COMBAT_HUD.md#optional-second-xp-field-offline-2026-12-22).

## 2026-12-22 ? A3 / P17 ? Combat dashboard

[Review combat](COMBAT_HUD.md#combat-in-overview-2026-12-22) now connects Overview to the HUD and primary award field. Release scripts/check.ps1 exited 0 (8/8; 178 shell, 49 HUD, 15 award checks). Synthetic frames exercised approval, one shared worker, 114 XP confirmed once, expiry and hide. The 226-row replay passed. A local offscreen WPF probe resolved all eight HUD detectors and laid out 11 tiles at widths 760 and 1180. No gameplay or capture. Next: verify end-to-end live timing, target swaps, missed damage and XP attribution; the optional secondary field remains outside this UI.

## 2026-12-22 - A3 - Low health and mana warnings (P09/P11 slice)

[Low health and mana](COMBAT_HUD.md#low-health-and-mana-offline-2026-12-22) passed scripts/check.ps1 -Configuration Release. Two-frame confirmation, inclusive threshold, 5-point reset gap, latch across unknown frames, stale restart and 10 s forget are covered by synthetic checks; a mutant clearing the latch on unknown frames fails five. Shell test: two 20% unit frames through the real HUD plan produce one low-health alert, a LOW card and an Activity entry. Settings: threshold row, validation and ui.json round trip. No live capture. Next: observe a real low-health dip in gameplay and confirm Windows delivery.

## 2026-12-22 - A3 / P17.04-.05 - Combat totals and fight comparison

[Settled combat statistics](COMBAT_HUD.md#settled-combat-statistics) passed scripts/check.ps1 -Configuration Release (exit 0, 8/8; 57 HUD checks). K2 replay: 212 dealt, 16 taken, two kills; 70 synthetic fights retained all totals after history eviction. Offscreen WPF at 760 and 1180 verified the chart panel collapsed before settlement, visible afterward with the expected series. No live capture. Next: verify attribution and missed hits during gameplay; low-health alert qualification remains independent offline work.

## Current checkpoint

| Capability | Evidence at this revision | Remaining work |
| --- | --- | --- |
| A1 · Field discovery | **Partially accepted.** Authorized gameplay showed both XP colours in separate observations, a normal XP rise and a full health bar. | Capture an in-game mode switch, health damage and recovery, mana changes and the remaining representative scenarios. |
| A2 · Continuous bar watch | **Live verified for specific transitions.** The prepared reader confirmed 79.87% → 81.70% once in a run with 33 of 34 usable frames. Overview displays coverage, age, rise count and the latest eight events. | Exercise the foreground dashboard, interruptions and repeated sessions. Measure resource use and end-to-end latency. |
| A2 · Numeric watch | **Tested on synthetic input.** One local Medium worker read 12345 on 10 of 10 fields. The monitor was simulated. | Calibrate a real field and test slow inference, expiry and recovery. |
| A2 · XP rise alerts | **Implemented and tested in parts.** Fake delivery covered policy. A separate silent test appeared in Windows notification history. | Verify an actual gameplay rise through Windows delivery, banner and Do Not Disturb behavior. Tray and activation remain open. |
| A3 ? Combat HUD | **Replay verified on four recordings (226 frames) and run live in two sessions** (four fights, four kills, hits both ways, levels and target names; see [Combat HUD](COMBAT_HUD.md#live-sessions-2026-12-22)). One native plan reads player health, mana and combat ring and the target frame; OCR reads levels and names; floating damage dealt and taken are tracked once each. | Kill XP attribution (unread or late awards live) and live acceptance of the new Overview panel. Nameplates, debuffs, error text and chat remain unread. |
| A3 · Pace and Time to Level | **Live verified for bar-relative pace.** A seven-minute run had 756/816 usable frames, 21 rises and an estimate of 17–18 active minutes. | Recheck after ledger integration. Confirm resets and measure exact XP independently. Rolling 60-second recent pace is tested offline (2026-12-22); the 15-minute chart remains. |
| A3 · Observed ledger | **Tested with synthetic events.** One signal records bar movement in basis points, gaps and baselines per watch. | Verify rollover in gameplay and reconcile repeated, equal-value awards. Gold, item quantities and persistence remain open. |
| A4 · Reference data | **Tested offline.** Four packs build and five Python tests pass. The progression pack contains 59 level requirements. | Reject malformed records, verify build compatibility, implement P33.09 managed reads and connect a qualified observation. |

**Evidence limits.** The recorded Windows Release check passed eight stages. The later independent review ran the Python suite only. No verified character attribution, full-domain acceptance or release is implied. Hosted CI remains unavailable under the billing waiver. Retain the current resolution and UI scale, local-only selectors and the owner decision against manual label review.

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
| P04.03 | DONE for recordings — profile ABI, editor, saved overrides and OCR preview. Unsaved-draft protection on profile changes remains open. |
| P04.04 | DONE - neutral tracked defaults (demo, demo-scaled, starter; all detectors disabled, enforced by test), user-local profiles via ProfileCatalog, editor New local profile |
| P04 gate | DONE for fixtures — see the [gate review](DEVELOPMENT_HISTORY.md#p04-gate-review-2026-12-14). Live field evidence is tracked under P08.08/.09. |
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
| P08.03 | DONE for shell navigation — 20 views, remembered profile, session controls and live status. Character selection awaits P34. |
| P08.04 | PARTIAL — idle, sample, replay and single-watch Overview, coverage, Activity and bar-relative pace. The multi-series earnings chart uses sample data. |
| P08.05 | IN PROGRESS - event log, sortable ability tiles, rolling health chart, party threat history, alert configuration and masked offline capture preview done; fishing panels pending P13 |
| P08.06 | PARTIAL — demo lifecycle and export, WGC monitoring, pause, stop, helper retirement and manual numeric preview. Tray and character integration remain open. |
| P08.07 | TODO — UI acceptance |
| P08.08 | PARTIAL — game inventory and XP evidence recorded. Representative corpus and further field transitions remain open. |
| P08.09 | PARTIAL — continuous single-field watches, shared dashboard, XP rises and alert routing. See current checkpoint for evidence limits. |
| P09 | PARTIAL — XP alert policy only. General rule evaluation and separate authorization boundary remain open. |
| P11 | PARTIAL — opt-in Windows XP sink, registration, mute, cooldown and silent test. Live delivery and tray remain open. |
| P12 | TODO — connectivity and relog recovery |
| P13 | TODO — fishing OCR and analytics |
| P14 | TODO — dynamic interface discovery |
| P15 | TODO — inventory, resources and supplies |
| P16 | PARTIAL — per-watch bar pace, estimated Time to Level and rolling 60-second recent pace (P16.03, bar-relative). Absolute XP, the 15-minute chart and goals remain open. |
| P17 | PARTIAL — bounded in-memory ledger and Rust reconciliation for XP bar rises. Explicit award, currency, loot and combat ingestion remain open. |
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
| P32 | PARTIAL — sample chart and live bar-relative tiles. Exact rolling rates, measured chart, selectable items and history remain open. |
| P33 | PARTIAL — P33.07 schema, builder and offline tests, P33.08 four curated packs. See [database findings](SOURCE_AUDIT.md#database-validation). P33.09 reader and live enrichment remain open. |
| P34 | TODO — disabled character selector in P08.03; launcher coordinator, identity verification and recovery absent |
| P35 | TODO — foundational evidence/knowledge contracts, persistence and transfer (start early); navigation/specification only |
| P36 | TODO — travel, exploration and service-stop assistance |
| P37 | TODO — trainer, rank, talent and proficiency assistance |
| P38 | TODO — reputation, supply contracts and trade-currency assistance |
| P39 | TODO — collections, watchlists and seasonal agenda |
| P40 | TODO — interaction explanations, recovery diary and activity briefing |
| P10 | TODO — release after all feature gates |

## Current handoff

**2026-12-22 ? P16.03 rolling recent pace.** Pure Rust `rolling_rate` (additive `analyzer_rolling_rate`, [ABI](ABI.md)) computes one trailing-window rate from covered spans and credited gains, with two labelled denominators: covered (active) time, and wall time since the window start with gaps included. `BarPaceTracker.Recent` keeps only a 15-minute working window of coverage and of the gains it appended to the ledger; totals stay in the ledger. Defaults: 60-second window and 10 seconds of covered time before a value, selectable up to 15 minutes. The window is clamped to the watch start or the last confirmed restart, so two levels never mix. A pending lower reading pauses it. An overflowed ledger, or coverage that aged out of the window, shows unavailable, never an old value. Overview appends a `Recent pace (60 s)` tile after the XP reference card (existing indices unchanged). Activity now records a confirmed bar restart (`XP bar restarted: a% to b% (level-up or reset)`) without counting it as a rise. The five-minute warm-up of the whole-watch Level pace is unchanged. All values remain bar-relative; no absolute EXP/hour is published.

**Verification.** Full `scripts/check.ps1` Release exited 0 (8/8; 173 shell, 86 Overview, 26 reference checks). Rust: window edges, scope clamp, active vs elapsed denominators, warm-up on covered time, aged-out coverage, measured zero, unordered/overlapping/future input, saturation, ABI layout and null/size/version checks. Managed: 1% in 30 s, a 10-second gap (7200 vs 6000 bp/h), a gain leaving the window, the 15-minute window, pending drop, restart scoping, overflow, tile labels and the shell Activity restart entry. A mutant without the level scope fails three checks. Not run live; the 15-minute chart (P32.03) is not drawn yet.

**Next eligible work.** With game access: confirm one requirement against the XP tooltip, rollover and isolated low frames (now visible in Activity), floating kill XP, Health and Mana, and watch Recent pace during real kills. Offline: P32.03 measured 15-minute recent-pace chart from the same tracker, then P16.04 session goals.

Keep this section short. Move completed handoffs and detailed test logs into [Development History](DEVELOPMENT_HISTORY.md).
