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

## Offline panel (P07.03)

Open **Threat replay** and select **Synthetic demo** or a local v1 derived replay. Play advances every 500 ms. Previous, Next and Restart pause on a precomputed frame, so seeking never re-evaluates a crossing. The panel shows slot order, printed rank, configured relation and role, association and metric scores, raw and percent fields, and trend for the active metric. The header identifies the rule, percentage basis, target, tank and age. Unavailable frames clear rows and guidance. A visible meter with insufficient role or metric evidence is distinct from a missing one.

The Rust tracker evaluates the whole file off the dispatcher, with a new tracker per call. Only `Entered` with a qualified tank produces a contextual defensive suggestion. It is not ability readiness, a simulated request or an external action. A latched warning does not repeat the suggestion. Reloading a failed file clears the old display.

Use `tests/fixtures/threat/demo.json` as a template. Supply pseudonymous IDs and derived measurements only. `metric` is Raw, LeaderPercent or ThresholdPercent; `watch` is TankMargin or TankValue. Decimal quantities are unsigned dot-decimal strings without suffixes. Scores are integer basis points. Each tick contains the verified target ID (or null), ageMs, basis (Leader, Threshold or Unspecified) and rows in increasing physical position. Empty rows indicate loss. Omit unknown readings; never substitute zero. Roster assignments provide relationship, optional role and scoreBp. Each row has optional rank, id, labelBp, raw, percent and metricBp (score for the watched metric). Choose staleMs longer than the normal sample interval to preserve continuity; observation timestamps must advance. See ABI.md for limits.

## Defensive request trials v1 (P07.04)

`threat::simulation::DefensiveTrial` is a Rust-only synthetic harness. It owns a threat tracker and the P05.04 closed ability simulator, with one configured self-only defensive ability and a positive TTL in milliseconds. Use a fresh instance per roster, calibration and session. No desktop playback, recommendation text or live input can trigger it. External execution remains gated by P09.

Pass synchronous synthetic frames serially to `tick`: monotonic time in nanoseconds, verified target ID, meter, manual activity and one ability reading. Missing evidence is `None`. Meter and ability must share the current timestamp and frame ID. The configured score floor also applies to the ability observation. Unknown manual activity, stale or mismatched evidence, insufficient confidence, incomplete context and blocked readiness cannot authorize a request.

- Only a new warning for a qualified self tank can queue. A party tank can receive panel advice but cannot authorize a self-only trial. `Report::low_now` distinguishes an actual low value from a warning latched in the reset gap.
- Confirmation requires a new frame, uninterrupted warning on the same target, still-low metric and renewed readiness. Loss of eligibility cancels rather than retries. A target change or stale gap cannot confirm an earlier request. A valid cooldown transition outside a warning still rearms the simulator for a later readiness cycle.
- Results use the ability simulator's `Step` and `Outcome`. `PolicyBlocked` means the threat condition was not eligible. Expiry wins at the deadline. Stop or clock regression terminates the trial. Synthetic success is not evidence that an external action occurred.

## Party history (P08.05)

The offline replay panel charts the last 60 half-second ticks on the current target. Each trace follows a stable ID, configured role and self/party relationship, independent of screen slot or rank. Up to six traces are shown, tank first and then by first appearance. Additional traces are counted. A changed or unknown target breaks history. Missing, stale, unqualified and wrong-basis readings leave gaps. Zero remains a valid observation.

The chart shows individual threat values, not the warning margin. All traces use one metric: raw threat, leader percentage (0-100), or threshold percentage (may exceed 100). Only plotting uses floating point; the readout retains the input decimal string. Toggle series in the legend and inspect points with the mouse or Left/Right, Home and End. Warning evaluation stays in Rust.
