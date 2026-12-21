# Live gameplay development and acceptance

P08.08/P08.09 remain partially accepted as of 2026-12-21. The [evidence matrix](DEVELOPMENT_STATUS.md#current-checkpoint) distinguishes actual gameplay, synthetic tests and the independent Windows delivery check. The requirements below apply to the complete live workflow.

## What has been demonstrated

A prepared bar watch confirmed a normal XP rise from 79.87% to 81.70% once. A separate seven-minute watch produced bar-relative pace and Time to Level after warm-up. These observations preceded the latest ledger integration. They establish neither absolute awards nor character identity.

The continuous numeric worker has synthetic evidence. The silent Windows test reached notification history separately. For a live alert check, record the same confirmed rise in Activity and Windows history, then verify duplicate suppression, mute, pause, stop and Do Not Disturb. Record delayed or suppressed banners separately from submission. Keep private captures local. See [Capture](CAPTURE.md#optional-windows-alerts) and [OCR](OCR.md#continuous-numeric-watch).

## 1. Product and operating model

Live-first development is now the primary product and acceptance model. AnalyzerII must continuously observe an authorized running game, interpret visible state in its edition/build and activity context, update the dashboard and provide timely, useful feedback during play. Replay and synthetic fixtures are supporting regression and research tools, not substitutes for representative live validation. Reuse existing capture, OCR, profile, event, chart and rule components; avoid duplicate pipelines or speculative systems detached from observed game behavior.

Follow the live-observation methodology of Screen Watcher and ClientAnalyzer, adapting reusable concepts to the current game rather than recreating systems with no verified need. The player runs and plays the game. AnalyzerII augments the experience with data interpretation, contextual knowledge, timely notifications and evidence-based guidance. External game-control execution is separate from application-side actions and must meet P09's authorization requirements. No injection, protected memory access, private traffic interception or restriction bypass.

Start idle; explicitly select an authorized window and profile, verify observable session context and enable continuous analysis. Stop, pause, minimize and source changes must have clear semantics. Recording is optional and separate from monitoring. Keep target identifiers, captures and private details local.

## 2. Live discovery before implementation (P08.08)

For each feature, identify the actual game's visible panel/event, the semantic field and units, the intended player benefit, and conditions under which the evidence is missing, ambiguous or stale. Inspect actual layouts, overlays, tooltips, dialogue, transitions and available supported interfaces. Compare permitted reference sources with what is displayed; do not assume announced features, another edition or predecessor mechanics are identical.

Build a local scenario register: session ID, date, game edition/build, profile revision, client dimensions/DPI/UI scale, locale, activity, fields, expected transitions, quality, known limitations and consent for recording. No account names, private chat or pixels in tracked public files. Prefer multiple distinct sessions, different activities and transitions at the owner's existing client setup; synthetic fixtures cover additional UI scales per the existing owner decision. Agent labels remain unreviewed and require automated consistency checks, independent corroboration or explicit annotation notes.

Initial aggregate evidence minimum (engineering target, not achieved): three separate representative live gameplay sessions, including one progression/loot scenario, one ability/health or other supported state-transition scenario, and one interruption/recovery or panel-displacement scenario. Add same-resolution held-out examples not used for tuning. More sessions are required if coverage or error rates remain inadequate. Do not require the owner to label data or change resolution. If authorized game access is unavailable, mark live work blocked and record the precise missing evidence.

## 3. Continuous vertical slice (P08.09)

Reuse native WGC, frame/region contracts, Rust OCR/pixel recognition and profile resolver, C ABI/event stream, managed session coordinator and existing WPF views. Avoid a second capture/OCR/event/metric pipeline. Separate live processing from optional recording and manual calibration preview.

1. Acquire fresh authorized frames continuously; select regions through validated profiles, not unrestricted image harvesting. Check bounds, anchors, identity and frame age.
2. Recognize and normalize supported visible fields; use persistent bounded workers, field-specific cadence and temporal validation. Unknown/stale is not zero. Maintain one canonical state per verified scope.
3. Emit typed qualified observations and meaningful transitions; deduplicate recurring OCR messages, preserve event timestamps and source context, derive metrics using eligible coverage.
4. Update the actual dashboard without manual reads. Show observation age, confidence/quality, coverage and source. Suppress stale or ambiguous feedback.
5. Evaluate configured live rules and deliver real P11 notifications and contextual suggestions. Examples: confirmed milestone, recognized loot enriched with reference facts, low-health threshold crossing, observed ability availability, interrupted capture. Provide reasons, cooldown/deduplication and user controls. Application-side actions include watchlists, checklists, notes, alert routing and updating contextual sheets; no default game input.
6. Stop or pause immediately invalidates obsolete work; on interruption, report unknown, revalidate session/profile on resume, re-prime baselines and avoid duplicate events.

Instrument source-frame timestamp, recognition completion, qualified event, UI publication and notification dispatch. Initial targets inherit P10: <=250 ms p95 selected-region recognition on accelerated provider and <=500 ms p95 observation-to-dashboard at the default cadence where supported; additionally measure event-to-notification latency and state a justified per-rule budget. Report actual distributions, dropped frames, coverage, CPU/GPU/memory and false alerts. Do not claim real-time performance from replay timestamps alone.

## 4. Contextual intelligence (P33)

Qualified OCR-observed item/NPC/spell/ability and other supported entity identities feed a typed, edition-scoped Wowhead-first lookup service. Cache and coalesce; preserve observed names and facts independently; fill contextual sheets asynchronously with source links, timestamps, typed metadata, unknown fields and confidence. See REFERENCE_DATA.md. No crawling unrelated records, no request per frame, no screenshot/session identity uploads. Verify access and edition support; fall back to source links or permitted import where needed.

Examples: an observed drop is linked to quality, requirements and source-specific acquisition chances; an observed NPC name to its documented role and quest/vendor context; a recognized spell to its documented requirements/effects and base cooldown. Do not infer hidden or current state from static database values.

## 5. Acceptance checklist and anti-redundancy review

| Gate | Required evidence |
| --- | --- |
| Representative discovery | Actual game visible, repeated distinct sessions, calibrated real fields and verified semantics |
| Continuous monitoring | No manual per-reading trigger; fresh observations, explicit gaps and recovery |
| Useful analysis | Expected vs actual live events, deduplication, units, context, uncertainty and player-facing metrics |
| Proactive feedback | Real notification delivery and suppression, contextual guidance, correct pause/stop and provenance |
| Reference enrichment | Real OCR-triggered typed entity lookup and populated sheet, verified permitted access, ambiguity/fallback and cache tests |
| Reliability | Measured latency/coverage/resource costs, interruption and stop tests, replay regression and local Windows checks |

A domain is live-accepted only when its applicable checklist passes with recorded evidence; label a partial, unavailable or blocked gate honestly. Before proposing any new subsystem, identify existing modules it can reuse, a concrete observed game problem, and the smallest end-to-end change. Implement new abstractions only where a demonstrated need or shared contract warrants them. Keep synthetic tests for edge cases, deterministic replay for regressions and explicit opt-in recording for evidence. Neither a demo dashboard nor a successful local test suite establishes live game utility.

Update DEVELOPMENT_STATUS.md after each slice with the scenario, evidence, timings, observed outcomes, commands/results, blocker and next task. Keep existing Windows-only and hosted CI billing decisions.

## Ontology-driven channel discovery

Use GAME_ONTOLOGY.md section 5 and GAMEPLAY_USE_CASES.md to inventory the actual designated edition's HUD, selected panels and visible events. Verify build, scope, semantic units, identity, quality, expected transitions and optional features. Publicly described mechanics and third-party reference facts are candidates, not current live state. The first implementation slice must demonstrate real game evidence, not expand a generic multi-game framework. Select UC cases by actual available fields and record unsupported inputs.

## Incremental delivery clarification

The three-session representative target is an aggregate P08.08/P08.09 acceptance target, not a requirement to gather every scenario before coding the first field. Begin with one actual authorized field and one transition, build the shared end-to-end loop and collect additional scenarios as it matures. Initial window/profile-scoped readings may be unattributed; do not claim character identity until verified under P34. Per-character persistence, learning and recovery require that identity. Curated reference-pack work and pure tests can proceed independently without game access; live acceptance remains blocked when evidence is unavailable. Follow the sole active queue in MASTER_ROADMAP.md.
