# Fishing (P13)

Status 2026-12-23: calibration only. One authorized recording (60 frames, one per 3 s, 3840 x 2036, 100% UI scale) was analysed offline. No catch counter is implemented yet.

## What is on screen

| Element | Where (3840 x 2036) | What it shows |
| --- | --- | --- |
| Chat, General tab | about x 55-810, y 1480-1800; 8 visible lines of about 32 px | System and player messages. Lines fade after a while without new chat. |
| Catch line | chat | Green `You receive loot:` followed by the white item name in brackets, e.g. `[Raw Longjaw Mud Snapper]` |
| Skill-up line | chat | Blue `Your skill in Fishing has increased to N.` |
| Other system lines | chat | `You create: [...]` (crafting, same green), `Your skill in Cooking ...` (blue) |
| Fishing cast bar | about x 1629-1971, y 1611-1650 | Green channel bar labelled `Fishing` while the line is out |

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

Next: implement the recognizer and deduplication in Rust against this fixture, requiring exactly the 6 catches above.
