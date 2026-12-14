# Game ontology — designated edition

Version: 1.0 specification, 2026-12-14. Public-research-derived domain model; not implemented or validated on the running client. This is the normative semantic vocabulary for game-specific analysis, not a second event bus, database engine or multi-game framework.

AnalyzerII supports one designated game edition only. Neutral domain terminology and reusable engineering components do not imply a multi-game product, a compatibility target for other editions, or a need for a universal game engine. Validate every game-specific semantic rule against the designated edition, current build, ruleset and actual visible evidence.

## 1. Research baseline and evidence levels

The target is a persistent online role-playing world centered on character development from an initial level through the launch-era cap, combat, exploration, quests, social cooperation, trade and professions. Its design makes repeated leveling meaningful and adds account-wide challenge progression, character-specific perk spending, cooperative preparation sites, revised classes/talents, new zones/instances, competitive progression and optional interface enhancements. Specific thresholds, ranks, costs, ruleset availability and patch values are build-sensitive; do not hardcode them from another edition or from launch announcements.

Evidence classification: **published** = publisher documentation of intended or released mechanics; **reference** = edition-specific third-party database/guide; **observed** = qualified authorized live evidence; **derived** = reproducible inference from observations with known assumptions; **unknown** = unavailable or unresolved. Only observed/qualified derived state may be reported as current player state. Public research establishes candidate semantics, not calibrated regions, automation permission or production recognition coverage.

