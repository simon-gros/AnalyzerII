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

The source-backed single-edition ontology and 31-case catalog are in GAME_ONTOLOGY.md and GAMEPLAY_USE_CASES.md. P36–P40 extend prior research with travel/service-stop analysis, training and proficiency, supply contracts and reputation, collections/events, and interaction/recovery explanations. Existing P13/P23–P29/P35 cover the remaining mapped cases. Each experiment must use qualified observed game evidence, demonstrate practical player benefit and report actual acceptance status; no extra framework is justified by neutral naming.

## Proactive gameplay studies

Planned under P08.09, P17, P30, P32 and P35. [Master Roadmap](MASTER_ROADMAP.md) governs sequencing. [Game ontology](GAME_ONTOLOGY.md) defines the meanings. [Live gameplay](LIVE_GAMEPLAY.md) governs acceptance. The [December 22 probes](COMBAT_HUD.md#live-sessions-2026-12-22) saw four fights and assigned XP to one. The other three results are unresolved. The probes did not establish the number of visible awards, entitlement to XP or an OCR success rate.

### One fight, three different questions

1. **What was visible?** Preserve capture generation, watch, frame, capture time, approved field, detector/profile revision, units, quality and missing reason. Use the existing typed observations and bounded counters. Recording pixels remains separately opt-in. Exclude private chat and identifiers.
2. **What happened?** Link distinct observations to a transition, such as a continuous live target becoming dead, a confirmed floating award or a level increase. Keep a target instance distinct from its NPC definition. Keep the date, build, ruleset, activity, profile revision and known modifiers with the event. Unknown context stays unknown.
3. **What did it imply?** Evaluate a named rule against the evidence. A valid session award may have no identifiable source. A temporal association to a fight alone does not establish that a specific NPC awarded XP. When the evidence warrants a recommendation, show its reason, scope and expiry. Capture a later independent outcome as described in [Learning Curve](LEARNING_CURVE.md#learning-from-a-prediction).

### Find where XP evidence is lost

Reuse the existing C++ capture clock, Rust tracking and reconciliation, managed watch and dispatcher, Overview, Activity and P09/P11. A single authorized watch can inspect different approved regions on different polls. No second capture path, background reference lookup in the frame loop or automatic expansion of the approved area.

| Stage | Count separately | Diagnostic decision |
| --- | --- | --- |
| Sampling | Eligible kill windows, usable crop requests and responses, gaps and timing relative to the kill | No fresh crop means unavailable observation. No candidate on a usable crop leaves the award unknown. |
| Detection and OCR | Rejected frames, partial and complete lines, OCR attempts and rejected digits | Check field coverage and clipping before changing OCR. Multiple sightings can belong to one award. |
| Tracking | Distinct tracks started, confirmed, expired unread and pending | Measure first sighting to confirmation. Preserve the current confirmation rule in the sampling experiment. |
| Accounting | Unique confirmations, accepted gains, retries, rejected and overflowed entries | Use unique confirmation sequences per source. Reuse an ID on retry. Carry first frame and time separately for attribution. |
| Attribution | Pending, assigned and unassigned accepted awards with reasons | Keep overlapping, unrelated and insufficiently evidenced events in the session. Exclude them from NPC yields. |

Report frames, lines, tracks, awards, fights and XP points in their own units. At any checkpoint, accepted award points equal assigned plus unassigned plus pending points. Reconcile counts the same way. On finalization, resolve pending awards or leave them unassigned with a reason. Separate unread tracks have no known amount. A duplicate retry contributes no new gain. Surface full-ledger or failed reconciliation as incomplete coverage and suspend affected comparisons. Never add geometric bar progress to exact award points.

In the managed loop, collect the existing HUD result and the award outcomes as one bounded batch per processed frame. Commit through the active session dispatcher after checking cancellation, generation and watch identity. Allocate the ledger source on its owner. Feed accepted IDs into settlement, Activity and rule evaluation once. Do not copy a worker ledger into a second store. On pause, stop or discontinuity, end pending tracks and fights once in the old scope, flag interrupted evidence, suppress late notifications and re-prime. Keep ending resources tied to combat. Record recovery separately.

Start with the [audit regressions](AUDIT_2026-12-22.md). Two awards of 60 and 54 first seen together must yield 114 points. Two distinct 60-point awards confirmed in reverse order must yield 120. A repeated observation adds nothing. If fight A ends at 5 s, XP appears at 6 s, B starts at 7 s and ends at 8 s, confirmation at 9 s can still reach A when evidence is unique. Test an overlapping ambiguous case too. Stop mid-confirmation and verify that no old event reaches a restarted watch.

### First controlled change to observation

**Question.** Does concentrating approved floating-text samples just after a continuous target death improve confirmation while retaining timely unit readings?

The current HUD gives floating text two of three polls near combat. Its default damage grace is 2.5 seconds and XP settlement lasts eight seconds. First measure the delay between death, first visible XP and confirmation. If the loss occurs after confirmation, repair accounting or attribution. If usable frames contain clipped lines, examine the approved region. Only test scheduling when the evidence indicates missed sampling opportunities.

Compare the existing schedule with a bounded extension of its two-in-three cadence after a confirmed death, using the same primary region, poll budget, OCR confidence and confirmation count. Choose and freeze the extension from development evidence within the existing settlement period. Reserve unit polls and revert on stale units, watch change or interruption. Change only this variable. Evaluate a second approved XP field separately because it reduces primary damage sampling. Replay can compare schedules only when the source includes the frames both would have requested.

Alternate matched live blocks across comparable activity, level, target, modifiers, build and layout. Keep later sessions separate from tuning. Count independently corroborated visible awards correctly recovered once, wrong amounts, duplicates, unassigned awards, fresh unit coverage, damage reads, dropped frames, latency and resource use. If no independent count exists, report observed counts and the fraction of eligible fights with an assigned award. Leave recall unknown. Report uncertainty by session. Retain the baseline if evidence is sparse, if the improvement does not repeat, or if duplicate, false assignment, freshness or latency checks regress beyond predeclared limits. Retain P10 performance targets.

### From measurements to mechanics

For [UC31](COMBAT_PROFILES.md), ask how much progress a comparable manual grind produces and where the time goes. The example uses a level 3 Hunter with a level 4 goal, Juvenile Vuldren and Thendal Grove. Choosing the profile records intent. Positive target and area evidence are required for spot-specific results. Without area evidence retain only the qualified encounter and session facts.

- Split the fight from time spent out of combat before the next fight. Report observed health or mana recovery during that interval without assuming why the player waited. Treat a gap or the end of monitoring as incomplete. Do not treat other activity as recovery.
- Compare matched samples within a level and build. Separate known rest, party, companion, equipment and effect contexts where relevant. Report sample size, median, spread and exclusions. Track XP per attributable kill alongside the count of eligible kills with unknown outcomes. An observed subset may overrepresent easy reads. Withhold spot rankings and projected kills when coverage is inadequate or markedly different.
- A separate bar watch may still provide a labeled bar-based Time to Level. A future paired check requires aligned authorized samples, a stable level, verified progression data and measurement tolerance. Flag disagreements for investigation. Never fill a missing kill award from a bar delta, a reference table or a different watch.
- For UC01, evaluate a trainer candidate after a new level and check the actual offer separately from learning. For UC04, keep companion state separate. For UC21, measure a visible cast, resource change and recovery in matched trials. A net mana drop alone cannot establish spell cost. For UC26, distinguish anchor failures from changed rules before revising a pack.

### A prediction to test at fight start

Use the existing low-health threshold as an outcome for a short-range forecast. At the start of a qualified encounter, ask whether the player's bar will cross that threshold before combat ends. Exclude fights already low or joined late. In the first study, use only a verified character with local learning enabled, fresh starting health, a matched target, level and relevant context. Hold the threshold and low-state rule revision fixed. Restrict changes of gear, group or companion context, or abstain when comparability is unknown.

From earlier complete encounters, count how often the low state was confirmed in a predeclared starting-health band against this target. Report the numerator, denominator and uncertainty. Compare on later sessions with a simpler estimate using the same starting-health band without target information. Record the forecast before observing damage. A confirmed low state resolves a positive. A fully covered fight ending without one resolves a negative. Censored or interrupted cases without a confirmed low stay unresolved.

Run silently first. Compare both forecasts on matched cases using mean squared probability error, coverage, false warnings per hour and warning lead time over the existing reactive alert. Freeze minimum sample, uncertainty, alert and performance limits before evaluation. Require repeatable benefit and approval before any player-facing advice. In Recommend mode an example is “You reached low health in 4 of 6 similar fights. Watch your health in this fight.” These numbers illustrate wording only. Set the release threshold separately using validation data. Expire the message on context change, suppress repetitions and preserve the independent low-health alert. Predict the visible outcome only. This study cannot establish an enemy damage formula.

### What the player and developer receive

**Overview** gives the player a short explanation when evidence changes. For example, “XP was readable, but two fights overlap. Included in session XP only.” For an unread track, “XP text detected. Amount unconfirmed.” Do not repeat these on each frame. Keep diagnostics in the dashboard. Respect configured alert priority, mute and cooldown. Suppress stale, replay and duplicate delivery. A first badge reading establishes the current level. Only a fresh confirmed increase across the active goal can trigger a milestone once. A later rank suggestion needs compatible class and requirement evidence.

**Development evidence** groups repeated failures by stage, build, profile and detector or rule revision. Rank by affected eligible events and impact on the player's selected metric. Keep counts and denominators, a local event trace, expected and actual decisions, an alternative explanation, the next discriminating observation and one minimal synthetic regression. Export only on request with local identifiers and raw pixels removed. Retest the proposed change on held-out sessions before revising the detector, rule or curated reference. No automatic source edits or reference changes follow from monitoring.
