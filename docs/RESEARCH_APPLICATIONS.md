# Research applications and feature rationale

The following research directions complement the generic predecessor audit. They are inspired by publicly described mechanics of a modernized level-based online role-playing environment, without embedding its title, proprietary names, assets or executable selectors in this repository. Research references are publisher feature descriptions dated September–November 2026 covering account-wide progression, competitive progression, camping, interface presets and advanced combat displays (article identifiers 24307383, 24303316, 24301516, 24315643, 24315821). These motivate requirements; they are not evidence that every panel exposes the necessary data or that every announced feature is already available. Validate live support independently for each build and profile.

| Research application | Educational question | Evidence / output | Roadmap |
| --- | --- | --- | --- |
| Account-wide horizontal progression | How can shared unlocks and character-specific budgets be represented without duplication? | Challenge ledger, per-character perk planning, synthetic multi-character fixtures | P22 |
| Competitive progression | How can different reward currencies, seasonal tasks and match objectives be normalized? | Personal match review, rank/reward history, objective timeline | P23 |
| Gathering and production | How can repeated OCR events and inventories reveal productivity without double counting? | Profession ledger, material and skill progression analysis | P24 |
| Shared preparation systems | How can visible rest states, effects and contribution requirements be modeled? | Preparation checklist, observed buff/rest timeline and offline comparison | P25 |
| Quests and group instances | How do partial observations represent multi-stage objectives and access constraints? | Quest/instance checklist, reset and completion history, manual route notes | P26 |
| Combat and companion mechanics | How can observed timing, resource use and group effects explain outcomes? | Retrospective encounter timelines, pet telemetry, isolated combat simulator | P27 |
| Equipment and economy | How can observed values, costs and missing fields support a transparent decision model? | Gear comparison, durability, budget and transaction worksheet | P28 |
| UI presets and ruleset variation | How robust are recognition methods across presentation, accessibility and rule changes? | Compatibility matrix, layout variants, unsupported-state reporting | P29 |
| MaxDPS target-dummy experiments | How do ability sequencing and timing affect measured sustained DPS under matched conditions? | Repeated baseline/candidate trials, ability timelines, variance and retrospective coaching | P31 |
| Earnings and individual-drop rates | How can heterogeneous OCR observations be reconciled into comparable time series without double counting? | Synchronized EXP, gold and selectable per-item rate curves, coverage and historical comparisons | P32 |
| Reference enrichment and drop probabilities | How can source-specific external estimates and locally observed loot be compared with transparent provenance and uncertainty? | Edition-safe item identity, acquisition context, sample-size-aware comparisons and offline fixtures | P33 |
| Class learning and cross-character transfer | How can leveling evidence generalize to a new character of the same class without copying character-specific state? | Versioned class knowledge, compatible milestone and rotation plans, held-out transfer evaluation | P35 |
| Reproducible research | How can the above results be independently verified and taught? | Offline labs, documented experiments and benchmark procedures | P30 |

## Experiment templates

- **Observation study:** record authorized visible inputs or generate synthetic frames; define truth labels; assess precision, recall, abstention and latency.
- **State-machine exercise:** replay sequences with absent/zero/stale inputs, repeated messages, reordered panels and interruptions; compare expected transitions and emitted events.
- **Quantitative analysis:** compute rates from known event timestamps, distinguish elapsed from active time, and compare estimated vs observed totals without inventing causal effects.
- **Simulation laboratory:** define artificial abilities, resources, effects, cooldowns and encounter states; vary one parameter and compare deterministic outcomes without an external client.
- **Human interface study:** compare layout variants, keyboard/controller-oriented labels, high contrast and accessibility; measure false recognition and recovery rather than assume visual equivalence.

For the controlled target-dummy experiment protocol, measurement formulas and rotation comparison criteria, see [MaxDPS](MAXDPS.md).

For the unified rate definitions and visualization requirements see [Earnings Dashboard](EARNINGS_DASHBOARD.md).

## Scope of verification

Public descriptions establish that these feature families are relevant, not that any particular screen layout, OCR grammar, game rule, reward cap or supported interface is stable. Use local, versioned calibration, manual inputs and authorized data where needed; support unavailable states and document unverified features. Keep the public documentation neutral and honest. Do not use the educational frame to conceal live functionality or claim permission that has not been established.

## Live-first research acceptance

The primary evidence for game-specific mechanics is repeated authorized gameplay, not simulated behavior. Begin each domain with a live scenario and verified visible inputs, develop a shared detector-to-analysis-to-feedback slice, compare actual outcomes and retain reproducible local fixtures for regression. Assess online latency, freshness, coverage and usefulness to the player. Offline experiments supplement rather than replace this evidence. Reference enrichment covers typed observed entities, not just loot; reference facts remain independent of current state. See LIVE_GAMEPLAY.md.

## Expanded gameplay use cases

The source-backed single-edition ontology and 30-case catalog are in GAME_ONTOLOGY.md and GAMEPLAY_USE_CASES.md. P36–P40 extend prior research with travel/service-stop analysis, training and proficiency, supply contracts and reputation, collections/events, and interaction/recovery explanations. Existing P13/P23–P29/P35 cover the remaining mapped cases. Each experiment must use qualified observed game evidence, demonstrate practical player benefit and report actual acceptance status; no extra framework is justified by neutral naming.
