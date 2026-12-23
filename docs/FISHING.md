# Fishing (P13)

Status 2026-12-23: calibrated from one authorized recording (60 frames, one per 3 s, 3840 x 2036, 100% UI scale), a pure Rust catch recognizer and a live watch in Overview, tested offline. Not yet run against the game from the app.

## What is on screen

| Element | Where (3840 x 2036) | What it shows |
| --- | --- | --- |
| Chat, General tab | about x 55-810, y 1480-1800; 8 visible lines of about 32 px | System and player messages. Lines fade after a while without new chat. |
| Catch line | chat | Green `You receive loot:` followed by the white item name in brackets, e.g. `[Raw Longjaw Mud Snapper]` |
| Skill-up line | chat | Blue `Your skill in Fishing has increased to N.` |
| Other system lines | chat | `You create: [...]` (crafting, same green), `Your skill in Cooking ...` (blue) |
| Fishing cast bar | green fill x 1740-2100, y 1722-1738; label `Fishing` just below | Yellow-green channel bar while the line is out |

The exact selectors are in the local calibration file `%LOCALAPPDATA%\AnalyzerII\calibration\fishing-v1.json`; they are specific to this client size and UI scale.

## Calibration result

Line segmentation by text colour plus one local Medium OCR read per line read every catch, skill-up and crafting line exactly (confidence 0.99-1.00 on all lines). The only variation was an occasional trailing period. Over the 3 minutes: 6 catches (4 Raw Longjaw Mud Snapper, 2 Raw Brilliant Smallfish) and 6 Fishing skill-ups (2 to 7), one per catch.

`tests/fixtures/fishing/chat_rows.tsv` holds the derived rows: one row per frame, the visible lines top to bottom. Only loot, crafting and skill-up text is kept; all other chat is replaced by `<chat>`, so no player names or conversation are stored.

## What the recognizer must handle (P13.02-.03)

- **Positive evidence only:** a catch is a `You receive loot:` line seen while fishing. Crafting (`You create:`) uses the same green prefix and must not count. Non-fishing loot (from mobs or chests) uses the same line; corroborate with the Fishing cast bar or a Fishing skill-up, or count it as loot, not as a catch.
- **Scrolling deduplication:** a line stays visible for many frames and moves up one slot per new line. Identity comes from the line's position relative to its neighbours, not its text: two identical catches in a row (`[Raw Longjaw Mud Snapper]` twice) are two catches.
- **Fading:** lines disappear without scrolling. A frame with no visible lines is not evidence that nothing happened before it.
- **Priming:** lines visible when a watch starts are history, not new catches.
- **Quantities:** none of the recorded lines carried a quantity; parse `xN` when present, otherwise one.

## Catch recognizer (offline, 2026-12-23)

`ChatTracker::observe(at_ns, lines)` takes one frame's chat lines, top to bottom, and returns only what is new:

- **Classification:** `You receive loot: [Item]` with optional `xN` (else 1), `You create: [Item]`, `Your skill in <Skill> has increased to <N>`, or other. Text is normalized (spaces, trailing period). Malformed loot text is never guessed into an item.
- **Alignment:** the longest prefix of the frame that equals the end of the remembered history is old; the rest is new. This handles scrolling, fading, a faded history reappearing on mouse-over, repeated frames, and two identical catches in a row (two events). When in doubt it assumes fewer new lines (precision first).
- **Catch versus loot:** new loot is a **catch** when the Fishing cast bar was seen in the last 30 s (`observe_cast`) or a Fishing skill-up line is next to it; otherwise it is plain **loot** (mobs, chests). Crafting never counts.
- **Priming and reset:** the first frame of a watch, and the first after `reset` (reconnect, layout change), only fills history.

Against the recorded session it finds exactly 6 catches in order (Snapper, Smallfish, Snapper, Snapper, Snapper, Smallfish), Fishing skill-ups 2 to 7 and no plain loot, with the opening cooking lines primed as history. Mutants that take the smallest alignment or drop the skill-up evidence fail.

Known limit: if every line has faded and the next new line repeats the newest faded line exactly, it is taken as the old line reappearing and missed. Live polling with the cast bar will make this rarer; measure it in a live session.

## Live watch (offline-tested, 2026-12-23)

`analyzer_fishing_step` ([ABI](ABI.md)) exposes the tracker as a pure call: state, one frame's lines and whether a cast bar was seen go in; new state and events come out. `FishingTracker` (managed) keeps the state between frames.

`FishingWatch` requests two analysis crops, because each field is limited to 1920 px wide: the cast bar first, then the chat rectangle twice, repeating. Starting with the cast bar matters: a catch in the first seconds of a watch otherwise arrives before any fishing evidence and is counted as plain loot. On chat frames it finds text lines by their calibrated colours, reads each line with the shared local OCR worker (lines under 0.9 confidence become `<unread>`, which never matches a real line), and steps the tracker. A cast bar is an unbroken yellow-green run from the bar's left end, at least a tenth of its length, so scattered scenery green does not count. It tracks catches, units by fish, other loot, the Fishing skill level, unread lines and the last catch time for this watch.

Replaying all 60 recorded frames through `FishingWatch` with the real Medium OCR, cut to the two crops as live capture would deliver them: 6 catches (Raw Longjaw Mud Snapper x4, Raw Brilliant Smallfish x2), skill 7, 0 unread lines, no other loot, and the cast bar detected on 38 frames, all while the bar read `Fishing`. Managed checks cover the ABI replay of the fixture, line geometry and noise, cast-bar positives and scenery negatives, and the watch end to end with a colour-keyed fake OCR worker. A cast bar for another channelled spell would also count as evidence; reading the `Fishing` label would remove that.

## Fishing in Overview (2026-12-23)

Connect the game window in Live window status, set UI scale to 100 and choose **Review fishing**. The client must be exactly 3840 x 2036. Review lists the chat and cast-bar fields without capturing; **Watch without preview** starts the local OCR worker and the two fields. **Stop watching** or collapsing the live controls revokes both fields and clears the cards.

| Card | Meaning |
| --- | --- |
| Catches | Catches this watch; detail lists units by fish |
| Catches per hour | Catches over watch time including gaps; shown after 1 minute of watch time |
| Since last catch | Watch time since the newest catch |
| Fishing skill | Last Fishing skill-up seen this watch (the badge in the profession window is not read) |
| Other loot | Loot without fishing evidence, not counted as catches |
| Unread chat lines | Lines below 0.9 OCR confidence; detail shows frames and cast-bar frames |

Activity lists the eight newest catches, skill-ups and other loot with watch time. Nothing is saved to disk and no notification is sent. A managed shell test drives review, approval, both fields, the cards, Activity and the stop through the real view model with a fake OCR worker.

Next: a live session from the app, with mob loot mixed in; then catch notifications (P13.04) and optional history.
