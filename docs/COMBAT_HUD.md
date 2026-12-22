# Combat HUD

Status 2026-12-22: implemented and replay-verified on four local recordings (226 frames, 3840x2036, 100% UI scale). Not yet verified live: the game was not running when this slice was finished. Exact selectors are in the user-local profile `hud-v1`; nothing here identifies the character.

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
| Target name band | target frame | **Red hostile, olive-yellow neutral, green friendly** | colorState `target.reaction` |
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
- **Fight end**: the first gold ring. Unknown frames never end a fight; no combat reading for 10 s ends it as *evidence lost*; stopping the watch ends it as *stopped*.
- **Kill**: the target seen alive (health above zero, no Dead text), then Dead, within the fight or just after the ring turns gold. One kill per transition.
- **Damage**: floating numbers first seen during the fight or within 2.5 s after it (kill shots are still rising when the ring turns gold). Dealt and taken totals cover only numbers that were read; unread ones are counted separately, so totals are a lower bound.
- **Target**: name and level are read by OCR when a target appears or changes reaction, and at fight start.
- **Level**: read at start, after every fight or kill, and every 30 s; a change needs two equal readings.
- **XP**: awards from the award watch on the same crop are added to the open fight, or to the fight that just ended.

Fight summaries carry duration, kills, damage dealt, hits, crits, DPS (fights of a second or more), damage taken, health and mana at start and end, and XP.

Floating numbers: `analyzer_number_lines` finds digits-only lines of one colour and size class (a normal digit never joins an enlarged one; a thin "1" whose flag is antialiased away still joins its number). `analyzer_number_advance` follows them with the award tracks plus a value gate: a read continues only a track that already holds the same value, so a new hit spawning where the last one faded, or a spell sparkle read as nothing, never absorbs it. Numbers live 1.5 s (portrait 1.2 s); two equal hits at one spot within that time count once.

## Live operation

`HudWatch` alternates two analysis crops per poll: unit frames, then the floating-text area (the same crop as the award watch). At the monitor's 500 ms poll each is read about once per second. Floating numbers are searched and read only during a fight and its grace period, at most 6 OCR reads per frame; level and name reads happen only when they may have changed. Measured offline on this machine: the HUD plan takes about 12 us per frame, the number search about 4 ms for a 1920x1000 crop in two colours, and an OCR read 8-60 ms (Medium, DirectML).

The watch is a library like the award watch; Overview wiring and the live probe are the next step.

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

## Known limits

- One white hit drawn behind the nameplate was not seen (glyphs split by the occluder). Hits fading below the white or yellow tolerance before their first read, and numbers OCR could not read, are missing from totals; they appear as unread hits when seen at all.
- At about 1 Hz per crop live, a short-lived number may be seen once or not at all, so live totals will undercount more than the 2 Hz recordings. Fight boundaries are accurate to about a second.
- Colours, glyph heights and crops are calibrated for this client size and UI scale only; another size or scale reads unknown until recalibrated.
- Not read yet: nameplates and their debuff timers, the target's debuff row, red error text, chat (loot, skill-ups, combat lines), buffs, cast bars. Heals and absorbs on the portrait were not present in the recordings.
