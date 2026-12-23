# Development status

The [December 22 audit](AUDIT_2026-12-22.md) covers [cb1370e](https://github.com/simon-gros/AnalyzerII/commit/cb1370ef87aae8dc8ae91ce9595b6c1426aa979a). All eight engineering findings have [offline fixes and regressions](AUDIT_2026-12-22.md#resolution-status); gameplay confirmation remains open. The checkpoint also includes the subsequent [resource alert update](https://github.com/simon-gros/AnalyzerII/commit/11ff2a6cd32b5d718642a19193f9367537cf9c6e). The [December 21 review](SOURCE_AUDIT.md#review-findings) records seven earlier offline fixes. See the [Master Roadmap](MASTER_ROADMAP.md#immediate-queue--live-first) for delivery order and [Development History](DEVELOPMENT_HISTORY.md#december-22-implementation-checks) for the individual runs.

## Current checkpoint

| Capability | Evidence at this revision | Remaining work |
| --- | --- | --- |
| A1 · Field discovery | **Partially accepted.** Both XP colours were observed separately. A [live HUD probe](COMBAT_HUD.md#live-sessions-2026-12-22) saw health drop and recover and mana fall during casts. | Capture an in-game XP mode switch and outstanding representative scenarios. Exercise the draft guard interactively. |
| A2 · Continuous bar watch | **Live verified for specific transitions.** The prepared reader confirmed 79.87% → 81.70% once in a run with 33 of 34 usable frames. Overview displays coverage, age, rise count and the latest eight events. | Exercise the foreground dashboard, interruptions and repeated sessions. Measure resource use and end-to-end latency. |
| A2 · Numeric watch | **Tested offline.** Medium read ten synthetic fields. A fake worker with 750 ms inference and 500 ms offers published ordered answers with a 2 s lifetime. | Test a calibrated numeric field in gameplay, including slow inference, expiry and recovery. |
| A2 · XP rise alerts | **Tested in parts.** Policy used fake delivery. A silent test appeared in Windows notification history. | A rebound to a credited position no longer alerts (offline). Verify real gameplay delivery, banners and Do Not Disturb. Tray and activation remain open. |
| A3 · Combat HUD | **Reader tested live.** Four recordings (226 frames) and two [live probes](COMBAT_HUD.md#live-sessions-2026-12-22). XP was attributed in one of four fights. | Check target swaps, gaps and late XP. Separate detection, OCR, confirmation, ledger and attribution losses. |
| A3 · Combat in Overview | **Tested offline.** Reviewed unit and primary floating-text crops, shared OCR, 11 tiles, watch totals and a chart of up to 12 settled fights. | Run the integrated panel in gameplay. Check simultaneous critical hits and rapid fights. The optional second XP field is outside the UI. |
| A3 · [Resource alerts](COMBAT_HUD.md#low-health-and-mana-offline-2026-12-22) | **Tested offline.** Two synthetic 20% health frames triggered one alert, a LOW card and Activity. Thresholds, cooldowns and recovery have regression checks. | Verify real health and mana transitions, regeneration, empty bars and Windows delivery. |
| A3 · Pace and Time to Level | **Live verified for bar-relative pace.** A seven-minute run had 756/816 usable frames, 21 rises and an estimate of 17–18 active minutes. | Recheck after ledger integration. Confirm resets and measure exact XP independently. Rolling 60-second recent pace and the [per-minute chart](EARNINGS_DASHBOARD.md#current-implementation) over the last 15 minutes are tested offline (2026-12-22). |
| A3 · Observed ledger | **Tested offline.** The session ledger reconciles bar gains and combat awards by watch. Each confirmed award has its own identity; fights receive only uniquely attributable XP. | Measure award coverage in gameplay. Gold, item quantities and persistence remain open. |
| A4 · Reference data | **Tested offline.** Four packs build and nine Python tests pass; malformed ranks are rejected. The desktop reads 59 XP requirements and estimates remaining XP and XP/hour for an entered level. | Verify the progression table against the game build and connect qualified observations to local reference results. |

**Evidence limits.** The recorded Windows Release check passed eight stages. The independent audit ran the Python suite and portable C++ frame, snapshot and replay tests on Linux. It did not repeat the Windows build, Rust or managed tests, OCR or gameplay checks. Hosted CI remains waived. A separate [managed job dependency](AUDIT_2026-12-22.md#8-the-managed-ci-job-lacks-a-required-native-dependency) remains unresolved. Character attribution and release acceptance remain open. Retain the current resolution, UI scale, local-only selectors and the owner decision against manual label review.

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
| P04.03 | DONE for recordings — profile ABI, editor, saved overrides, OCR preview and Save / Discard / Cancel guard. Interactive prompt verification remains open. |
| P04.04 | DONE — disabled tracked defaults, local profile creation and shell list refresh after editor changes. Changed calibration requires a fresh review. |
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
| P08.04 | PARTIAL — idle, sample, replay and live Overview with Activity, pace, estimates and combat summaries. The multi-series earnings chart uses sample data. |
| P08.05 | IN PROGRESS - event log, sortable ability tiles, rolling health chart, party threat history, alert configuration and masked offline capture preview done; fishing panels pending P13 |
| P08.06 | PARTIAL — demo lifecycle and export, WGC monitoring, pause, stop, helper retirement and manual numeric preview. Tray and character integration remain open. |
| P08.07 | TODO — UI acceptance |
| P08.08 | PARTIAL — game inventory and XP evidence recorded. Representative corpus and further field transitions remain open. |
| P08.09 | PARTIAL — one approved bar, numeric or combat watch at a time, shared dashboard, XP rises and alert routing. |
| P09 | PARTIAL — XP rise and low health/mana rules. General rule evaluation and separate authorization boundary remain open. |
| P11 | PARTIAL — Windows alerts for XP and low resources, registration, mute, cooldown and silent test. Live delivery and tray remain open. |
| P12 | TODO — connectivity and relog recovery |
| P13 | PARTIAL — [calibration and offline catch recognizer](FISHING.md) against one recorded session (6 of 6 catches). Overview watch tested offline; live run from the app and notifications remain open. |
| P14 | TODO — dynamic interface discovery |
| P15 | TODO — inventory, resources and supplies |
| P16 | PARTIAL — level pace, Time to Level, rolling 60-second bar pace and reference conversion. Measured XP/hour and goals remain open; the bar-relative 15-minute chart is tested offline. |
| P17 | PARTIAL — cached bar reconciliation, floating awards, fight tracker, settled totals and damage comparison. Live award coverage, currency and loot remain open. |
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
| P32 | PARTIAL — bar-relative tiles, sample earnings chart and floating XP recognition. Award-based rates, measured earnings chart, selectable items and history remain open. |
| P33 | PARTIAL — four packs, offline builder, progression validation and P33.09 managed JSON progression reader. Hunter rank validation, general lookup and live enrichment remain open. |
| P34 | TODO — disabled character selector in P08.03; launcher coordinator, identity verification and recovery absent |
| P35 | TODO — foundational evidence/knowledge contracts, persistence and transfer (start early); navigation/specification only |
| P36 | TODO — travel, exploration and service-stop assistance |
| P37 | TODO — trainer, rank, talent and proficiency assistance |
| P38 | TODO — reputation, supply contracts and trade-currency assistance |
| P39 | TODO — collections, watchlists and seasonal agenda |
| P40 | TODO — interaction explanations, recovery diary and activity briefing |
| P10 | TODO — release after all feature gates |

## Current handoff

**December 23 · Fishing in Overview (P13.04).** **Review fishing** proposes the chat and cast-bar fields; an approved watch shows Catches, Catches per hour, Since last catch, Fishing skill, Other loot and Unread chat lines, with catches in Activity ([details](FISHING.md#fishing-in-overview-2026-12-23)). The watch polls the cast bar first, found when a catch right after approval was counted as plain loot. Shell test with a fake OCR worker; not yet run against the game from the app.

**December 23 · Fishing live watch (P13.02-.03).** `analyzer_fishing_step` and a managed `FishingWatch` (chat and cast-bar crops, colour line finder, shared OCR worker) replay all 60 recorded frames with real OCR to the same 6 catches and skill 7, with the cast bar seen on 38 fishing frames. Corrected the cast-bar calibration, which had been measured on a scaled preview. Not yet in the shell UI.

**December 23 · Fishing (P13.01-.03, .05).** [Fishing](FISHING.md): one 3-minute authorized recording calibrated the chat and cast-bar regions locally; OCR read every catch, crafting and skill-up line exactly. A pure Rust recognizer (`analyzer_core::fishing`) classifies lines, deduplicates by alignment with seen history and separates catches from plain loot; it finds exactly the 6 recorded catches in order. Fixture `tests/fixtures/fishing/chat_rows.tsv` keeps only loot, crafting and skill-up text. Next: live chat and cast-bar reading, a Fishing card in Overview, and a live session with mob loot mixed in.

**December 23 · Live session 4.** [Results](COMBAT_HUD.md#live-session-4-2026-12-23): low health (3x) and low mana (1x) entered and recovered correctly in gameplay; 17 of 17 confirmed awards reached their fight; losses were one unseen death and one unconfirmed award. Unread damage is inflated by non-damage digits (icon box above the nameplate) and by numbers drawn behind a distant nameplate. The player level badge read blank all run. Next: exclude nameplate icon and level-box digits from damage candidates; diagnose the blank level badge; consider confirming an award from one high-confidence read when it is the only text in the field.

**December 23 · Live session 3 (A3 combat, P17, P32).** A 10-minute live probe after the audit fixes ([results](COMBAT_HUD.md#live-session-3-2026-12-23-after-the-audit-fixes)): 9 awards confirmed and none lost through ledger or attribution; kill XP reached its fight in 7 of 7 kills (1 of 4 before); 2 out-of-combat awards stayed session-only. Fixed a misread boss name sticking to its fight. Next: diagnose unread damage numbers (save floating-text crops for unread tracks), and a live run that drops below 30% health, levels up, double-pulls and retargets after a kill.

**December 22 · Recent pace by minute (P32.03 slice, P16.03).** An XP bar watch now shows a **Recent pace by minute** panel: the existing Rust rolling rate evaluated at each completed minute from coverage and gains clipped to that minute, the last 15 minutes, per active and per elapsed hour on one scale, gaps never zero ([details](EARNINGS_DASHBOARD.md#current-implementation)). The chart object is reused until a minute completes. Release check 8/8; mutants (unclipped future coverage, failed minutes drawn as zero) each fail; an offscreen WPF probe showed the panel at 1180 and 760 px and collapsed without a chart. Not run in gameplay. Open in P32.03: a 1/5/15-minute window selector, gold and drops series (no observations yet) and measured XP/hour from awards.

**December 22 · Opt-in local combat history (P19.04 slice, owner decision C).** [Local combat history](COMBAT_HUD.md#local-combat-history-opt-in-2026-12-22) saves each finished live combat watch with a player-typed character label, always marked unverified, behind an off-by-default Settings switch with open-folder and delete controls. The owner chose this over waiting for P34; [Learning Curve](LEARNING_CURVE.md#learning-from-a-prediction) records that these records are excluded from learning until verified. Release check 8/8; mutants (label read at stop, damaged file treated as empty) each fail. Not run interactively: the Settings card and label box compile but were not inspected on screen. Open: a history view (P19.05), export, schema migration when v2 is needed, and P34 verification or regrouping of labelled records.

**December 22 · Watch close-out (P17.04, P19 groundwork).** [Stopping a watch](COMBAT_HUD.md#stopping-a-watch-offline-2026-12-22) now closes HUD, award and fight state once in the old scope: unconfirmed awards end as unread, an open fight as stopped and partial, and the result is kept as `LastCombatWatch` without republishing Overview. A full session ledger marks XP read as incomplete. Release check 8/8; mutants (no close-out on exit, End skipping awards, ignored ledger-full flag) each fail. No gameplay run and no persistence yet. Next offline: persist `LastCombatWatch` locally once P34 identity and opt-in rules are settled, or the P32.03 15-minute recent-pace chart.

**December 22 · Level baseline (P17.04, P35.01, P09/P11).** No audit newer than [December 22](AUDIT_2026-12-22.md) exists on GitHub; this continues the [gameplay review](PROACTIVE_GAMEPLAY_REVIEW.md) regression "start at level 4, or observe 3 → 4 twice". The first badge is a baseline, a reread never repeats a milestone, and a gap in player-frame view rebases instead of claiming a level-up. Combat now consumes level events once into Activity and an optional **Level reached** alert ([details](COMBAT_HUD.md#levels-reached-offline-2026-12-22)). Release check 8/8; three mutants (baseline as milestone, comparing with the current instead of the highest level, no gap rule) each fail. No gameplay run. Next offline: finalize HUD and award state once on stop before any history is persisted; mark combat totals incomplete on ledger overflow.

**December 22 · Audit fixes (P17.01/.04, P32.01–.02, P16.03/P08.09, P33.07, P00).** Eight findings fixed in six commits from [1b378b2](https://github.com/simon-gros/AnalyzerII/commit/1b378b2) to [b839677](https://github.com/simon-gros/AnalyzerII/commit/b839677); see the [resolution table](AUDIT_2026-12-22.md#resolution-status). `scripts/check.ps1 -Configuration Release` passed 8/8 and the Python suite passed 9 tests. Each fix has a mutant that fails its regression. The recorded K1, K2, A and B replays are unchanged, including the one-second death blink that first broke kill continuity. No gameplay run. Next with game access: record visible awards, readable amounts, confirmations, session-ledger gains and fight assignments separately. Next offline: a level baseline on watch entry (the first badge is not a level-up) and consuming HUD events once in the shell for milestones.

**December 22 · P08.09, P16, P17, P32 and P33.07.** [Audit and regression cases](AUDIT_2026-12-22.md) recorded. All eight database tests passed. Four additional malformed Hunter imports were accepted on temporary copies. Portable C++ frame, snapshot and replay tests exited 0. Documentation only. The Markdown link scan and `git diff --cached --check` exited 0. The Python suite passed again with `python -B -m unittest discover -s game-data -p test_database.py`.

**December 22 · P08.09, P17, P30, P34 and P35.** The [gameplay review](PROACTIVE_GAMEPLAY_REVIEW.md) and [mechanics study](RESEARCH_APPLICATIONS.md#proactive-gameplay-studies) define the evidence required in A2–A4. Static inspection found that the Overview combat loop awaits HUD processing and uses tracker state without consuming its returned event list. The first level event can have an unknown previous value. Preserve this distinction before adding milestone rules. Documentation only. The Markdown link and table checks and `git diff --cached --check` exited 0. No implementation gate changed. Windows and live gameplay verification remain pending.

**December 22 · P08.09, P16, P17 and P35.** The [README](../README.md) separates live results, offline checks and planned studies. Repaired two unescaped ampersands in the dashboard SVG. SVG parsing, Markdown link and table checks, `git diff --cached --check`, the offline database build and the `--level 4` Hunter query exited 0. No new Windows or gameplay run. Existing gates remain open.

For the next eligible [roadmap item](MASTER_ROADMAP.md#immediate-queue--live-first), retain the live checks above. The first offline A3 regressions should cover distinct awards first seen together and awards confirmed out of order. Require both gains and one session total without counting repeated observations.
