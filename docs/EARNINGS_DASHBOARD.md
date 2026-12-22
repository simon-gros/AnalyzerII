# Earnings Dashboard — EXP, gold and individual drops per hour

## Current implementation

Overview distinguishes bar movement, reference estimates and observed awards. Each watch has its own measurement scope.

| Display | Inputs and timing | Interpretation |
| --- | --- | --- |
| Level pace and Time to Level | Confirmed XP bar gains and five accumulated active minutes since the last baseline | Percentage points of the current level per active hour and active time remaining. At 60% fill and 10 percentage points per hour, four active hours remain. A missing position hides the estimate. |
| Recent pace (60 s) | At least ten covered seconds in the trailing minute, limited to this watch and level | Shows the rate per covered hour and the rate per elapsed hour including gaps. The tracker supports windows up to 15 minutes. The measured 15-minute chart remains open. |
| XP to level | Fresh bar fill, a level entered by the player and the [progression table](GAME_DATABASE.md#progression-reference) | Estimates remaining XP and, when pace is available, XP/hour. At level 3, 75% of a 1,400 XP requirement leaves about 350 XP. Current-build compatibility is unverified. |
| Combat XP | Confirmed floating text attributed to a fight by the [combat watch](COMBAT_HUD.md#settled-combat-statistics) | Partial observed awards only. Missing XP is unknown. The earnings chart still uses sample data. |

A gap or mode change interrupts rise confirmation. Time across that boundary is excluded. A lower reading suspends pace. Three consecutive non-decreasing readings below the trusted position confirm a restart, including after a gap. A further decline starts the check again. A return to the trusted position cancels the pending drop. Only progress above the credited high counts toward pace. A confirmed restart clears the entered level and adds an Activity entry. Ledger overflow suppresses pace.

The [December 22 audit](AUDIT_2026-12-22.md#high-priority) describes a rebound that can still produce an Activity row and alert without a credited gain. Award reconciliation and live coverage remain open. Keep reference estimates separate from measured EXP/hour. Gold, named drops, persistent history and a measured multi-series chart remain planned.

## Data acquisition

Use user-authorized visible regions and calibrated OCR to recognize explicit EXP gains, gold receipts (including smaller denominations), and named item-drop messages with quantities. When a supported visible cumulative panel is read, derive qualified deltas against a baseline and reconcile them with event observations; never sum two representations of the same gain. Inventory changes alone cannot establish the identity or origin of a drop. Classify currency receipts, expenditures, and balance changes separately. Default Gold/hour means observed gross receipts, not profit or estimated market value. Convert explicit denominations into exact smallest-unit integers (locally configured conversion factors, e.g. 100 copper per silver and 100 silver per gold if verified); convert to decimal gold only for presentation. Unknown amount or item identity stays unknown. Preserve optional source event time and monotonic observation time, confidence and quality. Re-prime visible history on start/reconnect and reset baselines on counter or layout change; preserve earned session totals.

## Rate semantics

Rate = confirmed gain in the specified window / eligible seconds in that window × 3600. The numerator and denominator must refer to the same scope. Track EXP/hour, gross gold/hour, aggregate drop events/hour, known units/hour and per-item units/hour separately. Optional per-item drop events/hour and net gold/hour have separate labels. For a known item with unreadable quantity, record the event but mark units incomplete; do not assume one. Default rolling window: 60 seconds, 10 seconds minimum valid warm-up, chart history 15 minutes; offer 1/5/15 minute rolling windows, configurable chart span, and whole-session summary. Use elapsed or active-time denominator as explicitly selected, report interruption/coverage, avoid invented zero readings, and do not bridge unknown segments. All series share the same sampling clock and timestamps; retain independent quality and source coverage. Preserve valid zero when coverage establishes no gains. Use bounded buffers and efficient incremental aggregators; no unbounded per-frame history.

## Time to Level (P16.04 / P32)

Use the qualified current-level XP snapshot and the same displayed, qualified current rolling EXP/hour rate (default 60 seconds; minimum 10 seconds valid warm-up). Remaining XP = required XP for the current level minus current XP within that level. ETA seconds = remaining XP / EXP/hour × 3600. Example: 1,200 of 3,000 XP at 3,600 XP/h leaves 1,800 XP and 30 minutes. Example numbers are illustrative, not game progression facts.

This is a forecast at the current pace, not a countdown or guaranteed finish. Recompute on accepted XP/rate changes; show the same rate window and time basis as the paired card (active-time ETA is remaining active time, not wall-clock). Both inputs must be fresh, qualified, compatible in character/session scope and progression generation; do not combine an old-level threshold with new-level XP. Use an actual qualified XP panel or verified compatible threshold; no assumed XP table. At level-up or reset, invalidate the old pair and re-prime against the next level. Reuse the rolling rate only if still qualified and relevant to the selected scope. On pause, capture loss or insufficient coverage, display unavailable; a zero, negative, nonfinite or missing rate cannot produce a finite ETA. At level cap show "Max level" only when verified. A full/invalid XP bar awaiting transition has no ETA. Profile-specific rates may supply a separate clearly labeled forecast, never silently replace the global paired rate. Quest reward spikes may make the estimate volatile; no invented smoothing beyond the selected rolling window.

The pure Rust arithmetic helper `progression::time_to_level_seconds` accepts already qualified same-scope inputs and returns an optional finite duration; qualification and source freshness belong to the existing observation/rate pipeline. Display a readable approximate duration (e.g. 30 min or 1 h 15 min), not a precise clock promise; round for presentation only. Reuse the result in Overview, Progression, Earnings & Drops and Combat; no separate timer/ledger. Replay/sample estimates retain their provenance. Tests: normal and fractional durations, zero/missing/nonfinite rate, invalid progress, level rollover, cap, pause/gaps, scope mismatch and time basis.

## Dashboard layout

Overview contains a prominent Earnings & Drops multicolored, layered **line** chart and adjacent cards for EXP/hour and Time to Level (estimated), followed by Gold/hour and Drops/hour. Show current/required XP and remaining XP near the estimate. Expanded view adds all named items, total EXP, received gold, optional net gold, counts, units, rates and observation confidence. Chart uses synchronized time axis and separate labeled unit scales, not a stacked total of incompatible units. Defaults: blue EXP, amber gold, green aggregate drops. Selected named item series receive stable distinct accessible color/style pairs (e.g. violet, cyan, coral). Toggle each via legend; search/pin individual items, select events or units mode, choose window/time mode, inspect exact values at synchronized crosshair, zoom and pan. Offer normalized comparison mode with explicit baseline and unavailable handling for zero baseline, plus synchronized small multiples when too many axes obscure interpretation. Show unknown/stale spans as gaps, estimates dashed, replay/demo clearly labeled. Cap simultaneously visible named item lines (initial eight, configurable within documented performance bounds); all observed items remain in ledger. Use responsive WPF/MVVM with accessible labels, keyboard control, contrast and non-color line styles. No need to wait for other optional domain modules before integrating the first functional chart.

## Reference enrichment

P33 adds edition-specific metadata and source-linked tips to the item ledger and graph tooltips: quality, source-specific drop chances, sample size, known item stats and acquisition context. External data never changes observed rates or gold totals. Stable item graph colors remain independent of quality tier. See [Reference Data](REFERENCE_DATA.md) for access policy, provenance, matching, probability interpretation and offline fallback.

## Storage and review

Use P19 opt-in derived history, versioned units, time mode, window and coverage metadata, session/profile identity, item stable ID and display label. CSV/JSON export contains timestamped rates, totals and quality, not raw private chat or screenshots by default. Keep replay/demo separate from live history; retain individual-item series, searchable history and comparable session filters. Link to the shared progression, loot/currency, fishing and profession ledgers.

## Acceptance examples

A complete 60-second valid observation window containing 2,000 EXP, 0.8 gold, three named drop events (two of item A for three total units and one item B for two units) yields 120,000 EXP/h, 48 gold/h, 180 drop events/h, 300 known units/h, A 180 units/h, B 120 units/h. Duplicate appearances of the same OCR event must not alter results; a truly repeated identical event must count separately. Verify unknown quantity, currency receipt/spend/net distinction, explicit zero, missing panel, truncated text, denomination OCR confusion, counter reset, re-entry, multiple sources and differing time coverage. Validate chart series alignment, scales, toggles, item selection, colors/styles, labels, gaps, zoom, export round trip, bounded memory and accessibility. Run synthetic tests first, then authorized actual capture tests; record results and limitations. No unsupported live values or invented estimates.

## Live-first acceptance

The first production chart must be fed by continuously observed gameplay events through the shared ledger, not the sample chart or manually read numeric snapshots. Verify actual EXP, gold and named drop events in repeated authorized sessions, including duplicate messages, panel changes, gaps and recovery; display coverage and measure event-to-chart latency. Reference sheets enrich qualified observed identities asynchronously. Notify the player of configured, qualified milestones without conflating reference estimates with measured earnings. Synthetic rate fixtures remain regression tools.

## Ontology-driven activity dimensions

Use shared typed currency, loot, skill, reputation and activity events. Distinguish gold from trade/reward currencies and rank/account points. Compare manual activity segments (questing, gathering, fishing, instance or travel) only with known scope and coverage; do not aggregate different units or infer gains from reference rewards. See UC05/UC06/UC08/UC28/UC30 in GAMEPLAY_USE_CASES.md.
