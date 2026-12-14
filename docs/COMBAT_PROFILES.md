# Combat — profile-based grinding and session analysis

Status: first reference candidate and offline inspection tooling added 2026-12-14; live Combat workspace planned. Owner direction: reusable enemy/area grinding profiles across the entire supported game, for experience, gold or items. Use P17/P27/P16/P32/P33/P35, not a second capture/event/database system. The dedicated Combat workspace is distinct from Combat Analytics (retrospective encounter detail), Health/Threat/Cooldowns (shared always-on monitoring) and MaxDPS (controlled manual trials). Profile activation supplies context to analysis only. Player manually chooses travel, movement, target, combat and looting; no external game inputs, automatic target selection, route execution or rotations.

## Three data layers

1. **Reference definitions** (P33): NPC canonical identity, name/variant, type/family, level range, health/armor/damage/abilities if documented, zone/subarea, approximate published distribution, loot candidates with source-specific probability/sample where supported, skinning/quest relations, build/locale/provenance. Unknown remains null; don't import incompatible classic values.
2. **Grinding profile** (user-selected/versioned activity definition): ID/revision, edition/build context, exact NPC reference(s), area/zone references, suggested character level/class/spec/faction as appropriate, goal and selected metrics. Optional manual orientation point or zone description, notes and watchlist. Definition does not contain routes, movement instructions for software, character identifiers, or a duplicate NPC database. A profile is not a screen calibration profile. Starter shipped profiles read-only; user edits saved as local revisions. Same enemy can have multiple spot/goal profiles; same zone can have multiple NPCs. v1 uses one NPC, future selected multi-NPC grouping only when needed.
3. **Observed session** (P17/P19/P35): explicit active profile ID/revision and start/stop/paused intervals, qualified character/target/location evidence, confirmed kills, gains, loot and currency transactions, coverage and uncertainty. Separate reference, declared goal, observed state, estimated rate and unknown. Session can run without verified character identity as unattributed; character history/learning requires P34 verification. Store results in canonical ledger, tag with profile revision, never copy measured outcomes into shipped reference facts.

## Initial candidate — Thendal Grove

| Field | Reference / operator preference |
| --- | --- |
| Profile | Thendal Grove — Juvenile Vuldren (level 3 to 4) |
| Target | Juvenile Vuldren, provider ID 250873 (distinct from level-6 Vuldren and Vuldren Alpha) |
| NPC level/type | 1, Beast |
| Zone / area | Zephras Isle / Thendal Grove |
| Approximate reference point | 45.6, 24.8 zone percentage, from Azeroth Wiki; not a measured spawn, boundary or guaranteed availability |
| Suggested character context | Alliance High Order Skyborne Hunter, level 3 (owner-selected) |
| Goal | Reach observed character level 4, once per selected session goal |
| Quest context | Harmony in Balance, ID 92461, eight Juvenile Vuldren in existing pack |
| Example possible items | Broken Fang, Stringy Wolf Meat (secondary reference, not guaranteed, no rate claimed) |
| Unknown | Health/damage, respawn, XP per kill, coin, verified drop probability, current patch compatibility, optimality |

The [NPC supplement](../game-data/packs/zephras-combat-reference-2026-12-14-v1.json) uses Wowhead's canonical NPC ID, level listing and secondary factual references. It preserves the immutable starter pack; cross-pack references explicitly identify the intended NPC, zone, area and quest. The [first grinding profile](../game-data/grinding-profiles/thendal-grove-juvenile-vuldren-xp-3-to-4.json) is an actual JSON seed. [Offline inspector](../game-data/grinding_profiles.py) validates identity, level goal, reference relationships and compatibility metadata. No measured gameplay or automatic eligibility asserted; user-reported level 3 is the requested profile example, not verified character state. Check actual XP gain on first manual kills; if none can be verified, report unavailable/no observed gain only with coverage, not an optimality claim.

## Combat workspace

One embedded main-window view. Top: select/search profile by zone, enemy, level range and goal type; show source compatibility and selected vs verified location/target; explicit start/pause/stop or change profile. Switching profiles closes previous measurement segment and starts a new one only with explicit user selection; no gameplay action. Overview compact strip shows active profile, objective, progress and current measured rates. Same Health/Threat/Cooldowns summary persists across views. Detail: enemy reference sheet, manual area orientation, measured XP/hour, gross gold received/hour, kills/hour, named drops/hour, duration and coverage; actual totals, goal remaining and ETA only with qualified recent rate, source/quality. Loot watchlist, progression history, and profile comparison reuse P16/P17/P19/P32. Reference loot vendor values are not received gold; per-kill yields require valid kill attribution, not merely NPC selection or a loot message. Compare multiple completed sessions by comparable level/build/ruleset/context and coverage, not blanket ranking.

## Attribution and goal behavior

Only mark profile match if qualified target identity and location support it; selected spot alone doesn't prove kills occurred there. Match via exact provider identity when available; ambiguous names, similar variants, other NPCs, stale zone or missing location remain unmatched/unknown. Count only explicitly verified kills; distinguish observed XP from unrelated quest reward or party gains, count item units separately from drop events, and do not claim kill-specific attribution absent evidence. Preserve legitimate identical events and deduplicate repeated frames/overlapping sources. Session-wide metrics may include other activities if clearly labeled; profile-specific metrics include only attributable evidence, with unknown bucket and gaps. Do not lose events when changing profiles. Goal types: character level, XP amount, confirmed kills, gross received currency (integer base unit), named item units (exact item identity), optional elapsed manual activity time later. One goal completion notification via existing P11 policy; reaching level 4 marks goal complete and suggests manual selection of another profile, never switches game or stops/starts another grind automatically. Missing or stale level cannot complete goal. Do not convert an estimated rate to an actual observation.

## Implementation and acceptance (existing queue)

- A3/P17.06: after first shared live event, add profile tag/segment and one observed manual Juvenile Vuldren grind session, with level/kill/XP evidence as available. Reconcile outside-target events and repeat frames. No second ledger.
- A4/P27.06/P33.09: resolve profile through existing read-only reference service; use versioned JSON, expose enemy/area sheet and profile selection; offline inspection can be tested independently now. Add gold/item goal types using P32 and existing P16 goal logic when corresponding evidence is available.
- A6/P27.07: extend to user-defined profiles across the game; compare repeated manual sessions, local profile editing/import/export and P35 verified character evidence, not automatic combat. Add new NPC/area facts through targeted sourced curation or permitted runtime reference lookup when needed.

Regression: exact cross-pack identity; conflicting/missing reference, duplicate names, wrong edition/locale, unsupported build, invalid goal, profile revisions and switch boundaries; no game action, no extra monitoring worker. Actual manual gameplay: start at selected spot, verify target and region when observable, recognize at least one confirmed relevant event, test another NPC/unmatched context, compare observed XP/gold/item totals with available evidence, level transition or goal completion only when actually observed, pause/re-entry and coverage gaps. Preserve session and replay isolation; no synthetic claims, no unsolicited popups. If game access is blocked, mark live gate blocked. All release gates remain.
