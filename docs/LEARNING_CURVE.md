# Learning Curve — persistent class knowledge and cross-character progression

Status: planned (P35). Class-specific learning is a core design principle of AnalyzerII. A leveling session should generate reusable knowledge, rather than end with a set of isolated statistics. The application learns from authorized visible gameplay, user-confirmed outcomes, reference information and controlled experiments, then applies compatible knowledge to a new character of the same class. The objective is progressively better guidance, planning and experimentally validated decisions across successive characters.

Implementation checkpoint (2026-12-14): P01 event/replay contracts, P04 profile v2, P05–P07 offline detector evidence and P08 navigation are available prerequisites. No persistent class knowledge schema, learner, evidence approval store, cross-character transfer or fresh-character progression planner is implemented. Start P35.01–P35.03 alongside P21 interface design; retain the learning architecture as foundational rather than waiting for all domain views.

## 1. Learning lifecycle

1. Observe a designated character with the P34 verified identity and capture profile. Collect typed progression and combat observations from the shared event pipeline.
2. Associate evidence with class, specialization, level, edition/build, ruleset, available abilities, equipment/context, and activity.
3. Derive candidate knowledge: observed unlocks and ranks, trainer visit/checklist milestones, ability sequences and outcomes, companion acquisition/training milestones, and useful progression observations.
4. Review evidence, uncertainty, applicability, and competing alternatives; retain approved versions of reusable knowledge and keep uncertain candidates separate.
5. On a new same-class character, load compatible class knowledge and construct a fresh level-appropriate progression plan. Confirm the new character's actual state rather than copying the old character's completion flags.
6. Compare predictions and guidance with subsequent observed outcomes. Add evidence, revise or invalidate assumptions, and retain version history. Repeat across future characters.

Automatic learning here includes event collection, classification, candidate generation, checklist updates, reminders, compatible plan selection and evaluation. Actual external action execution is separate and subject to P09. The offline laboratory may execute synthetic policies; the live learning engine must not acquire permission to control a client simply by learning a pattern.

### Learning from a prediction

