# Combat HUD

Status 2026-12-22: implemented, replay-verified on four local recordings (226 frames, 3840x2036, 100% UI scale) and run live in two sessions (below). Exact selectors are in the user-local profile `hud-v1`; nothing here identifies the character.

## What is on screen

Discovery covered every recorded frame. Two sessions from 2026-12-14 at one frame per 3 s (village and quest NPCs, vulture fights, a level-up from 1 to 2, idle travel at level 3, a settings panel covering the HUD, one resized frame) and two 2026-12-22 kill bursts at about 2 Hz (four kills of hostile and neutral mobs).

| Element | Where | What it shows | Read as |
| --- | --- | --- | --- |
| Player portrait ring | player frame | **Red in combat, gold out of combat** (the name band glows red too) | colorState `player.combat`: combat / idle |
| Player health bar | player frame | Green gradient, no number text | colorCoverage `player.health`, basis points |
| Player mana bar | player frame | Blue gradient, no number text | colorCoverage `player.mana`, basis points |
| Player level badge | below the portrait | One or two white digits | OCR `player.level` (scale 3) |
| Crossed swords on the portrait | player frame | Auto-attack toggled; it can be on before combat starts | not used for fight boundaries |
| Portrait combat text | on the player portrait | **Damage taken**, white digits for about 1 s; words such as Dodge | floating numbers, `player.feedback` |
| Target frame | right of centre | Present only with a target | colorState `target.present` on its border |
| Target name band | target frame | **Red hostile, olive-yellow neutral, green friendly**; while the target is in combat a glow turns hostile pure red and neutral orange. Brightness varies by target, so the band is read on its lowest rows (below the name text) | colorState `target.reaction` with combat variants (`hostile.combat`) |
| Target name | target frame | Mob or NPC name | OCR `target.name` (scale 2) |
| Target health bar | target frame | Green fill; replaced by yellow **Dead** text | colorCoverage `target.health`, colorState `target.dead` |
| Target ring | target frame | Red while the target is in combat | colorState `target.combat` |
| Target level badge | target frame | Digits | OCR `target.level` (scale 3) |
| Floating damage dealt | above the target's nameplate | **White** physical hits, **yellow** spell hits and periodic ticks; **enlarged** text is a critical hit (about 86-98 px against 56 px); numbers rise and fade over about 1-1.5 s | floating numbers in the centre crop |
| Floating XP award | above the target | Purple `XP: n` | existing award watch |
| Nameplate | above the mob | Name, red bar, level box, debuff icon with a countdown | not read yet |
| Error text | top centre | Red, e.g. `Target too close` | not read yet |
| Zone banner, chat, quest tracker, minimap coordinates and clock | various | Loot and skill-up lines in chat; coordinates and clock are labelled in the representative OCR set | not part of this slice |

## How fights are read

`HudReader` reads all eight unit-frame detectors with one native call (`analyzer_hud_*`, docs/ABI.md) from one crop that covers both frames and the level, name and portrait regions. Every reading is guarded by its panel's anchor: an occluded, resized or absent panel is **unknown**, never zero or false. A dead target reads zero health only with its Dead text; an empty bar alone stays unknown.

`CombatTracker` turns readings into events:

