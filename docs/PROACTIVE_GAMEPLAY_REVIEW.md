# AnalyzerII · Learning from live gameplay

Roadmap review · 22 December 2026 · [Source revision f64403c](https://github.com/simon-gros/AnalyzerII/commit/f64403cc5f677f3419a70b4f4e4b987a700d3a6b) · [Current delivery order](MASTER_ROADMAP.md)

**Make the next version explain one fight and test one prediction.** At the end of a fight the player should know what AnalyzerII saw, what it could verify and what remains uncertain. The developer should be able to trace a missing result to a stage of the software. Once the measurements hold up, use earlier encounters to predict a specific outcome and check that prediction during play.

## What the original design got right

The [December 14 ontology](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/docs/GAME_ONTOLOGY.md) distinguishes a documented NPC from the unit currently selected, a character's state from reusable class knowledge, and an observed event from its inferred cause. The [learning plan](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/docs/LEARNING_CURVE.md) already calls for predictions, correction and transfer to a second character. The [master roadmap](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/docs/MASTER_ROADMAP.md) makes this foundational. The [current handoff](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/docs/DEVELOPMENT_STATUS.md) still places P35 at specification and navigation, with character verification pending.

The missing deliverable is a working example connecting those decisions. The [mechanics study](RESEARCH_APPLICATIONS.md#proactive-gameplay-studies) brings evidence collection and explanations into A2 and A3. In A4, bring forward only enough of P34 to verify who is playing before retaining personal results. Keep full launch and recovery in A5. Preserve P00–P40 and all 31 use cases.

## Where the current implementation loses information

The [two live probes](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/docs/COMBAT_HUD.md#L47-L55) recorded four fights and assigned XP to one. That measures fight-level attribution in a small sample. It cannot tell us whether three awards were missed or why. A separate bar run recorded 21 rises from 756 usable frames out of 816. These sessions cannot be joined to reconstruct missing awards.

| Finding from source inspection | Consequence and proposed change |
| --- | --- |
| [Overview](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/CombatDashboard.cs#L180-L213) awaits [HUD analysis](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/LiveHud.cs#L331-L347) and renders the mutated tracker. It discards the returned list of events. | Keep the current cards. Consume the returned changes once after checking that the watch is still active. A typed level transition or kill can then trigger a rule without rereading a tile. |
| [AwardWatch](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/LiveAward.cs#L165-L183) submits the first frame as a sequence. [Ledger reconciliation](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/rust/analyzer-core/src/ledger.rs#L47-L81) rejects decreasing sequences and deduplicates matching ones. [Fight XP](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/LiveHud.cs#L387-L396) takes a separate path. | Assign a stable sequence per distinct confirmation. Carry first sighting separately. Commit to the [session ledger on its owner](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Ledger/ObservedLedger.cs#L25-L51) and link accepted awards to fights by ID. One amount can be known while its source remains unresolved. |
| [Fight tracking](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/Combat.cs#L142-L193) can fold later readings into a closed fight. [Settlement](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/Combat.cs#L222-L277) gives an open fight precedence when windows overlap. | Freeze the ending resources and target evidence. Keep bounded pending fights through individual deadlines. A new target can share a name and reaction with the old one. Require continuity or leave the attribution open. |
| [The first level badge](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/tests/managed/HudTests.cs#L299-L305) produces a level change with no prior value. [Bar restart](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/LiveBar.cs#L537-L561) also permits a reset. | Establish a baseline on entry. Only a confirmed increase during continuous observation can complete an active leveling goal. Distinguish a newly reached level from a level already present when monitoring began. |
| [HUD shutdown](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/LiveHud.cs#L471-L484) and [award finalization](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/LiveAward.cs#L157-L190) are separate. Disposal alone does not finalize either. | Before retaining history, test stopping with unread text and a pending fight. Finalize once in the old scope, preserve partial status, and prevent stale publication after a switch. The effect on persistent history remains untested. |

## The first player-facing feature

Use the existing Combat detail and Activity views. A short message should explain the effect on the player's current goal. The following examples are proposed wording.

| Evidence | Dashboard response | Development question |
| --- | --- | --- |
| No fresh floating-text crop after a kill | “Fight recorded. XP coverage was interrupted.” | Were polls skipped, late or rejected? |
| One digit reading where two agreeing reads are required | “XP text detected. Amount unconfirmed.” | Was the line clipped, did it fade, or did OCR disagree? |
| One confirmed award that could belong to two fights | “Included in session XP. Source uncertain.” | Can another visible event identify the source? |
| Confirmed 3 → 4 transition during a selected level goal | “Level 4 reached.” Offer a trainer check if eligible. | Did a compatible reference predict an offer that was actually seen? |

Keep routine diagnostics in the dashboard. Use configured notifications once per meaningful state transition. A player who mutes notifications should retain all qualified observations. Advice expires when its supporting conditions change. Gameplay remains under player control.

## How to learn a mechanic

**Start with the [Juvenile Vuldren profile](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/docs/COMBAT_PROFILES.md).** The selected level 3 Hunter goal supplies intent. Verify area and target separately. For each eligible kill, preserve the encounter, confirmed XP, attribution status, combat time and time before the next fight. Compare like levels, build, rest, group and companion conditions. List exclusions. An unobserved award has no numeric value. A reading from an unrelated quest can count toward session XP while remaining outside the NPC sample.

**Explain why a grind slowed down.** Consider two hypothetical ten-minute windows with full coverage, identical conditions and no other XP. In the first, ten kills at 40 XP each yield 2,400 XP/hour. In the second, eight at 40 XP yield 1,920 XP/hour. With 30 seconds in combat per kill in both, observed time outside combat rose from five to six minutes. The measured difference is fewer kills per hour with unchanged XP per kill. Extra time outside combat could include travel, waiting or recovery. Monitor visible recovery next before attributing the slowdown to mana. These numbers illustrate the calculation and make no claim about the NPC's reward.

**Test one proactive prediction.** At fight start, estimate the chance of crossing the player's configured low-health threshold. Compare earlier similar encounters against a simpler estimate using starting health alone. Freeze both estimates before damage arrives. Count a negative only with adequate continuous coverage. Keep the forecast silent until later sessions demonstrate lower prediction error, adequate coverage and useful advance warning with acceptable false alerts. Keep the existing reactive warning independent. This can later support a timely warning even when the player starts above the threshold.

**Test a documented rule separately.** After a confirmed milestone, use a validated local rank record to propose a trainer check. Compare with a fresh visible offer for that exact rank. An explicit conflicting prerequisite warrants investigation. A closed trainer panel gives no answer. Only positive acquisition evidence or an identified user confirmation updates learned state. Transfer an approved expectation to a compatible new Hunter and verify that character's own progress independently.

## Turn discrepancies into code changes

Collect local counts by failure stage, build and detector revision. Group recurring problems by how many eligible observations they affected. For each, save a compact reproduction with input facts, expected result, actual result and a competing explanation. Derive a synthetic regression from the pattern. Withhold raw footage, chat, names and identifiers. Keep personal learning opt-in and identity-gated. Preserve an approval and rollback history for learned rules.

The first experiment should follow the measured failure. If a valid award disappears during reconciliation, fix the ledger. If text is sampled too briefly, compare the [existing poll schedule](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/desktop/AnalyzerII.Core/Shell/LiveHud.cs#L320-L329) with a short extension after a confirmed death. Keep the approved area, OCR settings and overall poll budget fixed. Test the optional second region separately. Measure correctly recovered awards against independent evidence, damage coverage, resource freshness, duplicates and latency. Without independent evidence, report coverage and leave recall unknown.

| Regression to implement first | Required outcome |
| --- | --- |
| Two distinct awards of 60 and 54 on the same first frame, then a retry | Two accepted awards totaling 114. The retry adds nothing. |
| Two separate 60-point awards, earlier sighting confirmed last | Two awards totaling 120. Preserve both first-sighting times. |
| A ends at 5 s, XP appears at 6 s, B starts at 7 s and ends at 8 s, confirmation arrives at 9 s | With unique evidence for A, assign once to A. With competing evidence, retain session XP only. |
| A ends at 40% health. Dead B is selected during recovery to 70%. | A retains 40% and its identity. No additional kill. |
| Combat readings at 1 s and 13 s with no intervening evidence | Close at the last supported instant. Mark the return as joined in progress. |
| Bar positions 40, 40, 39, 39, 40, 40 percent, then 41, 41 | No rebound gain or notification. One credited rise after the new high. |
| Start at level 4, or observe 3 → 4 twice | No new achievement on entry. One milestone for the confirmed transition. |
| Pause, replay, ledger overflow or changed character | No stale advice or cross-character transfer. Mark affected totals incomplete where applicable. |

The [December 22 audit](https://github.com/simon-gros/AnalyzerII/blob/f64403cc5f677f3419a70b4f4e4b987a700d3a6b/docs/AUDIT_2026-12-22.md) remains the engineering defect list. Validate Hunter rank types and corroboration before enabling rank suggestions. The managed test dependency remains relevant to build verification. This review adds acceptance criteria and an experiment design. It does not close those findings.

## Scope of verification

The review used the original design, current source, test cases and recorded probe results. No Windows application tests, game sessions or new accuracy measurements were performed. The prediction and examples are proposals.
