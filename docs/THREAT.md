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
