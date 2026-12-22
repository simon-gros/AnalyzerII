# Game Database — offline reference knowledge and live enrichment

P33.07–09 · December 22, 2026. The [offline tools](../game-data/README.md) build four packs covering Hunter abilities, the starting region, a supplemental combat NPC and level progression. Eight database tests pass. Progression import now validates integer values and corroborating sources. The [December 22 audit](AUDIT_2026-12-22.md#7-malformed-hunter-ranks-can-change-trainer-recommendations) reproduced four malformed Hunter rank imports. Review required levels, rank types and supporting sources before relying on imported candidates.

## Purpose

Maintain a versioned, prepopulated single-edition knowledge base, in addition to the live OCR/event ledger and P33 cache. Class/rank requirements, documented spell mechanics, talent prerequisites, trainer locations, companion families, items, NPCs, quests, recipes and other published reference facts need not be rediscovered by OCR or repeatedly downloaded. A curated reference-data authoring workflow may operate without the game running. Live acceptance of player-facing features remains mandatory; reference compilation is an explicitly independent task.

## Layers

| Layer | Contents | Authority |
| --- | --- | --- |
| Shipped reference packs | Curated static and patch-scoped definitions, source links, ranks, requirements, mechanics, relationships | Published/reference only; exact version and scope |
| Local generated reference DB | SQLite projection of selected immutable packs | Local lookup first; no internet required |
| Runtime enrichment cache | P33 qualified observed-entity lookup, permitted response fields and freshness | Separate from shipped data; later validated promotion to new pack |
| Live observations | Actual character level, learned skills, HP, cooldown, loot, etc. | Qualified observed state; never overwritten by reference |
| P35 learning | Measured progression and compatible approved knowledge | Derived from evidence, not copied completion |

Use ontology definition vs instance and character vs account boundaries. A character can meet a documented minimum level without owning a spell; an actual trainer may require a prerequisite or not offer it. Quest, talent, starter, class-trainer and companion acquisition paths differ. Missing, disputed, outdated and unsupported data remains explicit. Do not equate base cooldowns with live readiness or use reference eligibility to issue game inputs.

## Current Hunter pack

[Source data and builder](../game-data/README.md): 71 ability definitions, 277 rank records, 3 detailed factual spell records, 7 recorded conflicts. The dated community export is CC BY 4.0 for its data compilation, with explicit exclusions for Blizzard text/art. Wowhead contributes selected factual validation and individual spell mechanics; automated access and redistribution rights remain unverified. The first snapshot records source build 1.60.1.70755 and export date 2026-12-12, not an assertion that the current live client matches it. Some sources reflect later client builds or hotfixes. This is a partial seed, not all Hunter abilities, all talent ranks, all trainers or all pet requirements. Keep missing entries unknown and review conflicting levels. No bulk Wowhead mirroring.

## Schema and lifecycle

Pack identity + edition + locale + build/source date + compatibility status scope every record; sources retain URL, retrieval time, date/build and rights/access note. Typed class/ability/rank tables support level queries, acquisition, rank, level scope, optional canonical provider ID and factual structured mechanics. Rank 0 means unranked, not rank 1. Entity and relation tables support later vetted metadata (e.g. trainer teaches rank; NPC offers quest; recipe consumes item); no duplicate event engine. Unknown ID stays null. Store raw player observations only in the existing separate ledger.

Author a new pack from explicitly permitted exports or curated factual source research; validate identity, schema, duplicates, levels, acquisition and evidence, compare previous pack and retain provenance. Track patch/hotfix differences as explicit revisions and conflicts, not destructive overwrite. Select a pack for a verified current build; unknown compatibility is reference-only and cannot assert training eligibility. Review the build and current trainer offers before enabling live rules. No default automatic bulk refresh. Runtime P33 checks compatible seed first, then permitted local cache, then a targeted lookup on a miss/stale field. A failed lookup does not invalidate measured observations. Offline authoring and the local DB never require game execution or OCR.

## Next implementation

P33.08: complete Hunter catalog systematically from licensed/authorized sources and targeted Wowhead validation: all class skills and ranks; talent dependencies; class and pet trainer offers/costs; pet families, diets and taming/training requirements; weapon/armor proficiencies; rank-specific spell parameters and mechanics. Verify patch/build and resolve conflicts; preserve missing fields. Then extend other classes, quests, items, NPCs, zones and recipes based on practical use cases and permitted datasets. Avoid copying proprietary tooltips and guide text.

P33.09: integrate the offline reference reader into existing managed P33/P37/P35 workflows and reference views. Provide build-aware lookup, indexed level candidates and source details; show unresolved eligibility until live evidence. On a qualified level change, show applicable reference candidates, compare known learned state only if observed, and reconcile manual trainer visits. Demonstrate offline lookup without network, then real-game state plus reference enrichment. Keep OCR, cache and reference pack independent, with no second observation pipeline. Validate patch selection, source conflict, missing values and rollback before marking runtime acceptance.

## Starter-region reference pack (2026-12-14)

[High Order Skyborne Hunter starter data](SKYBORNE_STARTER_DATA.md): 220 definitions (93 quests, 85 NPCs/quest targets, 20 areas, 4 zones, 4 racial abilities, 3 travel nodes, 9 items, one race and one faction), 269 relations and 36 source records; 21 quests have confirmed Wowhead IDs. Uses existing entity_definition/entity_relation schema; no migration or duplicate reference system. Versioned independently of the Hunter rank pack, loaded together into a fresh SQLite projection. Query by pack, kind, name and optional quest level. Live eligibility, learned skills and current locations remain separate. P33.08 partial, P33.09 runtime integration pending.

## Progression reference

The progression pack contains XP requirements from levels 1 through 59, with per-level source records. The CLI requires `--pack-id forever-progression-2026-12-21-v1` with `--xp-level`. Omitting the pack or selecting one without progression data raises an error. An absent row cannot establish the player's level.

The desktop [reads the shipped JSON](../desktop/AnalyzerII.Core/Reference/LevelExperienceTable.cs) without a generated database or network request. A manually entered level and a fresh XP bar enable a [reference estimate](EARNINGS_DASHBOARD.md#current-implementation). A confirmed restart clears the entry. The separate combat badge does not populate this field. Verify the requirement against the live XP tooltip before treating the table as build-compatible.

## Incremental integration priority

Run the existing database regression tests when the files are locally available; implement one compatible local reader/query over the existing SQLite projection, reuse it for trainer/quest/item/NPC sheets, and add cache/network only for missing fields. A complete class catalog or whole-game database is not a prerequisite for the first reference-assisted live slice. Preserve pack identity and scope, and do not silently treat an incompatible or reference-only snapshot as current eligibility. Follow MASTER_ROADMAP.md for scheduling; all planned coverage remains in the task catalog.

## Grinding-profile references

[Combat Profiles](COMBAT_PROFILES.md) defines activity configuration separate from calibration and observations. First supplemental NPC pack supplies canonical Juvenile Vuldren identity and selected facts. Profiles reference pack-scoped definitions across existing packs, resolved read-only by the existing SQLite projection/inspector; no copied NPC database, compatibility assumption or character state. Keep original packs immutable.