- **Fight start**: the first red player ring. Combat already on at the first reading is marked *joined in progress*.
- **Fight end** — The first gold ring closes a fight. Elapsed time is checked before the ring: more than 10 s since the last combat reading closes the fight as evidence lost at that reading, whatever the next frame shows, and a return still in combat starts a fight joined in progress. The tracker supports a stopped outcome. Ending the Overview watch clears the display.
- **Kill** — An alive target followed by Dead, within one continuous selection, counts once per transition. The target frame blinks out for about a second when a unit dies; an absence longer than 1.5 s, a reaction change between live readings, or a different name read on the Dead frame starts a new selection. After the ring turns gold, only the fight's own selection can still die. See [attribution limits](#attribution-limits).
- **Damage**: floating numbers first seen during the fight or within 2.5 s after it (kill shots are still rising when the ring turns gold). Dealt and taken totals cover only numbers that were read; unread ones are counted separately, so totals are a lower bound.
- **Target**: name and level are read by OCR when a target appears or changes reaction, and at fight start.
- **Level**: read at start, after every fight or kill, and every 30 s; a change needs two equal readings. See [levels reached](#levels-reached-offline-2026-12-22).
- **XP**: awards from the award watch on the same crop are added to the open fight, or to the fight that just ended.

Fight summaries carry duration, kills, damage dealt, hits, crits, DPS (fights of a second or more), damage taken, health and mana at start and end, and XP.

Floating numbers: `analyzer_number_lines` finds digits-only lines of one colour and size class (a normal digit never joins an enlarged one; a thin "1" whose flag is antialiased away still joins its number). `analyzer_number_advance` follows them with the award tracks plus a value gate: a read continues only a track that already holds the same value, so a new hit spawning where the last one faded, or a spell sparkle read as nothing, never absorbs it. Numbers live 1.5 s (portrait 1.2 s); two equal hits at one spot within that time count once.

## Live sessions (2026-12-22)

A probe drove `HudWatch` against the running game with the monitor at a 200 ms poll interval.

- **Session 1 (4 min):** three fights against Highlands Bandit (7, hostile), three kills, all started, killed and ended at the right moments; 7-11 dealt and 1-3 taken hits read per fight (14-25 per hit, consistent with the recordings), 9-16 numbers per fight seen but unread. Player level 8; health dropped and regenerated, mana fell during casts. Later, idle targeting of quest NPCs read names and levels (10, 20) correctly.
- **Session 2 (74 s, the game closed):** one fight against Windsong Crawler (9, neutral), kill, 9 dealt and 6 taken hits.
- **Timing:** unit-frame analysis p50 under 0.1 ms and floating-text analysis p50 3-4 ms; p95 80-140 ms when OCR reads digits or levels; no dropped frames.
- **Fixed from live evidence:** the target reaction flickered to unknown, because band brightness varies by target and the target's combat glow recolours the band. It is now read on the band's lowest rows with combat variants, and was checked against every recorded frame. Floating text gets two polls of three during fights, a finished fight waits 8 s for its kill XP, and the player level is retried every 2 s until first read.
- **Open:** kill XP was attributed to one of three fights in session 1 and read for none in session 2 (seen once, unreadable). The probe now saves the floating-text crops after each kill to diagnose this in the next session.

## Live session 3 (2026-12-23, after the audit fixes)

A probe drove `HudWatch` for 10 minutes against the running game (200 ms poll, 3840 x 2036, player level 8), recording each award stage separately as the [audit](AUDIT_2026-12-22.md) asked. No input was sent to the game.

| Stage | Result |
| --- | --- |
| Floating XP text | 85 text frames with lines, 77 complete, 76 read |
| Awards | 9 confirmed, 0 unread |
| Session ledger | 9 gains, 1,386 XP, no duplicates or rejections |
| Fight assignment | 7 awards (261 XP) to fights, one per kill; 2 awards (350 and 775 XP) first seen with no fight open were kept session-only, as designed (likely quest rewards; not verified) |
| Fights | 7 fights, 7 kills, none partial; targets Prideclaw (5, 6), Vuldren (6), Galestrider (5) and a level 8 boss |
| Level | Level 8 confirmed as a baseline, no milestone |
| Timing | unit frames p95 73 ms, floating text p95 196 ms; 2,779 frames, none dropped |

Kill XP reached its fight in **7 of 7** kills, against 1 of 4 in the December 22 probes. Fixed from this run: the boss name was read as "/ulgara the Insatiable", and because a fight keeps its first name, the bad read stuck. A name read must now start with a letter or digit and contain only letters, digits, single spaces, hyphens and apostrophes; anything else is unknown.

Still weak: damage coverage. Per fight, 4-24 floating numbers were seen but never read, against 5-13 read (17 s Prideclaw fight: 12 read, 24 unread), with no OCR budget skips. Not exercised in this run: low health or mana (lowest health 72.9%), a level-up, a double pull, a target swap after a kill, and an observation gap.

## Live session 4 (2026-12-23)

Ten minutes against level 7-8 mobs (Al'Aketh Stormcaller, Living Lightning, Skypriest Aanders), with low-health pulls. 19 fights (one stopped), 17 kills; 19 awards seen, 17 confirmed and all 17 (1,027 XP) assigned to a fight; 2 seen once and never confirmed. Ledger: 17 gains, no duplicates or rejections. 2,774 frames, none dropped; floating text p95 272 ms.

- **Low health and mana fired live:** health at 28.98%, 28.01% and 26.08% entered Low once each and recovered at 39.13%; mana entered Low at 19.51% and recovered at 34.14%. No repeat announcements during occlusion. Windows delivery was not part of the probe.
- **Gaps in the reading, not attribution:** one Living Lightning death was not seen (the player selected an NPC right after), so its fight has its XP but no kill; one Al'Aketh kill's XP was read once and never confirmed, so that fight shows no XP. The confirmation rule (two agreeing reads) is the limiting stage.
- **Unread damage, diagnosed from saved crops** (38 events, 150 local PNGs, not committed): the unread count mixes real misses with non-damage digits. Real misses: numbers spawning behind a ranged target's small nameplate (name text and bars split the glyphs). Not damage: a white digit in a small icon box above a nameplate, and empty frames after a number faded. Unread hits are therefore an upper bound on missed damage, not a count of it.
- **Player level badge read blank for the whole run** (it read 8 in session 3; the player had reached 9). Diagnosed offline from six saved unit-frame crops: the calibrated badge box starts on the portrait ring, and at level 9 OCR returned "r 9"-like text there, which correctly fails the whole-number check. Fixed: when the full box does not read as a clean number, one retry 4 px inside it. Replaying the six real crops through `HudReader` and `HudWatch` now gives level 9 on every frame (before: none). Live confirmation pending.

## Live operation

`HudWatch` alternates unit frames and floating text. Two of every three polls during combat request floating text. At a 200 ms poll delay, processing time also affects the achieved rate. Damage detection runs around fights. The [damage reader](../desktop/AnalyzerII.Core/Shell/LiveHud.cs) allows six OCR calls **per colour**. White and yellow together can request up to 12 damage reads on a primary floating-text frame, plus separate XP reads. Portrait damage, names and levels use unit frames.

Offline measurements on the development machine were about 12 µs for the HUD plan, 4 ms for a two-colour search of a 1920 × 1000 crop and 8–60 ms per Medium OCR read using DirectML.

## Combat in Overview (2026-12-22)

Select the local HUD profile, connect the authorized client in Live window status, set UI scale to 100 and choose **Review combat**. The calibrated 3840 x 2036 layout must resolve exactly. Check both rectangles (units and primary floating text) before **Watch without preview**. The detector ID and manually entered level are not used. No secondary XP field is requested. Stop watching or collapse the live controls to revoke both regions and clear the watch.

One local OCR service handles the HUD and awards serially. Combat crop requests use a 200 ms poll delay, not a guaranteed frame rate. While processing, the shell requests status only. Duplicate frames cannot renew unit readings; the shortest enabled HUD detector lifetime governs expiry. Target name and level are last OCR observations, not proof of identity if targets swap without a visible state change. The level card is the last confirmed player badge, not a reference-pack lookup.

The cards show unit state and one fight (current, settling or last). Missing hits and awards are not zero. DPS uses read damage and observed duration; kills are detected transitions. Activity combines settled fights with low-resource and recovery entries, keeping the eight most recent by capture time. Low health and mana can trigger configured Windows alerts. The panel does not record images or persist history. Offline checks cover the shell, native plan and offscreen layout; the installed dashboard still needs a gameplay run.

## Replay evaluation

`hud_scan` (analyzer-ppocr example, `medium` feature) runs the real plan, number finder and Medium OCR over a recording:

~~~powershell
$env:ORT_LIB_LOCATION = '<onnxruntime with DirectML>'; $env:ORT_SKIP_DOWNLOAD = '1'
$env:ANALYZER_OCR_MODELS = '<verified model directory>'
cargo run --release --locked --offline -p analyzer-ppocr --features medium --example hud_scan -- PROFILE.json RECORDING_DIR
~~~

Its rows (derived values only) are the regression fixture `tests/fixtures/hud/live_rows.tsv`. The managed smoke test replays them through the native number tracks and the fight tracker and checks fights verified frame by frame:

| Session | Expected (by eye) | Result |
| --- | --- | --- |
| Kill burst 2 | Prideclaw (hostile, 6): 14, 25, 16, crit 12, 20, 6 dealt; 9 taken; killed. Galestrider (neutral, 5): 16, 25, 17, 17, 22, 6, 16; 3 and 4 taken; killed | 93 / 6 hits / 1 crit / 9 taken; 119 / 7 hits / 7 taken; both kills |
| Kill burst 1 | Joined mid-fight vs Galestrider (6): 17, 25, crit 29, 23, 6, 6, 17; 6 and 6 taken; killed. Prideclaw (6): 16, 24, 16, 6, 17; 7 taken; killed | 123 / 7 / 1 crit / 12 taken; 79 / 5 / 7 taken; both kills |
| Session A (3 s) | Seven vulture fights, four kills, level 1 to 2 after the third kill | Seven fights, four kills, all Juvenile Vuldren (1, neutral); level-up confirmed one frame after the badge changed |
| Session B | Travel at level 3, one friendly NPC targeted | No fights, level 3 |

Every player level, target level and target name in the recordings was read correctly; the overlay panel and the resized frame read unknown.

## Optional second XP field (offline, 2026-12-22)

Pass two explicitly approved LiveCrop.AnalysisField instances to AwardWatch, primary damage field first, then supply that watch to HudWatch. The second field is XP-only: action-bar digits there cannot become hits. No extra region is enabled by default. In combat each three polls cover units, primary and secondary once; this halves primary damage sampling versus the single-field schedule. Outside combat units alternate with successive fields.

OCR and diagnostic boxes stay crop-relative. The shared tracker compares client positions; synthetic tests confirm one moving award across both fields and late confirmation into a closing fight. The camera hand-off heuristic can still conflate distinct awards close in time. Compare per-kill XP and missed hits in a separately authorized live session before adopting a second field.

## Settled combat statistics

The watch accumulates observed damage dealt and taken, hits, criticals, unread hits, kills, attributed XP and observed fight duration once per settled fight. An open or settling fight stays on the individual cards until late evidence has been folded in. Joined or interrupted fights contribute only their observed portions and count once as partial. No damage or XP read means a dash, not a measured zero. These are watch totals, not a complete log or character history.

The tracker keeps the latest 64 summaries. The chart compares the latest 12 in watch order, independently of the eight shared Activity rows. Both lines use the same damage scale. The horizontal axis is fight number, not time; a missing direction breaks its line. Hover or use Left/Right for exact values. New frames reuse the chart until settlement. Ending the watch clears this in-memory view.

## Stopping a watch (offline, 2026-12-22)

Every exit from a combat watch (Stop, collapsing the live controls, a profile switch or a failure) closes it exactly once while its state is still in scope. Floating numbers end, an award seen but never confirmed ends as **unread** (never zero), an open fight ends as **stopped** and counts as partial, and pending fights settle. The result is kept in memory as `LastCombatWatch`: settled totals, fights, XP read into the session ledger, award count, unread awards and whether the ledger accepted every award. The old watch never republishes Overview, so it cannot overwrite a newer watch. Nothing is written to disk yet; this is the input a future history store will persist.

If the session ledger is full, Combat detail marks **XP read this watch** as incomplete (a lower bound) instead of showing a silently short total.

## Local combat history (opt-in, 2026-12-22)

Owner decision: option C of the P19.04 / P34 trade-off. **Settings → Combat history** is off by default. When on, each finished live combat watch that saw unit frames is saved to `%LOCALAPPDATA%\AnalyzerII\history\combat-v1.json`: watch duration, settled fights (watch-relative times, target name, level and reaction as read, kills, damage, hits, crits, unread hits, start and end health and mana, XP), totals, XP read into the session ledger, award counts and whether the ledger was complete. No images, OCR text, window titles, account or realm data. Demos and replays never write.

Before **Watch without preview**, the player may type a **Character label** (1-32 letters, digits, spaces and - ' . _; empty means no label). It is captured at approval, so editing it later never relabels a running watch, and the last label is remembered in the history file only. Every record is `identity: "unverified"`: the label is the player's word, not P34 verification, so history is not used for learning, predictions or per-character progress.

The file is one versioned JSON document replaced atomically on each save; the newest 500 watches are kept. A damaged, unreadable or newer file is reported and never overwritten; saving stays off until **Delete all history**. **Open history folder** shows the file. Offline checks cover labels, round trip, retention, damaged-file refusal, deletion, the strict `combatHistory` preference and one shell watch saved with the label captured at approval.

## Levels reached (offline, 2026-12-22)

The first confirmed badge of a watch is a **baseline**: the level the player already had, never an achievement. A confirmed increase above every level seen while the player frame stayed in view is **reached**, the only milestone. A confirmed lower or already-seen level is a **reread** (3 → 4, misread back to 3, then 4 again gives one milestone). If the player frame is out of view for more than 10 s (loading screen, relog, possibly another character), the next different badge is a **new baseline**; an unchanged badge restores continuity.

Combat consumes the HUD's typed level events once per result: Activity shows "Level 4 at watch start (baseline)" or "Level 5 reached", and the Level card says whether the shown level was reached during the watch. **Level reached** is an alert category (on, silent by default) sent only for a reached level, with the same live, fresh, mute and one-in-flight rules as resource alerts. The badge is OCR of the player frame; the reference pack is not consulted, and character identity is not verified (P34).

Offline only: tracker rules, dashboard rendering and the shell baseline entry for the first badge are tested; a reached level through the live shell and Windows delivery are not.

## Low health and mana (offline, 2026-12-22)

The combat watch checks the player health and mana bar fills on every new unit frame. **Low** is entered after two distinct frames at or below the threshold (inclusive) and stays latched until a reading at or above threshold + 5 percentage points. Unknown frames (occlusion, resized panel) interrupt confirmation but keep the latch, so a brief occlusion does not re-announce the same low. A gap longer than the detector lifetime restarts confirmation; no usable reading for over 10 s forgets the latch. Same semantics as the [health rule](HEALTH.md#offline-entity-cards-and-thresholds-p0603), applied to one bar estimate per resource (`PlayerResourceWatch`, pure, in `ResourceAlerts.cs`).

Thresholds live with the alert categories in Settings: **Low health** (on, 30%) and **Low mana** (opt in, 20%), whole percent 1-95, saved as `lowPercent` in ui.json. Detection always runs: the Health or Mana card shows `LOW` while fresh, and Activity interleaves low and recovered entries with settled fights. Windows delivery happens on entry only, when the category is enabled, alerts are not muted, the per-resource cooldown (by capture time) has passed, no other alert is in flight and the reading is still fresh. Percentages are bar fills, never points.

Offline only: synthetic monitor rules, dashboard rendering and a shell run through the real HUD plan with a 20% bar (one alert, card and Activity updated, fight XP unchanged). Not yet observed in gameplay; check regeneration ticks and the bar's empty colour against the calibrated range before trusting a 0%.

## Attribution limits

The [December 22 audit](AUDIT_2026-12-22.md#resolution-status) cases are fixed offline:

- A fight keeps the first target name and level read during it; later selections never rename it. Ending health and mana are frozen when the ring turns gold.
- Up to four ended fights await settlement, each until its own deadline. XP goes to the one fight whose window contains its first sighting; XP that fits several stays out of fight totals.
- Each confirmed award has its own ledger identity, so simultaneous and out-of-order awards both count. The combat watch writes awards to the shell session ledger, and Combat detail shows XP read this watch beside XP attributed to settled fights.
- Critical height belongs to one live number track.

Remaining limits: a direct swap between two units of one reaction is detected only when the name read on the Dead frame differs; an unread name keeps the kill. Two pulls within eight seconds of each other can leave kill XP unattributed rather than guessed.

The two [live probes](#live-sessions-2026-12-22) attributed XP in one of four fights. On the next authorized run, record visible awards, readable amounts, confirmations, ledger gains and fight assignments separately. Preserve unknown amounts and report unattributed awards separately.

## Known limits

- One white hit drawn behind the nameplate was not seen (glyphs split by the occluder). Hits fading below the white or yellow tolerance before their first read, and numbers OCR could not read, are missing from totals; they appear as unread hits when seen at all.
- At about 1 Hz per crop live, a short-lived number may be seen once or not at all, so live totals will undercount more than the 2 Hz recordings. Fight boundaries are accurate to about a second.
- Colours, glyph heights and crops are calibrated for this client size and UI scale only; another size or scale reads unknown until recalibrated.
- Not read yet: nameplates and their debuff timers, the target's debuff row, red error text, chat (loot, skill-ups, combat lines), buffs, cast bars. Heals and absorbs on the portrait were not present in the recordings.
