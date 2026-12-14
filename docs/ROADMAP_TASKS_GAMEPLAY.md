# Roadmap task catalog — Gameplay observations and analytical modules

**Requirements, not status or scheduling.** Read [Master Roadmap](MASTER_ROADMAP.md) for the sole active queue and dependency interpretation; [Development status](DEVELOPMENT_STATUS.md) for completion evidence. IDs and phase gates are preserved from the pre-consolidation roadmap. Read only the phase/subtask needed. A phase's dependency means the relevant capability for the selected slice, not all unrelated subtasks; final phase acceptance still requires its complete gate. Domain-specific specifications remain authoritative for field semantics.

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
- P16.04 Add session goals with positive finite targets, progress bars, remaining amount, ETA from a qualified recent rate, milestones, once-per-goal notification and clear measured/estimated labels. Do not present ETA when rate is zero or unsupported. Time to Level = (qualified current-level XP requirement − current-level XP) / the paired current rolling EXP/hour rate × 3600 seconds. Use one pure Rust calculation; freshness, coverage, scope and level rollover are validated upstream. Show unavailable for missing/stale/invalid inputs or zero rate; verified cap shows Max level. See [Earnings Dashboard](EARNINGS_DASHBOARD.md).
- P16.05 Dashboard Progression page, configurable metric selection, goal history, trend charts and local export; integrate with P19 historical comparisons.
- Gate: counter reset, missing values, exact zero, gain vs total, duplicate OCR lines, estimated-to-measured switch, bonuses, insufficient warm-up, changing goals, outage/resume and known fixture rates/ETA.

### P17 — Loot, currency and combat analytics

Dependencies: P03/P04, P01 events and P08; reuse P13 line deduplication and P15 observations. References: ClientAnalyzer desktop/Session.cs, rust/clientcore/src/chat.rs, rules.rs, text.rs and template.rs.

- P17.01 Generalize timestamp parsing, wrapped line joining, clipped-line filtering, normalization, count-sensitive deduplication and bounded history. Support timestamp rollover, scrollback, OCR variants, identical consecutive events and reconnect baseline. Extend event identity with session/source/sequence; preserve source provenance and uncertainty.
- P17.02 Build declarative event classifiers for named loot, item quantities, currency gained/spent where explicitly visible, completed activities, kills, deaths, and combat events such as damage dealt/received, healing, critical hits and encounter markers. Generic aggregators are reusable; target-specific event grammars and combat semantics must be newly calibrated and verified.
- P17.03 Separate named drops, observed inventory changes, item units, drop events, net observed currency changes and market value. Do not infer price, profit, kill attribution or damage/healing from unrelated indicators. Handle explicit units, signed amounts and overflow.
- P17.04 Maintain encounter boundaries from positive observable evidence; report duration, confirmed damage/healing totals, DPS/HPS, kills/hour, deaths, drops/kill and resource use when denominator and coverage are adequate. Indicate partial observation rather than claiming complete combat logs. Preserve interrupted encounters as interrupted.
- P17.05 Provide Loot & Currency and Combat Analytics dashboard views, searchable/filterable ledger, item quantities, rare/selected item alerts, rolling throughput and encounter comparisons; provide opt-in derived export without raw private messages.
- P17.06 Add grinding-profile session segments to the shared ledger; associate qualified target/location and observed kill/gain/drop evidence, separate attributable, session-wide and unknown events, preserve multiplicity and gaps. First manual grind example: level-3 Hunter, Juvenile Vuldren, Thendal Grove, goal level 4. See [Combat Profiles](COMBAT_PROFILES.md).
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
- P27.06 Implement an embedded Combat workspace with reusable versioned grinding profiles, exact NPC/zone/area references, suggested character context, manual selection and level/XP/gold/item/kill goals. Reuse P33 local reader, P17.06 and P16/P32 metrics; no external gameplay commands. First JSON seed and offline inspector added; managed integration and live acceptance pending.
- P27.07 Support user-local profile creation/revision, import/export, comparison of measured manual sessions and additional scoped enemy/area reference records throughout the game. Preserve reference/observed distinction, explicit selection and goal completion via P11; no automatic travel, target selection, combat or looting. Follow [Combat Profiles](COMBAT_PROFILES.md).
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
- P32.05 Provide live cards with Time to Level adjacent to EXP/hour, current/required XP, remaining XP and rate-window/time-basis labels, and sortable per-item ledger with total quantities, event counts, hourly rates and last observation; show gross/net currency separately where available. Persist opt-in derived time series and session summaries, support CSV/JSON export, historical comparison, replay and labeled synthetic demo data. Reuse shared event sources across fishing, professions, progression and loot views; no independent double counting.
- Gate: deterministic OCR/replay fixtures for all three metric families, exact denomination conversion, multiple quantities and identical drops, name ambiguity, zero vs missing, counter reset, reconnect, source overlap, rate window edges and time-mode transitions; synchronized chart axes, distinct series, item selection, accessible legend, unknown gaps, history round trip and resource bounds. Record actual Windows dashboard and OCR validation; no claim of live accuracy until measured.
