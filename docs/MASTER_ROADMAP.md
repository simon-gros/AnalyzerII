# AnalyzerII — Master Roadmap

**Authoritative delivery order and scope.** This is the short, current work plan, not a second detailed specification. Individual phase IDs, tasks and acceptance gates live in the [task catalog](#task-catalog). Verified completion and blockers live in [Development Status](DEVELOPMENT_STATUS.md). [AGENTS.md](../AGENTS.md) defines the coding workflow. Do not copy the active queue into other files.

## Product scope

One designated game edition, Windows 11 x64, live-first observation and player assistance. Capture authorized visible gameplay, interpret it using calibrated OCR/pixels and a local game-reference database, publish qualified state/events, and provide metrics, notifications, contextual guidance and class learning. Replay supports regression and educational experiments. Default operation is observational; external game inputs remain outside the default mode and subject to P09's separate authorization gate. No injection, protected memory access, private traffic interception, restriction bypass or prohibited automation.

The complete feature scope is unchanged: all P00–P40 phases (P10 final release), [31 gameplay use cases](GAMEPLAY_USE_CASES.md), [Combat grinding profiles](COMBAT_PROFILES.md), [game ontology](GAME_ONTOLOGY.md), [learning curve](LEARNING_CURVE.md), [earnings](EARNINGS_DASHBOARD.md), [MaxDPS](MAXDPS.md), [reference enrichment](REFERENCE_DATA.md), [game database](GAME_DATABASE.md) and [launcher/session recovery](LOGIN_AND_CHARACTER.md). Neutral implementation naming does not imply multi-game support. Canonical published game entity names and source URLs are permitted in the curated reference data and provenance; keep target-specific executable selectors, private captures, character/account identifiers and secrets local.

## Immediate queue — live-first

Start with the first unmet, eligible requirement. A1–A4 have partial implementations. Check [current evidence](DEVELOPMENT_STATUS.md#current-checkpoint) and the [December 22 audit](AUDIT_2026-12-22.md) before starting work. Preserve the acceptance gates below. If a live check is blocked, work on the next independent item. The [GUI review](GUI_REVIEW.md) describes the integrated dashboard.

| Slice | Reuse now | Next evidence or change |
| --- | --- | --- |
| A1 | XP calibration, draft protection, profile refresh and observed combat HUD transitions | Confirm normal/rested switching, calibrate a real numeric field and collect remaining representative scenarios. Exercise the draft prompts interactively. |
| A2 | Reviewed WGC crops, ordered numeric OCR, combat review, Overview Activity, XP and resource alerts | Check slow OCR on a real field, interruptions and end-to-end Windows delivery. Ensure a rebound cannot trigger a false XP alert. |
| A3 | Cached bar ledger, confirmed restarts, recent pace, time estimates, floating awards and fight summaries | Reconcile simultaneous and late awards in the session ledger. Protect fight identity, duration and critical counts during swaps, gaps and rapid fights. Measure live coverage before using awards for EXP/hour. |
| A4 | Four offline packs, builder, grinding-profile inspector and managed progression reader | Validate Hunter ranks and corroboration. Verify build compatibility and connect a qualified observed entity to a sourced local result. |

### Learn from play during A2–A4

Use the [gameplay review](PROACTIVE_GAMEPLAY_REVIEW.md) for the source findings and regression cases. Apply [the mechanics study](RESEARCH_APPLICATIONS.md#proactive-gameplay-studies) to the current watch. Preserve A1 live discovery and every existing delivery gate. Bring P30.01/.03 and the session evidence part of P35.01 into A2–A3. Bring the identity check from P34.04 forward only where A4 needs personal evidence. Full launcher and recovery work stays in A5.

| Slice | Additional result | Evidence to record |
| --- | --- | --- |
| A2 · P08.09, P09.01/.02, P11 | Show why the current reading supports a message or why AnalyzerII withheld it. Use one credited XP decision across pace, Activity, counter and alerts. | A rebound adds nothing. A genuine gain appears once. Mute preserves the record. Gaps, replay and expired evidence cannot send live advice. |
| A3 · P17.01/.04/.06, P32.02, P30, P35.01 | Start with simultaneous and late award regressions. Reconcile one session ledger, protect encounter boundaries, then explain missing XP in Combat. If samples are missing, compare one bounded change to post-kill sampling with the current schedule. | Account for every confirmed award exactly once. Report unassigned and unresolved outcomes, damage coverage, resource freshness and latency. Keep the existing schedule unless independent sessions show a benefit. |
| A4 · P33, P34.04, P35.01–.04, P37 | Use a qualified level transition for a goal and a sourced trainer check. Compare one predicted rank offer with the visible trainer list. Test the [low-health forecast](RESEARCH_APPLICATIONS.md#a-prediction-to-test-at-fight-start) silently once comparable encounters are available. | First badge is a baseline. No personal learning without verified identity and opt-in. Show an unresolved or contradicted case as well as a supported one. Test the [learning lifecycle](LEARNING_CURVE.md#learning-from-a-prediction) on held-out evidence. |

Capture enough information to reproduce a recurring discrepancy and write a regression test. Keep proposed rules in observation-only evaluation until validated. The first useful player result can be a coverage explanation while the cause remains unknown.

### Delivery requirements

| Order | Delivery slice / task IDs | Smallest useful result | Evidence required before marking slice accepted |
| --- | --- | --- | --- |
| A1 | P08.08 + P02–P04 | Inspect the actual selected game window; calibrate one supported field, preferably numeric health or progression; record field, units, context, profile/build and expected transitions | Real authorized evidence, anchor/identity/quality checks; collect further sessions alongside A2 |
| A2 | P08.09 + P05/P06/P07 + P09.01/.02 + P11.01/.02/.04 | Continuous qualified reading from existing WGC crop and persistent bounded recognition worker; publish to existing Overview/state and one configurable real notification; embed the first monitoring summary/detail in the main window (no live pop-up) | No manual per-reading trigger, fresh/unknown state, stop/pause invalidation, deduplication, measured latency and real Windows notification smoke; one actual gameplay transition |
| A3 | P17.01/.02/.04/.06 + P16 + P32 + P30.01/.03 + P35.01 | Add one real progression or loot event through shared ledger, preserve multiplicity and expose one measured chart/metric; extend to EXP, paired Time to Level estimate, gold and named drops | Reconcile repeated/identical events, gaps and totals; separate live from sample; reuse same ledger for fishing/combat/professions, including tagged manual grind segments |
| A4 | P33.09 + P33.01–.04/.06 + P37 + P34.04 (identity only) + P35.01–.04 + P27.06 | Local-first reference resolution for an observed item or ability; show a sourced sheet, then level/learned-rank candidate checklist and first Combat profile sheet; use permitted external lookup only on miss | Correct scope/build/identity, missing/conflict fallback, no network in capture path; actual observation and local match; provider access independently verified or marked blocked |
| A5 | P08.06/.07 + P11.03 + P12 + P34 | Finish tray/lifecycle, interruption/recovery, identity-gated character session and supported launcher flow; strengthen accessibility | Same-character recovery, distinct character totals, safe shutdown; real launcher steps or documented user-assisted fallback |
| A6 | P13–P40 remaining scope + P02/P03/P04 residual gates | Extend the same shared loop to health, cooldowns, threat, fishing, inventory, effects, quests, professions, combat, history, learning and the remaining UC catalog; finish verification matrix | Applicable phase/UC gates and representative evidence; no separate capture, OCR, ledger, rule or reference engines |
| Final | P10 | Package and verify release | Complete required phase gates, measured performance, clean-machine smoke and documented limitations; unavailable feature exceptions require explicit owner approval |

**Parallel, bounded work:** P33.07 negative tests, P33.08 pack checks, P33.09 reader development and pure identity matching can proceed without the game. Start P21 provenance/reuse, P35 evidence contracts and P30 research evidence in the relevant slices; do not turn these into big preconditions. P08.08 representative corpus target remains three separate sessions (progression/loot, ability/health, interruption/layout); more if needed. The first field can be implemented and verified incrementally while the remaining corpus is collected. Do not request different resolution/UI scale or owner label review. Additional DPI/multi-monitor capture checks can use available supported environments; no new game recording setup is required.

**Dependency rule:** a phase dependency is a dependency on the specific interface or evidence needed for the current subtask, not completion of every task in that phase. A slice may use an existing tested capability or a narrow adapter. Do not weaken its acceptance criteria, invent live results or skip required final gates. For the first manually authorized window/profile, do not claim a verified character identity; show session-scoped, unattributed readings. Character-specific persistence, cross-character learning and same-character recovery require positive identity verification under P34. P12/P34/P22 may share incremental identity/session contracts rather than block one another on complete phases.

## Task catalog

All previous task IDs and acceptance requirements are retained. Read only the applicable phase and linked specialist specification; use repository search for the exact ID (e.g. `P08.09`). The order of phase IDs is not a scheduling mandate.

| Catalog | Phase IDs |
| --- | --- |
| [Core runtime, recognition, feedback and lifecycle](ROADMAP_TASKS_CORE.md) | P00, P01, P02, P03, P04, P05, P06, P07, P08, P09, P11, P12 |
| [Gameplay observations and analytical modules](ROADMAP_TASKS_GAMEPLAY.md) | P13, P14, P15, P16, P17, P18, P19, P20, P22, P23, P24, P25, P26, P27, P28, P29, P31, P32 |
| [Reference knowledge, character sessions and expanded assistance](ROADMAP_TASKS_KNOWLEDGE.md) | P33, P34, P35, P36, P37, P38, P39, P40 |
| [Reuse, research and final release](ROADMAP_TASKS_RELEASE.md) | P21, P30, P10 |

The [release catalog](ROADMAP_TASKS_RELEASE.md) also contains the complete cross-phase acceptance matrix. [Live gameplay](LIVE_GAMEPLAY.md) defines the evidence and performance methodology. [Development guide](DEVELOPMENT.md) defines actual build/test commands. [Architecture](ARCHITECTURE.md) defines component boundaries. [Predecessor reuse inventory](CROSS_GAME_REUSE.md) records the source audit; consult only relevant components and verify rights before importing. Prior baseline decisions and detailed test handoffs are retained in [Development History](DEVELOPMENT_HISTORY.md).

## Shared implementation rules

- One native capture source abstraction, one profile/calibration path, one bounded recognition/event pipeline, one managed session lifecycle and one dashboard state; reuse existing C++/Rust/C# contracts rather than introduce new services for each feature.
- One canonical observed-event ledger with scoped identity, explicit quality, freshness, timestamps and units. Derive rate, progression, fishing, combat, inventory and learning views from this where applicable. Keep observed, derived, reference, simulated and unknown distinct.
- One policy evaluator and one notification sink; replay/demo side effects disabled except explicit test toast. Reuse existing UI components and domain views.
- One logical reference service: compatible curated pack → permitted cache → targeted permitted external lookup → source link/manual fallback. Keep character observations and learned state separate; reference facts are never proof of current player state. Prebuilt packs are independent of OCR and runtime network.
- Prefer small direct implementations and existing libraries/contracts. Add an abstraction only for an observed need or a demonstrated shared use. No speculative multi-game/plugin framework, redundant event bus or parallel database for the same facts.

## Verification and release

Mark individual subtasks or slices implemented/tested/blocked using actual evidence, not the entire phase as complete until its gates pass. Tests are targeted during iterations; run affected component checks and boundary tests before handoff, the full Windows check for cross-cutting changes/major integration and all release gates before distribution. Hosted billing-related nonexecution is waived, not a pass. See [AGENTS.md](../AGENTS.md) for the short definition of done. No unsupported feature is silently removed; partial milestones are development checkpoints, not a release.
