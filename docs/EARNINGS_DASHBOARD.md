# Earnings Dashboard — EXP, gold and individual drops per hour

Status: planned (P32). This module consolidates P16 progression, P17 loot/currency and P19 historical statistics into a shared OCR-driven time-series dashboard. It follows ClientAnalyzer's rolling rate and loot-ledger methodology and uses AnalyzerII's common capture, recognition and event pipeline.

Implementation checkpoint (2026-12-14, P08.04–P08.06): partial presentation foundation. `Overview.Sample` and `RateChartView` render explicitly synthetic EXP/hour, gold/hour and aggregate drops/hour series on independent scales with gaps, legend toggles and keyboard readout. No measured OCR earnings, selectable individual-item series, exact ledger/rate aggregation or earnings persistence is implemented. The manual numeric preview does not feed this chart. P16/P17/P19 and P32 acceptance remain open.

## Data acquisition

Use user-authorized visible regions and calibrated OCR to recognize explicit EXP gains, gold receipts (including smaller denominations), and named item-drop messages with quantities. When a supported visible cumulative panel is read, derive qualified deltas against a baseline and reconcile them with event observations; never sum two representations of the same gain. Inventory changes alone cannot establish the identity or origin of a drop. Classify currency receipts, expenditures, and balance changes separately. Default Gold/hour means observed gross receipts, not profit or estimated market value. Convert explicit denominations into exact smallest-unit integers (locally configured conversion factors, e.g. 100 copper per silver and 100 silver per gold if verified); convert to decimal gold only for presentation. Unknown amount or item identity stays unknown. Preserve optional source event time and monotonic observation time, confidence and quality. Re-prime visible history on start/reconnect and reset baselines on counter or layout change; preserve earned session totals.

## Rate semantics

Rate = confirmed gain in the specified window / eligible seconds in that window × 3600. The numerator and denominator must refer to the same scope. Track EXP/hour, gross gold/hour, aggregate drop events/hour, known units/hour and per-item units/hour separately. Optional per-item drop events/hour and net gold/hour have separate labels. For a known item with unreadable quantity, record the event but mark units incomplete; do not assume one. Default rolling window: 60 seconds, 10 seconds minimum valid warm-up, chart history 15 minutes; offer 1/5/15 minute rolling windows, configurable chart span, and whole-session summary. Use elapsed or active-time denominator as explicitly selected, report interruption/coverage, avoid invented zero readings, and do not bridge unknown segments. All series share the same sampling clock and timestamps; retain independent quality and source coverage. Preserve valid zero when coverage establishes no gains. Use bounded buffers and efficient incremental aggregators; no unbounded per-frame history.

## Dashboard layout

Overview contains a prominent Earnings & Drops multicolored, layered **line** chart and cards for EXP/hour, Gold/hour and Drops/hour. Expanded view adds all named items, total EXP, received gold, optional net gold, counts, units, rates and observation confidence. Chart uses synchronized time axis and separate labeled unit scales, not a stacked total of incompatible units. Defaults: blue EXP, amber gold, green aggregate drops. Selected named item series receive stable distinct accessible color/style pairs (e.g. violet, cyan, coral). Toggle each via legend; search/pin individual items, select events or units mode, choose window/time mode, inspect exact values at synchronized crosshair, zoom and pan. Offer normalized comparison mode with explicit baseline and unavailable handling for zero baseline, plus synchronized small multiples when too many axes obscure interpretation. Show unknown/stale spans as gaps, estimates dashed, replay/demo clearly labeled. Cap simultaneously visible named item lines (initial eight, configurable within documented performance bounds); all observed items remain in ledger. Use responsive WPF/MVVM with accessible labels, keyboard control, contrast and non-color line styles. No need to wait for other optional domain modules before integrating the first functional chart.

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