| ID | Source (consulted 2026-12-14) | Supported scope |
| --- | --- | --- |
| S01 | [Publisher launch announcement, 2026-11-04](https://worldofwarcraft.blizzard.com/en-us/news/24315820) | Edition launched, world and activity scope |
| S02 | [Publisher world and systems overview, 2026-10-29](https://worldofwarcraft.blizzard.com/en-us/news/24315643) | Level 1–60 foundation, progression, characters, interface, PvP |
| S03 | [Publisher starter guide, 2026-10-28](https://worldofwarcraft.blizzard.com/en-us/news/24315280) | Trainers, quests, inventory, merchants, professions, party roles |
| S04 | [Publisher horizontal progression description, 2026-09-23](https://worldofwarcraft.blizzard.com/en-us/news/24307383) | Account challenges, earned points, per-character perks, rewards |
| S05 | [Publisher competitive progression, 2026-10-07](https://worldofwarcraft.blizzard.com/en-gb/news/24303316) | Reward currency vs rank points, seasonal tasks |
| S06 | [Publisher preparation sites, 2026-10-21](https://worldofwarcraft.blizzard.com/en-us/news/24301516) | Profession contributions, resting, preparation effects |
| S07 | [Publisher rulesets, 2026-09-21](https://worldofwarcraft.blizzard.com/en-us/news/24302070) | Ruleset distinctions; verify current availability separately |
| S08 | [Publisher interface overview, 2026-11-03](https://worldofwarcraft.blizzard.com/en-us/news/24315821) | Classic/enhanced interface, controller, collections/appearance options |
| S09 | [Publisher class analysis, 2026-09-30](https://worldofwarcraft.blizzard.com/en-us/news/24301515) | Reworked class spells, talents and companion context |
| S10 | [Publisher dungeon overview, 2026-10-20](https://worldofwarcraft.blizzard.com/en-us/news/24301455) | New instances and access context |
| S11 | [Publisher rolling hotfix ledger, includes December 2026 updates](https://worldofwarcraft.blizzard.com/en-us/news/24315281) | Build-sensitive class, item and gameplay rules |
| S12 | [Wowhead edition database](https://www.wowhead.com/forever/database) and [edition tools](https://www.wowhead.com/forever/tools) | Entity categories, talent/quest tools and contextual references; not evidence of API permission |
| S13 | [Edition weapon skill guide](https://www.wowhead.com/forever/guide/classes/weapon-trainer-skill-locations) | Proficiency, trainer requirements; secondary evidence |
| S14 | [Edition companion guide](https://www.wowhead.com/forever/guide/classes/hunter/best-pets-and-pet-management-guide) | Companion family, happiness and training; secondary evidence |
| S15 | [Edition supply-contract guide A](https://www.wowhead.com/forever/guide/azeroth-commerce-authority-reputation-professions), [guide B](https://www.wowhead.com/forever/guide/durotar-supply-and-logistics-reputation-professions) | Supply contracts, separate trade currency, recipe/vendor rewards; secondary evidence |
| S16 | [Edition fishing guide](https://www.wowhead.com/forever/guide/professions/fishing/overview-leveling) | Fishing skill, trainer, lure, cooking relationships; secondary evidence |
| S17 | [Publisher deep dive, 2026-09-13](https://worldofwarcraft.blizzard.com/en-us/news/24303313) | Long-term content, class and account progression design |

Source links explicitly identify the edition to preserve provenance; neutral labels are used for internal IDs, schemas and examples. Do not copy proprietary assets or bulk reference records. Ruleset availability, specific caps, rates, UI fields and data access are live-verification tasks. No real gameplay was observed during this research pass.

## 2. Ontological categories and identity

Use the existing profile, event, reference and session contracts. Add typed versioned domain payloads only when the first actual observed use case needs them. Suggested semantic IDs below are design labels, not committed schema fields.

| Entity family | Identity/scope | Important state and relationships |
| --- | --- | --- |
| EditionBuild | one supported edition, build, locale | Has ruleset/feature capability matrix and reference namespace |
| AccountScope | pseudonymous local account key | Owns characters, shared challenge completions and applicable collection/unlock state |
| Character | local stable key + verified context | Belongs to account/ruleset/faction; class, specialization, level, XP, resources |
| Class / Specialization | edition/build reference | Defines eligible abilities, talents, resources, equipment and companion capabilities |
| Ability / Spell / Rank | typed provider identity plus variant/rank | Requirements, effect, costs and documented timing; learned/readiness are separate character state |
| Talent / Perk / Challenge | distinct typed definitions | Prerequisite edges, points, completion and allocation; talent vs account perk budgets separate |
| Unit / NPC / Companion | observed instance identity, definition link if qualified | Role, ownership, visible HP/resource, target, effects; companion family, training and care state |
| ItemDefinition / ItemInstance | reference ID vs observed slot/instance/stack | Quality, binding, stats, requirements; actual ownership, quantity, equipment slot, durability |
| Container / Inventory | character + container/slot scope | Capacity, occupancy, quantity, visibility; mail/bank separate if actually observed |
| Currency / Transaction | type, character/account scope, event key | Amount, direction, fees, balance, source; reward/rank/point budgets never interchangeable |
| Profession / Skill / Recipe | definition + character-specific progress | Rank, proficiency, materials, output, tool requirements, skill gain |
| SupplyContract | observed contract ID or unresolved text + character | Required materials, turn-in, issuer, reward/reputation links and completion |
| Faction / Reputation | typed faction and character/account scope as verified | Standing, progress, requirements, reward eligibility |
| Quest / Objective | quest identity + objective index | Prerequisites, progress, completion, turn-in, reward; visible journal is partial |
| Zone / Location / TravelNode | edition/map identity; observed position if visible | Contains documented services/instances; observed visit and unlocked travel distinct |
| TravelLeg | local session event and origin/destination evidence | Method, start/end, elapsed time, cost, coverage |
| Instance / Encounter / Lockout | definition vs observed run, character scope | Requirements, group, encounter state, reset, result; no hidden boss state |
| Party / Role / Match | local observed group/match scope | Role assignment, visible score, personal contributions and lifecycle |
| Effect / Resource / Cooldown | entity + effect/resource/ability identity | Magnitude, units, observed start/expiry, quality; base reference duration not current timer |
| Camp / Contribution | observed site, contribution type, context | Profession prerequisite, rest, visible effects, expiry and mutual exclusion if verified |
| Collection / Unlock / EventPeriod | scope and dated definition | Appearance/mount or other unlock, event schedule, observed completion distinct |
| Goal / Recommendation | local user goal and rule version | Evidence links, prerequisites, progress, suggested manual next step, dismissal/expiry |
| Session / Observation / DomainEvent | existing event contract scope and sequence | Frame timestamp, source, quality, transition, correlation, provenance and lifecycle |

Identity constraints: use edition namespace + entity kind + provider ID + variant/rank where known for definitions; never equate a definition with a world instance, equipment slot, character or event. Ambiguous names remain unresolved. Account-shared versus character-specific state is explicit and ruleset-aware. No inferred identity from display text alone. Local identifiers stay pseudonymous.

## 3. Relations and domain invariants

| Relation | Semantics / constraints |
| --- | --- |
| account owns character; character uses class | Identity verified independently of profile selection |
| character learns ability(rank); allocates talent/perk | Requirements are references; acquired state requires observation or explicit user input |
| challenge awards point; character spends point | Shared earned budget and per-character allocation do not collapse into one counter |
| companion belongs_to character; knows ability | Companion experience and health do not become player experience or HP |
| character possesses item; equips item in slot | Possession, equipped state, appearance and collection unlock are distinct |
| NPC offers quest/training/vendor service; quest has objective | Public relation is documented, not proof the service is currently available |
| recipe consumes material; produces item | Reference recipe amounts are not measured consumption or output |
| supply contract requires item; awards currency/reputation | Record observed turn-in and actual reward separately from expected reward |
| item obtained_from source | Probability conditional on matched source/version, not intrinsic rarity |
| character located_in zone; visits travel node | Static zone/location metadata is not observed player/NPC location |
| encounter involves units; event affects resource/effect | Require positive observed evidence for actor/target and outcome attribution |
| camp contribution grants documented effect | Actual buff and rest state require visible evidence; no assumed stacking |
| match awards reward currency/rank progress | Separate counters and season/ruleset boundaries |
| goal depends_on requirements; recommendation derived_from evidence | No action from unknown/stale or reference-only state; provide reason, confidence and expiry |

## 4. Event vocabulary and state transitions

Reuse P01 NDJSON envelope and canonical deduplication semantics. Proposed domain events: character.context_verified, progression.gain, progression.level_changed, ability.learned, talent.allocation_changed, companion.state_changed, skill.increased, loot.acquired, inventory.snapshot, currency.received/spent, transaction.confirmed, quest.objective_changed, quest.turned_in, reputation.changed, contract.observed/turned_in, travel.started/arrived, encounter.started/ended, combat.observed, effect.changed, camp.effect_observed, match.started/ended, collection.unlock_observed, interaction.error_observed, character.death_observed, reference.resolved, feedback.emitted. Names are conceptual until P01/P08/P21/P35 schema review; do not publish an incompatible schema by copying these labels.

Distinguish event (transition) from snapshot (state). Re-prime after interruption, scrolling, target change or character switch. Do not replay old text as a new event. Preserve multiplicity for genuinely repeated acquisitions; never infer missing quantity as one. Scope event deduplication by session, source identity, temporal ordering and context. State lifecycle examples: quest observed → in progress → objective complete → turn-in observed; ability unknown → learned/available → cooldown/unavailable → qualified ready; transaction offered → confirmed or canceled; match queued → entered → ended/unknown. Missing panels leave state unknown or stale; no automatic completion from absence.

## 5. Observable channels and acquisition plan

| Channel to inspect in actual game | Candidate evidence | Guard / limitation |
| --- | --- | --- |
| Character HUD / resource bars | Level, HP, resources, XP | Identity, bar/text disagreement, overlays, stale frame |
| Action bar / spellbook / talent panel | Ability/rank, availability, skill/talent state | Optional UI, page/stance changes, tooltips, reference timing ≠ readiness |
| Target / companion / party panels | Unit identity, health, status, role | Same names, target swap, hidden values; no hidden entities |
| Chat / loot / combat notices | XP, named drops, quantities, explicit combat/quest events | Locale, scrolling, repeated identical messages, clipping, private chat exclusion |
| Inventory / item tooltip / equipment | Slot occupancy, items, stats, requirements, durability | Open-panel only, stack identity, missing tooltip |
| Trainer / merchant / profession / contract views | Offered ranks/recipes, costs, materials, requirements | Offer ≠ purchased; verify outcome, do not inspect private messages |
| Quest log / map / objectives / travel UI | Progress, zone, visible coordinates, nodes | Partial journal/map, no hidden coordinates, reference route is not real movement |
| Reputation / currency / account challenge panels | Scope-specific progress, points, rank and rewards | Distinct units, account/character boundaries, reset and season |
| Camp / buff / rest indicators | Visible contributions, rest and effects | Context, duration, stacking not assumed |
| Instance / scoreboard / collection / error views | Access, visible results, unlocks and errors | Optional features, role/ruleset availability, ambiguous text |

Use repeated actual live sessions per LIVE_GAMEPLAY.md and add only verified local regions. No requirement to expose every channel simultaneously; monitor available calibrated fields and explicitly display unknown coverage.

## 6. Analysis and decision model

An observation has frame/session identity, field, units, raw evidence policy, time, quality, detector/profile revision and expiry. A derived metric or state has source event IDs, scope, formula/transition rule, eligible coverage and confidence. Reference records are typed, edition/build-aware, source-linked and timestamped. Recommendations are application-side results with rule ID, user goal, supporting observations, reference citations if relevant, conditions, expiry and explanation. Notifications are deduplicated output, not proof of game execution. No external actions from reference-only or stale evidence; default mode provides information and operator-controlled guidance. P09 separately governs any permitted integration.

Example: visible loot name → qualified acquisition event → edition-scoped ItemDefinition resolution → reference sheet with documented uses → match a user-selected recipe goal → display material deficit or optional reminder. The acquisition remains measured independently of the lookup.

Example: observed level increase → class context + verified trainer/ability reference → show candidate ranks to inspect → user manually learns ability → verify visible spellbook change → update class evidence, without assuming a fixed level interval.

## 7. Implementation mapping and evolution

P08.08/P08.09 establish the live channel inventory and shared vertical slice. P01/P04/P21 maintain typed contracts, P05–P07/P13–P29 deliver domain observations, P31/P32 measure live performance/earnings, P33 resolves typed definitions, P34 verifies character context, P35 derives persistent class knowledge. P36–P40 extend coverage where the prior plan lacked specific user workflows. See GAMEPLAY_USE_CASES.md for acceptance scenarios. Neutral naming is an engineering choice, not a multi-game requirement. Do not add a generic ontology runtime or duplicate state store simply to implement this document.

After each game update, review affected source facts and live profiles, mark stale rules, measure observed changes, update the versioned ontology and revalidate affected features. Keep an evidence table of published/reference versus actually observed capabilities. No current gameplay capability is claimed from this document alone.

## Prepopulated definitions

GAME_DATABASE.md implements the initial versioned reference projection for definition-level class and rank data. Future vetted packs add typed definitions and relationships. Actual character ownership, learned ranks, trainer offers, cooldown availability and other observed instance state remain in the canonical observation ledger. Every reference carries source/build/compatibility and explicit uncertainty.

## Grinding activity context

GrindingProfile is a versioned operator-selected activity definition referencing NPC definition, area/zone, suggested character context and goal. GrindSegment links profile revision to an observed session interval; only qualified observed events support attribution and outcome. Reuse existing Goal, NPC, Location, Observation and ledger contracts; no runtime ontology engine or external actions. See [Combat Profiles](COMBAT_PROFILES.md).
