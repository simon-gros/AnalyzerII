# Recognition profiles v2 (P04.01, P04.02)

[Demo](demo/base.json) is synthetic, replay-only and disabled. [JSON Schema](profile-v2.schema.json) is a Draft-07 structural check for editors. The authoritative load path is `analyzer_core::profile::Profile::parse(bytes)`; do not deserialize directly or rely on schema validation alone. Rust checks cross-field constraints and duplicate keys. Parse synchronously off the capture thread. The result owns its data. Validate any edits before publishing a new immutable snapshot; on error retain the previous valid snapshot and show `path` plus `message` locally. No file writes, capture, model loading or execution occur here.

- UTF-8 JSON object, at most 1 MiB. Use integer literals, no unknown properties. Version 1 was provisional: recreate from the v2 demo and recalibrate rather than inferring missing settings. IDs are lowercase ASCII identifiers, unique per collection. Each collection has 1..256 entries. References are exact and case-sensitive.
- `reference` describes the calibrated physical client dimensions and UI scale, not monitor DPI. Coordinates are absolute top-left client pixels, right/bottom exclusive. Every region must fit and name distinct existing anchors. Anchors are expected RGB triples with inclusive per-channel tolerance; a tolerance accepting every color is invalid. All referenced anchors must match. Do not apply a layout to a different scale or resolution unless its `scaling` mode is declared (see below) and the scaled anchors are verified.
- `source` is `replay` or `live`, never a selector or authorization. `enabled` is required and represents intent only. An uncalibrated detector, unavailable template or missing binding must stay inactive. Keep private layouts and target selectors local. Never commit personal recordings or recognized messages.
- `ocrNumber` expects `count`, `milliseconds` or `basisPoints`; `colorCoverage` expects `basisPoints`; `iconPresence` expects `boolean` (0/1). One percentage point equals 100 basis points. Thresholds use integer units. Enter at or above `threshold`, leave at or below `threshold - hysteresis`, retain prior state between them. Hysteresis is positive and cannot exceed threshold.
- `confidenceFloorBp` is a score floor on 0..10000, not a probability. A missing score cannot satisfy a positive floor. `staleAfterMs` is monotonic age since the last accepted observation, at least `pollIntervalMs` and at most one day. Stale or missing evidence must not become zero. These are configuration contracts, not a running evaluation loop.

Run `cargo test --locked --offline -p analyzer-core profile::` from the repository root. The tests consume the checked-in demo layers and the layout fixture and mutate copies in memory.

## Scaling, inheritance and local overrides (P04.02)

**Placement.** `attach` (anchors and regions, default `topLeft`) is one of `topLeft`, `top`, `topRight`, `left`, `center`, `right`, `bottomLeft`, `bottom`, `bottomRight`: the client-rectangle point an element keeps its offset from. Coordinates stay absolute reference pixels; the offset is derived from them, so existing v2 files keep their meaning.

**Scaling.** `scaling` (default `fixed`) decides how `Profile::layout(Target { width, height, uiScalePercent })` maps geometry onto a measured client size and the user's UI scale setting. `fixed` accepts only the reference and otherwise fails with path `scaling`. `uiScale` scales offsets and sizes by target/reference UI scale. `uiScaleHeight` also multiplies by the client height ratio, and `uiScaleFit` by the smaller of the width and height ratios. The scale is an exact integer ratio (`scale_num / scale_den`). Each region edge maps to `attach + (edge - attach) * scale` and is rounded once, half up. Anchors map their pixel centre and floor. The reference target maps onto itself exactly (`exact`). An element that would leave the client or collapse to zero size is an error (`regions[i].width`, `regions[i].x`, `anchors[i].x`, ...), never clipped. Colours and tolerances are unchanged; scaled anchors can land on antialiased pixels, so verify them on the actual client before enabling a detector. The mode is a declared model of how a layout scales, not proof that the target application follows it. Shared cases: `tests/fixtures/profile_layout.tsv` (expected values computed by hand).

**Inheritance.** `profile::resolve(catalog, id, local)` takes borrowed documents (`Document { name, bytes }`) and returns `Resolved { profile, chain, base_digest }`. It does not read or write files. A layer is a v2 object with `id` and optional `extends: "<parent id>"`. Only the merged result must be a complete profile. Merge, from the root to the requested profile:

