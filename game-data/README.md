# Game reference database

As of December 22, 2026, all four packs build with Python and SQLite. Eight tests pass. Progression import checks exact integer values and distinct supporting sources. Four [malformed Hunter rank cases](../docs/AUDIT_2026-12-22.md#7-malformed-hunter-ranks-can-change-trainer-recommendations) still pass through the builder. The desktop reads progression JSON directly. General [database integration](../docs/GAME_DATABASE.md) remains open.

- `packs/hunter-2026-12-12-v1.json`: normalized versioned Hunter data, 71 ability definitions, 277 rank/level records (31 companion definitions), 3 rank-specific factual mechanic records, 7 explicit uncertainty/conflict records. Partial, not a complete class catalog.
- `schema.sql`: SQLite reference schema with sources, class/ability/rank definitions, typed entity and relation extension tables.
- `build_database.py`: offline deterministic logical import and query (Python 3.11+ stdlib, SQLite JSON support); never overwrites an existing database or contacts a provider.
- `test_database.py` covers the Hunter seed, region relationships, grinding-profile resolution, level progression and edition rejection.

```powershell
python game-data/build_database.py
python game-data/build_database.py --level 20
python -m unittest discover -s game-data -p test_database.py
```

The query returns **candidate** ranks up to the supplied level, not verified learned, purchasable or currently ready abilities. Select an exact pack explicitly; the first pack is reference-only until build/patch review. No character state, private data, proprietary tooltips, icons, raw provider dumps, automatic scraper or input automation is included. Generated SQLite is ignored; the JSON and schema are the portable source of truth.

## Attribution and scope

Class/rank schedule facts adapted from [Talents Forever / Hunter export](https://talentsforever.com/export/hunter.json), generated 2026-12-12, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/); [license and source explanation](https://talentsforever.com/about). Changed: selected factual names, ranks, levels and classifications normalized into AnalyzerII schema. No copied tooltip text, art or icons. Game names and game intellectual property remain their respective owners' property. Selected facts verified using [Wowhead class reference](https://www.wowhead.com/forever/class=3/hunter), [leveling guide](https://www.wowhead.com/forever/guide/classes/hunter/leveling-guide), [Marksmanship guide](https://www.wowhead.com/forever/guide/classes/hunter/marksmanship/dps-leveling-tips) and individual spell pages recorded in the pack. These are source links and factual extracts, not a license to redistribute Wowhead's database. Additional provider data may be imported only with appropriate permission. No unrestricted Wowhead API or redistribution right has been established.

## High Order Skyborne Hunter starting region

`packs/skyborne-alliance-zephras-2026-12-14-v1.json`: 220 definitions (93 quests, 85 NPCs/quest targets, 20 areas, 4 zones, 4 racial abilities, 3 travel nodes, 9 items, one race and one faction), 269 relations and 36 source records; 21 quests have confirmed Wowhead IDs. Covers the island's nominal 1–12 leveling range and the Alliance departure handoff, with a scope target of about level 15. Quest levels and actual minimum requirements are distinct; unknown IDs, rewards, requirements and exact NPC locations remain null or absent. Sequence edges are not automatically hard prerequisites. No character-state or live access claims.

Build the available packs with a fresh output filename if a previous database exists:

```powershell
python game-data/build_database.py --output game-data/reference-v2.sqlite
python game-data/build_database.py --output game-data/reference-v2.sqlite --pack-id skyborne-alliance-zephras-2026-12-14-v1 --entities --kind quest --level 10
python game-data/build_database.py --output game-data/reference-v2.sqlite --pack-id skyborne-alliance-zephras-2026-12-14-v1 --entities --kind npc --name Quickgale
```

Level-filtered queries use the minimum level when documented, otherwise nominal quest level; this is a reference filter, not an eligibility check. Missing levels are excluded only from filtered results. See the [starter-region data guide](../docs/SKYBORNE_STARTER_DATA.md). Source links and field-level limitations are stored in the pack. No copied quest dialogue, proprietary imagery, bulk provider export or live observations.

## Combat grinding profiles

The [supplemental NPC pack](packs/zephras-combat-reference-2026-12-14-v1.json) adds the verified reference identity and level of Juvenile Vuldren (250873); actual current-build compatibility and reward yield are unverified. [Grinding profiles](grinding-profiles/README.md) link the NPC to the existing area/quest records using exact pack-scoped references, with a separate operator-selected goal. Build all packs with a fresh database filename. Offline inspector and regression test provided; managed Combat workspace and live analysis remain planned.

## Level experience table

`packs/forever-progression-2026-12-21-v1.json`: XP required to advance from each character level 1-59 to the next (level 60 is the cap); 4,084,700 XP in total, the Classic Era curve. Character-independent reference values in the typed `level_experience` table with per-level corroboration. Three published tables agree on all 59 values: [WoW Forever Leveling XP table](https://wowforeverleveling.com/guides/wow-forever-xp-table) (primary; states game-file values cross-checked against Warcraft Tavern), [Get Forever Level experience](https://getforeverlevel.com/experience/) and [The Forever Guides XP calculator](https://theforeverguides.com/tools/levelling-xp/), all retrieved 2026-12-21. Blizzard has not published a Forever list, so the pack stays `reference_only_until_build_review` until one value is confirmed against the live XP bar tooltip. Kill and quest XP amounts are excluded; Forever retuned them.

```powershell
python game-data/build_database.py --pack-id forever-progression-2026-12-21-v1 --xp-level 3
```

This example uses the default database built at the top of the guide. If you built a different file, specify its path with `--output`. The XP query requires an explicit progression pack and returns 1,400 reference XP for level 3.

The desktop reads the shipped JSON through `LevelExperienceTable`. It estimates XP remaining and XP/hour for a manually entered level. The pack provides the requirement only. The level and character identity remain unverified.
