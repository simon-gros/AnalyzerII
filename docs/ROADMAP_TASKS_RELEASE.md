# Roadmap task catalog — Reuse, research and final release

**Requirements, not status or scheduling.** Read [Master Roadmap](MASTER_ROADMAP.md) for the sole active queue and dependency interpretation; [Development status](DEVELOPMENT_STATUS.md) for completion evidence. IDs and phase gates are preserved from the pre-consolidation roadmap. Read only the phase/subtask needed. A phase's dependency means the relevant capability for the selected slice, not all unrelated subtasks; final phase acceptance still requires its complete gate. Domain-specific specifications remain authoritative for field semantics.

### P21 — Reusable cross-application engine and predecessor integration audit

Cross-cutting phase: start P21.01/P21.02 after P00, before detailed P01–P04 implementation; complete remaining work alongside relevant phases and before P10. Do not delay reusable foundational work until the numerical end of the roadmap.

- P21.01 Maintain docs/CROSS_GAME_REUSE.md as a source-to-destination inventory with reference revision, reuse class (adapt, independently reimplement, exclude), licensing/provenance, dependency, target-specific assumptions, integration task and test plan. Inspect actual source and upstream provenance, including code previously ported from other projects. No root license was visible at the inspected predecessor revision; owner must confirm applicable rights and third-party terms before copying/distributing code or models. Independent implementation remains possible.
- P21.02 Define shared boundaries: C++ native capture/replay library; Rust image/OCR/locator/typed-rule/event core; C# session analytics, notification, connectivity, persistence and UI components. Keep target identifiers, recognition patterns, geometry and thresholds in profile adapters and local configuration. Establish versioned contracts, capability discovery and reusable synthetic fixtures.
- P21.03 Adapt generic rule family inventory, overflow, item count, stack, frame/idle change, presence, activity, OCR matching, loot, counter, supply, item drop, timer, gauge, percent and total. Audit actual semantics against predecessor rules.rs/profile.rs; retain type-safe values, configurable hold/cooldown/hysteresis, bounded regex processing, missing-value handling, per-rule state, declarative template rendering and profile validation. Rules emit observations and alerts/recommendations; separate side effects as P09 specifies.
- P21.04 Reuse or independently reproduce OCR parsing helpers, image primitives, count-based chat dedup, panel search, region-health checks, bounded event transport, worker cancellation/session generation, diagnostics CLI and benchmark/fixture techniques. Avoid wholesale imports of target-specific code, assets, launch/login constants or unrelated interaction routines.
- P21.05 Establish modular CMake targets, Cargo crates/modules and .NET class libraries with explicit dependency direction and ownership. Prefer reusable libraries within AnalyzerII first; a standalone shared repository/package or migration of ClientAnalyzer requires separate owner approval. Do not modify the predecessor repository in this task.
- P21.06 Build at least two distinct synthetic profiles with different layouts and activity vocabularies sharing the same core; run identical ABI, rule, replay, diagnostics and UI contract tests. Audit dependencies and version compatibility (keep .NET 11 baseline unless approved change), model licensing, documentation, release packaging and portability.
- Gate: source audit recorded; no target-specific constants in shared layers; two independently configured synthetic profiles operate without source changes; shared modules have deterministic regression coverage, versioned interfaces and explicit reuse provenance; no unauthorized source/model redistribution or changes to the predecessor repository.

### P30 — Educational research, reproducibility and documentation

Cross-cutting: start with P01 and P21. Dependencies for final gate: all supported features. See docs/PURPOSE_AND_SCOPE.md and docs/RESEARCH_APPLICATIONS.md.

- P30.01 Document experiment design: question, observable inputs, hypothesis, ground truth, confidence, metrics, limitations and reproducible commands. Provide beginner-friendly C++ capture, Rust OCR/rule and C# visualization examples from synthetic fixtures.
- P30.02 Provide offline experiment catalog: parsing reordered fields, invalid/zero measurements, deduplication, alternate layouts, image degradation, state transitions, rate estimation, synthetic combat, networking failure and dashboard visualization. Use deterministic virtual time and expected outputs.
- P30.03 Provide data provenance, benchmark methodology, fixture authoring and privacy guidance. Keep training/test separation, report precision/recall, coverage and latency with denominators; publish no private recordings or proprietary assets without permission.
- P30.04 Explain clearly which behavior is implemented, simulated, planned or authorized in each module and release. Educational purpose describes actual reproducible learning features, not an exemption from applicable rules or a claim that external actions are harmless. Keep target-neutral terminology for portability, not concealment of behavior. Review external integration permissions before enabling any.
- P30.05 Produce educational walkthroughs and repeatable demo sessions, with annotated metrics, failure cases and expected outputs. Offline labs must work without external accounts, target application, real actions or network probes.
- Gate: at least one reproducible experiment per core layer and domain group; documented expected outputs, tests and measured limitations; clear simulation labels; no unverified compliance, accuracy or implementation claims.

### P10 — Performance, reliability and release

P10 final acceptance depends on P00–P09 and P11–P40; phase IDs are stable. P36–P40 extend the existing sequence before final release rather than renumbering tasks. P21/P30/P35 support each delivery slice through the minimum relevant shared interfaces, provenance and evidence. Full phase gates remain required for final release; internal milestones and focused commits do not require completing unrelated phases.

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
| Combat learning and companions | P27 | Retrospective timeline, pet fixtures and deterministic simulator; versioned grinding profiles, exact NPC/area resolution, measured manual grind and goal/segment reconciliation |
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