Planned under P35.01–.04 and P35.10. Use the existing [mechanics study](RESEARCH_APPLICATIONS.md#proactive-gameplay-studies) and P09 evaluation path. Keep two questions separate. Did the reader capture the evidence correctly? Given reliable evidence, did the game behave as expected? A missed read changes coverage. Only qualified contrary evidence can contradict a gameplay hypothesis.

For a new claim, record the question, applicable build, ruleset, class, level, specialization and activity, reference revision, supporting event IDs, rule version, predicted outcome, time made, expiry and reason for abstaining where needed. Freeze each prediction before the outcome. Link the later observation once. An outcome can support, contradict or leave the prediction unresolved. Record delivery and dismissal separately. A dismissed reminder and a closed panel say nothing about the underlying mechanic.

For example, after a verified Hunter level increase, compare one compatible rank candidate with an independently observed trainer offer for that exact rank. An explicit unmet requirement can contradict eligibility under the recorded conditions. A missing row on a partial list remains unresolved. Record a learned rank only on positive acquisition evidence or an explicitly identified user confirmation. A prior character's purchase supplies no completion evidence. Repeated discrepancies should identify the affected rule or reference for investigation.

Group by session before tuning. Evaluate a frozen candidate alongside the current rule without extra notifications on later, whole sessions. Publish eligible opportunities, predictions, abstentions, supported, contradicted and unresolved outcomes, false alerts per monitored hour and lead time. Report how many predictions could be checked. Score only independently resolved predictions and show unresolved cases beside the score. Compare coverage as well as accuracy so withholding every difficult case cannot look like progress.

Keep unverified monitoring in memory and unattributed. **Owner decision (2026-12-22):** finished live combat watches may be kept in an opt-in local history before P34, tagged with a label the player types and always marked `unverified` ([combat history](COMBAT_HUD.md#local-combat-history-opt-in-2026-12-22)). Those records are not evidence for learning, predictions or per-character progress until P34 can verify or regroup them. P34 and opt-in gate persistent personal learning. P35 may suggest a candidate automatically. Promotion needs independent validation in compatible conditions, an explicit approval and a reversible version. Keep prior versions. Mark affected knowledge stale on build, evidence or scope changes and withdraw dependent guidance until reverified. Recompute or retract derived claims after correction or deletion.

## 2. Data model

Use the P01 versioned event envelope and P19 local persistence. Suggested records:

- CharacterSnapshot: local character ID, verified identity state, class, specialization, level, build/ruleset, known abilities/ranks, talents, resources, companion identity/status and observation quality.
- ProgressionEvidence: source character/session/event IDs, observed milestone kind, level and context, outcome, timestamp, confidence, source kind and optional user confirmation.
- ClassKnowledgeKey: edition/build compatibility, class, specialization or applicability predicate, level band, milestone/ability/scenario identity.
- KnowledgeEntry: typed claim, prerequisites, evidence references, sample count, confidence/quality, candidate or approved state, version, superseded entries and validation outcomes.
- ProgressionPlan: target character ID, knowledge version, level-specific milestones, prerequisites, status (suggested, pending, verified complete, blocked, unknown, not applicable), rationale and evidence.
- RotationStudy: available abilities/ranks, resource and equipment context, scenario, observed timeline or policy label, P31 trial references, measured metrics, uncertainty, provenance and compatibility.
- CompanionMilestone: class applicability, observed prerequisites, acquisition/taming or training stage, companion identity/type, observed level/abilities/status and evidence.

Separate observations from derived knowledge, source facts from hypotheses, and reusable class knowledge from character-specific progress. A new character inherits knowledge, not accomplishments, gold, inventory, pet ownership or recorded session totals.

## 3. Level-dependent progression and skill training

Recognize confirmed level changes and observed ability acquisitions/rank increases. Use a class-specific, versioned milestone catalog, supplemented by authorized reference information and operator confirmation. A review every second level is a configurable initial cadence; it is not evidence that every class learns a skill at every even level. The plan must also support irregular unlocks, quests, specialization requirements, resource/cost constraints, trainer availability, alternate choices and changed rules.

Example (synthetic): a character at level 8 reaches level 10; the system observes the transition and opens the level-10 checklist. Previously documented skill/rank milestones appear as candidates if applicable; their current prerequisites and completion must be verified on this character. If the character already knows an ability, it is marked complete only on positive evidence. If availability is uncertain, request review rather than inventing a requirement.

## 4. Rotation learning and MaxDPS

Use P05/P17/P20/P27 to reconstruct observed ability timelines and P31 to compare manually performed target-dummy trials under matched conditions. Associate each rotation result with level, specialization, known ranks, equipment, resources, effects, and target scenario. Compare only compatible evidence; sparse samples or missing casts require an uncertainty label. Store opener and sustained observations independently. A higher-level character's sequence must not be assigned to a lower-level character if relevant abilities or prerequisites are missing.

The learner may automatically select compatible approved practice plans and present post-session improvements, and compare candidates in the isolated simulator. Do not treat one high-DPS run or frequently repeated behavior as proof of an optimum. Preserve observed vs simulated metrics and use held-out manually performed trials to test generalization. No independent live executor is introduced by this module; any external action proposal follows P09.

## 5. Companion-using classes

Support a class adapter for Hunter and other companion-using archetypes. Record observed and confirmed pet acquisition/taming milestones, prerequisites, companion type, level, learned abilities, resource/status indicators and training progress. Build level-specific acquisition and training checklists from evidence, with user-confirmed outcomes. A previous character's pet is not presumed to exist on a new character. Distinguish character-owned companion state from reusable class knowledge. Handle unavailable or different pet types, missing prerequisites, changing rules and ambiguous OCR.

## 6. Learning and transfer methods

Begin with deterministic event aggregation, versioned milestone graphs, explainable conditional rules and evidence counts. More complex offline statistical learning is optional and must be justified by benchmark results, available data and reproducibility. Never record private input contents or use unverified guesses as labels. Keep candidate generation, approval, validation and promotion distinct; corrections invalidate dependent claims and trigger re-evaluation. Store versioned knowledge with reversible migrations and rollback.

For transfer, require compatible edition/build/ruleset, class and relevant specialization/level context; do not blindly copy a profile between characters or revisions. Reconcile current known abilities, resources and milestones. Unknown or contradictory states suppress unsupported suggestions. Record why a plan entry was inherited, adapted, rejected or requires verification. Keep separate training and held-out evaluation datasets. Track knowledge coverage, correctness, abstention, false suggestions, correction burden, and comparable performance metrics. Do not infer causation from a higher-level character's greater damage or EXP/hour.

## 7. Dashboard, storage and privacy

Add a Learning Curve view with a per-class progression timeline, milestone/ability ranks, companion progress, knowledge coverage by level band, rotation studies, source-character evidence, confidence/quality, candidate review, and active transferred plan. Support opt-in local learning, pause, edit/reject, export/import, delete/reset and rollback. Persist knowledge independently of live session history while retaining provenance and honoring deletion of source data. Use pseudonymous local IDs, no credentials or private chat, no raw key logging, and synthetic fixtures separated from live data.

C++ supplies capture/timing; Rust owns typed evidence normalization, rule induction, compatibility checks, candidate derivation and deterministic evaluation; C# owns local knowledge persistence, approval, plan management and dashboard. P01/P04/P19 interfaces must support P35 from the beginning. All relevant domain modules publish shared evidence. No separate OCR stack or independent control loop.

## 8. Verification

Create two synthetic same-class characters, one source and one new target, and a third of another class. Populate source-only verified milestones and rotation studies, close/reopen the application, transfer to the second character and assert compatible knowledge is retained but completion flags and totals are not copied. Exercise different specialization, level, unavailable ability, changed build, companion not yet acquired, ambiguous name, relog, reset, duplicate observation, correction/rollback, opt-out and deleted provenance. Test that held-out evaluation observations are unavailable to initial training. Compare manually reviewed plans with and without transfer, and report actual findings rather than claimed improvement. Replay/simulation tests must have no live client command path. Any real integration follows explicit authorization and verified current state under P09; otherwise retain recommendations and operator-confirmed progression.

## Live-first evidence requirement

P35 consumes qualified real-time observations from repeated actual character sessions, not only replay files or hypothetical unlock schedules. Prioritize observed level changes, visible ability acquisition/rank, skill availability and player-performed action outcomes; associate external entity sheets without treating reference values as measured state. During play, update the progression plan, surface timely reminders and explain the evidence behind guidance. Validate across distinct sessions and compatible characters; if evidence is missing or live access unavailable, keep the relevant learning claim unverified. External execution remains separately permission-gated under P09.

## Ontology-driven learning inputs

Use GAME_ONTOLOGY.md account/character/class/ability-rank/companion/talent scopes. P37 supplies observed trainer, learned rank and proficiency evidence; P22 provides distinct account challenges and per-character allocations; P27 supplies verified companion skill/care transitions. Source-linked class information may suggest a checklist but never mark a character's milestone complete. P35 transfers only compatible knowledge for the sole designated edition/build/ruleset.

## Reference-backed progression

P33.07–P33.09 prepopulate class and rank requirements in the Game Database. P35/P37 need not relearn universal, documented requirements from each character; they use compatible reference facts to propose a checklist and observed evidence to confirm actual learned ranks, prerequisites, trainer costs and outcomes. Never copy a reference candidate into completed character state. See GAME_DATABASE.md.

## Implementation economy

Start with the minimum typed progression evidence in the canonical event contract as part of a live slice; use existing P33 local references for documented facts. Add persistent class learning incrementally after verified character scope and actual evidence. P35 is foundational, but its complete phase is not a prerequisite for the first progression metric or reference query. The Master Roadmap owns delivery order.