- Objects merge key by key, and a later layer replaces scalars and non-keyed arrays (`rgb`, a region's `anchors`) whole.
- `anchors`, `regions` and `detectors` merge by `id`. A matching entry merges field by field, a new entry is appended after inherited ones, and `{"id": "...", "remove": true}` (nothing else) deletes an inherited entry. Removing an unknown id is an error.
- `null` is rejected everywhere; omit a field or remove an entry instead. Duplicate keys, duplicate ids in a layer, other schema versions, unknown or duplicated profile ids, cycles and chains deeper than 8 layers are errors.
- The merged result is validated by `Profile::parse`. Errors report the merged path and `source`, the document that last set that field. When a valid edit makes an inherited value invalid (for example `pollIntervalMs` above an inherited `staleAfterMs`), `source` names the layer that set the reported field.
- Catalog order does not affect the result. Broken unrelated documents are ignored unless the requested id cannot be found.

**Local overrides.** A local override is applied last and keeps user changes out of tracked baselines:

```json
{ "schemaVersion": 2, "overrides": { "id": "demo", "digest": "fnv1a64:<16 hex>" }, "detectors": [{ "id": "meter.value", "enabled": true }] }
```

It may not contain `id` or `extends` and uses the same merge rules. `digest` must equal `Resolved::base_digest` of the tracked chain it was saved against: FNV-1a 64 over canonical JSON with sorted keys. This is change detection, not a security hash. If the baseline changes, resolution fails with path `overrides.digest` until the override is reviewed and saved again; it is never silently reapplied. Keep overrides under user-local configuration, not in `profiles/`.

Example: [demo/scaled.json](demo/scaled.json) extends the demo with `uiScaleHeight`. Its detector stays disabled.
## Defaults and user-local profiles (P04.04)

- Tracked profiles are neutral baselines: [demo/base.json](demo/base.json) and [demo/scaled.json](demo/scaled.json) are synthetic and replay-only. [defaults/starter.json](defaults/starter.json) (`starter`, source `live`, `fixed` 1920x1080) is a placeholder layout meant only to be extended and calibrated locally. **Every tracked detector is disabled**; `profile::layers::tests::tracked_profiles_resolve_with_detectors_disabled` loads every tracked profile, requires it to resolve and fails if any detector is enabled. Never add real target layouts, selectors or captured colours here.
- User-local profiles live in `%LOCALAPPDATA%\AnalyzerII\profiles\local\*.json` and are named `local/...` in diagnostics (tracked ones `profiles/...`). They may `extends` tracked profiles. Reusing a tracked id is an error (`id`, source naming the local file), never a silent replacement. `AnalyzerII.Core.Profiles.ProfileCatalog` loads both folders, refuses a local folder inside the tracked one, and creates local profiles (`CreateLocalProfile(newId, baseId)` writes `{"schemaVersion":2,"id","extends"}` after checking that it resolves; it never overwrites).
- Local overrides (`...\profiles\overrides\<id>.json`) apply on top of any profile, tracked or local, and are digest-pinned as described above. Saves and exports refuse the tracked folder.
- Enabling a detector is always an explicit user edit in a local profile or override; inherited detectors stay as the baseline left them (disabled).
## Horizontal bar calibration (A1 / SA04)

An enabled colorCoverage detector requires unit basisPoints and a fill object. Disabled placeholders may omit fill. Other kinds cannot use it. Example synthetic fill:

~~~json
{"rgb":[255,0,0],"tolerance":2,"direction":"leftToRight","dividerColumns":[2,7]}
~~~

Use a one-pixel-high region at least two pixels wide. RGB tolerance is inclusive per channel. Direction is leftToRight or rightToLeft. List divider offsets as strictly increasing zero-based physical columns from the left, even for reverse fill. Do not mask either endpoint. Use [] for a solid track. The array replaces the inherited mask as a whole. Review existing enabled colorCoverage profiles before migrating: absent calibration now fails validation.

Rust Profile::live_bar_bp uses the exact reference size and app scale only, a physical client crop origin, and the same frame for every anchor and the track. It reports the contiguous fill endpoint divided by the full track width, floored to basis points. Internal masked dividers retain their physical length. An obscured endpoint, detached fill, absent fill, sub-basis-point positive, incomplete crop or failed anchor returns no reading. No fill alone cannot prove zero. This is geometric evidence only, not absolute HP, XP earned or a confidence score. Authorization, freshness, deduplication and event publication remain caller responsibilities.

## Colour states (combat HUD)

A colorState detector classifies a small region by which calibrated colour covers it: unit count, value is the index of the winning state. An enabled one requires 1-8 states; disabled placeholders may omit them, and other kinds cannot use them. Each state has an id, an RGB with inclusive per-channel tolerance (not matching every colour) and minCoverageBp, the share of region pixels that must match. The state with the highest coverage at or above its minimum wins; none reaching it is "no state", two tied winners or a failed anchor is unknown. Example (portrait ring):

~~~json
{"id":"player.combat","kind":"colorState","region":"player.ring","unit":"count","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
 "states":[{"id":"combat","rgb":[220,30,20],"tolerance":45,"minCoverageBp":5000},{"id":"idle","rgb":[215,175,120],"tolerance":55,"minCoverageBp":5000}]}
~~~

A single-state detector reads presence: "no state" on a visible panel means absent (for example no target frame), so anchor it to a panel that stays visible. The desktop combat HUD reads detectors and state ids by convention; see [Combat HUD](../docs/COMBAT_HUD.md).

### Optional rested and normal XP colors

Only for a verified two-state XP track, add a normalXp object inside fill. The primary RGB and tolerance then identify rested XP. Example synthetic alternate: {"rgb":[160,40,180],"tolerance":5,"rowOffset":-1}. The signed vertical offset is relative to the primary row; zero means the same row. The two inclusive color ranges must be disjoint. Both rows must fit the reference and authorized strip. They share the horizontal extent, direction, anchors and divider columns.

Only one color may form a valid fill; the other must be absent. Mixed, incomplete or ambiguous evidence means unknown for both mode and position. Omit normalXp for generic bars. A mode change alone is not progress, a rate multiplier or a measurement of remaining rested XP.
