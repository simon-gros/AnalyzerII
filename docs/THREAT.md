# Threat meter evidence v1 (P07.01)

`analyzer_core::threat::Layout::read` synchronously reads one borrowed BGRA8 frame with a caller-provided OCR provider. No capture, retained image, model downloads, background work or action requests. The caller runs it off the UI thread. Results carry frame ID, monotonic nanoseconds and borrowed pseudonymous IDs; never raw label strings. Provider scores are not calibrated probabilities.

## Calibration and failure handling

- Configure meter visibility, 1..64 top-down slots and per-column guards in physical client pixels. Supply 1..64 anchors per guard. Only use stable pixels that distinguish the expected meter, populated slot and unobscured field respectively. A bad frame or missing meter returns `Unavailable`. A hidden slot is skipped without renumbering; no visible slots means no row evidence, not zero threat.
- Each slot needs a label and at least one of raw or percentage. Printed rank is optional. Field rectangles must be in bounds, disjoint and share a horizontal scanline within a row. Row bands cannot overlap. Malformed geometry or alias configuration returns `InvalidLayout` before OCR.
- Map up to 256 private labels to stable IDs by exact case-sensitive match after outer whitespace trimming. Unknown, fragmented or low-score labels leave the row anonymous. Multiple visible matches for one ID invalidate all such associations. Anonymous measurements are not attributable to a party member. No state follows a slot across frames.
- The shared `ocr::field` reader requires a visible, single-fragment crop. Configure a positive confidence floor (1..10000 basis points); absent scores, provider errors or ambiguous reads suppress only that field. Use the existing locale and preprocessing settings. Never concatenate fragments or guess units.

## Interpretation

`position` is the one-based calibrated slot. `rank` is only a printed positive integer. Ties are preserved. `raw` is an unsigned decimal quantity without suffix. `percent` requires a percent sign and uses decimal percentage points, not a fraction. Both use `Number` (coefficient / 10^scale). Leader-relative percentages cannot exceed 100; threshold-relative percentages can. Unspecified basis preserves displayed evidence without claiming a denominator. Never derive one column from another, infer rank from order or infer tank from leader. Relationship and role remain unknown until P07.02 association evidence.

Synthetic tests use pixel-indexed OCR responses and padded rows, not representative client imagery. They verify extraction and abstention, not model accuracy. Target identity, freshness, trends and recommendations are outside this single-frame contract.

## Role-aware tracking v1 (P07.02)

Create `threat::tracking::Tracker` per session, calibration, rule and roster epoch. It borrows up to 64 configured assignments keyed by stable entity ID. Call `update` serially with caller-supplied monotonic nanoseconds, verified target ID and the current meter (None on loss). It consumes the meter and returns the annotated rows in their original order with parallel association scores and trends. No I/O, timers, role inference from rank, actions or recommendations.

- Association requires an exact recognized ID. Its score is the lower of configured assignment strength and provider label score in basis points, not a probability. A score below `min_score_bp` withholds relationship and role. The metric must independently meet the same floor. Exactly one configured self/party tank must be visible and qualified. Other entities cannot become the tank. Role assignments come from the supplied roster, not automatic icon detection.
- `Raw`, `LeaderPercent` and `ThresholdPercent` are distinct. Percent rules require matching basis; no fallback. `TankValue` compares the tank alone. `TankMargin` subtracts the highest other configured self/party value from the tank value. At least one competitor and complete configured group evidence are required. A tie yields zero margin; negative margin is valid. This calculation never selects a leader by row order.
- Thresholds are exact nonnegative decimals in raw units or percentage points. Enter at or below low, remain active until at or above reset (strictly greater than low). Only `Entered` is a new warning. Invalid or missing evidence yields `Unknown` and clears the latch. Trend compares the selected metric by ID with the immediately preceding accepted frame; no interpolation.
- `Missing` distinguishes absent/empty meter, missing target, stale frame, invalid rows and out-of-order time or frame IDs. Age at or above `stale_ns` is stale. Loss, target changes and stale gaps clear history. Watermarks survive loss; use a new tracker if capture sequence numbers restart. Never reuse a previous report after an error.
