# Native/Rust C ABI

Status: version 1 (P01.04). Header: `include/analyzer/analyzer_core.h` (plain C). Implementation: `rust/analyzer-ffi` (all `unsafe` code lives here) over the safe `AnalysisSession` in `rust/analyzer-core/src/session.rs`. C++ wrapper: `include/analyzer/pipeline.hpp` (`CoreSession`, `replay_events`). CMake builds the Rust static library with cargo and links it; no DLL is involved.

## Versioning

`ANALYZER_ABI_VERSION` (currently 1) is compiled into callers from the header. `analyzer_abi_version()` returns the library's version, and `analyzer_session_create` refuses any other version with `ANALYZER_ERR_VERSION_MISMATCH`. Incompatible changes bump the version. `analyzer_frame_desc` starts with `struct_size`: the library rejects descriptors smaller than version 1 (40 bytes) and ignores trailing bytes of larger ones, so fields can be appended without a version bump. `reserved` must be 0.

## Handles and ownership

- `analyzer_session*` is opaque. It is created by `analyzer_session_create`, owned by the caller and freed exactly once with `analyzer_session_destroy` (NULL is ignored). Using a handle after destroy is undefined behaviour.
- Strings are passed as UTF-8 pointer and length; no NUL is needed and the library copies what it keeps. A NULL pointer is allowed only with length 0.
- Frame pixels are borrowed for the duration of `analyzer_session_submit_frame` only; the caller keeps ownership.
- Event text is copied into a caller-provided buffer; the library never hands out pointers to its own memory, except the static strings from `analyzer_status_name`.
- No language-specific objects cross the boundary.

## Threading

One thread at a time per session. Different sessions may be used on different threads concurrently. Functions do not block and do not call back into the caller.

## Calls

| Function | Purpose |
| --- | --- |
| `analyzer_abi_version()` | Library ABI version. |
| `analyzer_status_name(status)` | Static name of a status, for diagnostics. |
| `analyzer_session_create(version, session_id, len, profile_id, len, mode, start_monotonic_ns, &out)` | Creates a session and queues `session.started`. Ids follow the event id rules; `mode` is live, replay or synthetic. |
| `analyzer_session_submit_frame(s, &desc, pixels, len)` | Validates the frame ([frame contract](FRAME_CONTRACT.md) and ordering) and queues its observations. |
| `analyzer_session_finish(s, reason, monotonic_ns)` | Queues `session.ended`; no frames are accepted afterwards. |
| `analyzer_session_next_event(s, buffer, len, &out_len)` | Moves the next event into `buffer` (size negotiation below). |
| `analyzer_session_destroy(s)` | Frees the session and unread events. |
| `analyzer_debug_panic(s)` | Test hook that panics inside the library to verify containment. Release packaging (P10) may remove it. |

Events are NDJSON lines following the [event stream contract](EVENTS.md); every line is validated by the producer before it is queued.

## Buffer size negotiation

`analyzer_session_next_event` writes one event, as UTF-8 without newline or NUL, and sets `*out_len` to its length:

- No event queued: `*out_len = 0`, returns `ANALYZER_NO_EVENT`.
- `buffer_len` too small (including a NULL buffer with length 0): nothing is consumed or written, `*out_len` = required bytes, returns `ANALYZER_ERR_BUFFER_TOO_SMALL`. Grow the buffer and call again.
- Otherwise exactly `*out_len` bytes are written, the event is removed and `ANALYZER_OK` is returned.

## Back-pressure

At most 1024 events are queued; one slot is always kept for `session.ended`. When the queue is full, `submit_frame` returns `ANALYZER_ERR_QUEUE_FULL` without consuming the frame; read events and submit it again. `finish` always fits.

## Status codes

| Code | Value | Meaning |
| --- | --- | --- |
| `ANALYZER_OK` | 0 | Success. |
| `ANALYZER_NO_EVENT` | 1 | No event queued. |
| `ANALYZER_ERR_NULL_ARGUMENT` | -1 | A required pointer is NULL. |
| `ANALYZER_ERR_INVALID_ARGUMENT` | -2 | Bad id, UTF-8, mode, reason, descriptor size or reserved field, or a frame id above 2^53-1. |
| `ANALYZER_ERR_VERSION_MISMATCH` | -3 | Caller and library ABI versions differ. |
| `ANALYZER_ERR_INVALID_FRAME` | -4 | The frame breaks the frame contract (format, size, stride, truncated pixels). |
| `ANALYZER_ERR_OUT_OF_ORDER` | -5 | Frame id not increasing, or time earlier than the previous frame or session start. |
| `ANALYZER_ERR_BUFFER_TOO_SMALL` | -6 | See negotiation. |
| `ANALYZER_ERR_QUEUE_FULL` | -7 | See back-pressure. |
| `ANALYZER_ERR_INVALID_STATE` | -8 | Session finished or poisoned. |
| `ANALYZER_ERR_PANIC` | -9 | A panic was caught inside the library. |

Rejected calls leave the session unchanged.

## Panic containment

Every exported function runs inside `catch_unwind`, so a Rust panic never unwinds into C or C++. The call returns `ANALYZER_ERR_PANIC` and the session is poisoned: every later call except `destroy` returns `ANALYZER_ERR_INVALID_STATE`. The panic message goes to stderr.

## First analysis: mean luma

Each submitted frame produces one `observation` with `signal_id` `frame.mean_luma`, `source` `pixel`, `entity_id` `capture`, `unit` `luma`, `quality` `valid`, `confidence` 1 and detector `frame_stats` v1. The value is the mean of the integer Rec. 601 luma `(77 R + 150 G + 29 B + 128) >> 8` over all pixels (row padding excluded), computed in integers and divided once in double precision, so every implementation gets the same value. `monotonic_ms` and `observed_at_ms` are the frame's `monotonic_ns` divided by 1 000 000.

## Build

CMake runs `cargo build -p analyzer-ffi --locked` (release for Release, dev for Debug) into `<build dir>/cargo` and links `analyzer_ffi.lib` with the system libraries reported by `cargo rustc -- --print native-static-libs`. Because Rust links the release CRT, all C++ configurations use `/MD`.

## Tests

- `tests/native/ffi_tests.cpp` (CTest `native.ffi`): version, status names, creation errors, NULL handling, size negotiation, frame validation, forward-compatible descriptor size, ordering, finish, back-pressure, panic containment and poisoning, and the replay pipeline.
- The pipeline replays `tests/fixtures/replay/basic` through the ABI twice, requires identical output equal to `expected_events.ndjson`, and checks every mean luma bit-exactly against the `luma_sum` column that `tools/FixtureGen` computes independently.
- `tests/managed/ReplayEventTests.cs` validates the same golden stream with the C# consumer and checks the same values: C++ replay to Rust analysis to C# session model, end to end.
- `rust/analyzer-core/src/session.rs` unit-tests the session logic without the ABI.
## Profile resolution (P04.03)

`analyzer_profile_resolve(abi_version, request, request_len, buffer, buffer_len, &out_len)` was added in ABI version 1. It is additive: a caller that needs it fails at load time against an older library. It is pure, needs no session, and is safe to call from any thread. analyzer-ffi is now also built as `analyzer_ffi.dll` (cdylib) next to the static library, for managed callers (`AnalyzerII.Core.Profiles.ProfileResolver`).

Request (UTF-8 JSON, at most 16 MiB, unknown keys rejected):

```json
{ "catalog": [{ "name": "demo/base.json", "text": "<profile JSON as a string>" }],
  "id": "demo-scaled",
  "local": { "name": "local/demo.json", "text": "..." },
  "target": { "width": 2560, "height": 1440, "uiScalePercent": 100 } }
```

`local` and `target` are optional. Documents are passed as strings so the resolver sees the original bytes (duplicate keys stay detectable). Result (UTF-8 JSON, no NUL):

- `{"ok": false, "error": {"path", "message", "source"}}`: resolution or validation failed (profiles/README.md).
- `{"ok": true, "chain": [...], "baseDigest": "fnv1a64:...", "profile": {...merged profile...}, "layout": {...} | null, "layoutError": {...} | null}`. `layout` has `target`, `exact`, `scaleNum`, `scaleDen`, `anchors` (`id`, `x`, `y`, `rgb`, `tolerance`) and `regions` (`id`, `x`, `y`, `width`, `height`, `anchors` as ids), all in client pixels. Without a target, both layout fields are null.

Status: `ANALYZER_OK` for every well-formed request, including profile and layout errors, which are data. `ANALYZER_ERR_NULL_ARGUMENT`, `ANALYZER_ERR_VERSION_MISMATCH`, or `ANALYZER_ERR_INVALID_ARGUMENT` for malformed JSON, unknown keys or an oversized request (`*out_len` = 0). Buffer negotiation as for events: on `ANALYZER_ERR_BUFFER_TOO_SMALL` nothing is written and `*out_len` is the required size. The call recomputes, so retry with the same request. Panics return `ANALYZER_ERR_PANIC`.

Tests: `rust/analyzer-ffi/src/profile.rs` (request/result shape, error data, malformed requests) and `tests/managed/ProfileTests.cs` through P/Invoke (chain, scaled layout equal to the shared fixture, reference identity, fixed-profile refusal, pinned and stale local overrides, unchanged baseline, version mismatch, malformed request, negotiation from empty and tiny buffers). The smoke test requires the native step first, because it copies the DLL from `build/native[-debug]/cargo/<config>/`.
## Offline health replay (P06.03)

`analyzer_fishing_step` is additive in ABI v1 and pure, with the same size negotiation and status codes as profile resolution. Request: `{"version":1,"state":null|{...},"atNs":n,"castSeen":bool,"lines":["..."]}` with at most 32 lines of at most 256 characters; null state primes a new watch. Result: `{"state":{...},"events":[{"kind":"catch"|"loot"|"skillUp","item":..,"quantity":..,"level":..,"atNs":..}]}`. The caller keeps the returned state for the next frame. A state with a cast time after `atNs`, more than 64 remembered lines, unknown fields or another version is invalid. See [Fishing](FISHING.md).

`analyzer_health_replay` is additive in ABI v1. It shares the profile resolver's caller-owned UTF-8 request/result buffers, size negotiation, status codes and panic containment. The pure call accepts up to 4 MiB including the wrapper: `{"rule":{"percent":true,"low":3000,"gap":500,"samples":2,"staleMs":1500},"replay":{"version":1,"ticks":[]}}` (replace the empty array with at least one tick). Percent thresholds and gaps are basis points; absolute thresholds are whole HP. Invalid rules or malformed replay return `ANALYZER_ERR_INVALID_ARGUMENT`. Result is an array of tick arrays with id, role, ageMs, confidenceBp, current, maximum, percentBp, belowOneBp, source, trend, status and alert. Nullable measurements are unknown, not zero. See [health](HEALTH.md) for limits and semantics. Each call owns its temporary history; no session, files or callbacks. Managed code runs both size query and fill off the UI thread.

P06.04 additive v1 fields: optional rule booleans healAllies, controlEnemies and simulate default to false and are supplied by the caller, not by the replay file. Cards return nullable recommendation (Heal or Control) and simulation (Queued, Simulated or Cancelled) strings. See HEALTH.md for tick timing and cancellation. No additional entry point or session state.

## Offline threat replay (P07.03)

`analyzer_threat_replay` is additive in ABI v1. The stateless synchronous call uses the same caller-owned UTF-8 buffers, size query, error codes and panic boundary as profile resolution. Pass one strict version 1 replay (see THREAT.md) up to 4 MiB, 1..7200 half-second ticks, 64 roster members, 64 rows per tick and 16384 total rows. Malformed files or invalid configuration return `ANALYZER_ERR_INVALID_ARGUMENT`; unavailable observations are frame data. No input-supplied advice is accepted. Result fields: metric, watch, low, reset, minScoreBp and frames. Each frame carries target, ageMs, basis, status, optional tank and advice, and ordered rows with position, rank, id, role, relationship, scoreBp, metricBp, raw, percent and trend. Missing values are null or absent. WPF runs both query and fill off the UI thread, with a 16 MiB response cap. No session, live capture or callbacks.

P08.05 additive threat replay v1 result: each row includes nullable chartValue. It is the original decimal string for the configured metric only if the tracker accepts the entity association, metric score and basis. The first valid observation can have a chartValue before a trend exists. Raw and percent remain diagnostic fields; never substitute them for a missing chartValue.

## Anchored bar strip (P08.09, additive ABI v1)

analyzer_bar_measure(version, request, request_len, frame_id, monotonic_ns, pixels, pixels_len, out_bp) borrows both inputs synchronously. UTF-8 request (max 4 MiB) has profile (resolved profile JSON as a string, revalidated by Rust), detector (ID), target (width, height, uiScalePercent), x, y, width and height (physical client strip). IDs and timestamps must be nonzero. Supply exactly width * height * 4 tightly packed BGRA8 bytes, 1..4096 by 1..32. Output is a separate aligned uint16_t. Only OK writes basis points; NO_EVENT means insufficient evidence. Errors never establish a reading. The caller owns authorization, generation, deduplication and freshness; this pure measurement neither emits an event nor estimates a confidence score.

analyzer_bar_sample adds a separate writable uint8_t out_mode after out_bp, disjoint from all other buffers. On OK both outputs are written: mode 0 generic, 1 rested XP, 2 normal XP. Neither output is valid on failure or NO_EVENT. analyzer_bar_measure remains available for position-only consumers and uses the same ambiguity checks.

_analyzer_xp_bar_rise_ (ABI v1) borrows four consecutive aligned analyzer_xp_position records from one watch, oldest first (uint64 frame ID and capture ns, uint32 basis points and mode per analyzer_bar_sample). Caller excludes duplicate surfaces, clears history on unknown, expiry, dropped analysis or scope change, and supplies staleAfterMs in nanoseconds. OK requires strictly increasing nonzero IDs and capture times, adjacent intervals below that lifetime, one XP mode and two equal positions followed by two equal higher positions. Otherwise NO_EVENT; null/version errors use standard statuses. No retained pointers or confidence estimate.

_analyzer_xp_bar_pace_ (ABI v1, additive) accepts confirmed-rise basis points, active nanoseconds, current position and warm-up. It writes basis points of the current level per active hour and seconds to a full bar, with NaN for unavailable values. OK indicates a rate exists, including zero without an estimate. NO_EVENT indicates no rate, including zero active time, incomplete warm-up or gains above 10000.

The caller supplies the observation window. [BarPaceTracker](../desktop/AnalyzerII.Core/Shell/LiveBar.cs#L42-L83) excludes time across a gap or mode change while retaining accumulated eligible time and gains. Watch start and observed decreases establish baselines. This differs from the earlier comment on the Rust arithmetic helper. The current watch uses five active minutes of warm-up. All inputs are bar-relative.

_analyzer_award_lines_, _analyzer_award_advance_ and _analyzer_award_finish_ (ABI v1, additive, P32.01/.02) find and count floating award text such as `XP: 60`. Lines: one calibrated colour (0xRRGGBB, per-channel tolerance) and glyph height; a line is complete when two prefix glyphs, a colon and 1-7 digit glyphs are visible, and then carries a padded digit box for the OCR worker. Partial lines (occluded, fading) prove presence only. Tracks: exactly 8 caller-owned 56-byte slots; a line within 3 glyph heights sideways and 6 vertically continues the nearest track; a track lives `max_life_ns` from its first sighting, through occlusion. An award is emitted once, identified by its first frame, after `confirm_reads` matching reads plus one per disagreeing read; an award that ends unconfirmed is emitted with `readable = 0` (amount unknown). Frames and times must increase (OUT_OF_ORDER). Too many simultaneous lines is QUEUE_FULL; errors leave the tracks unchanged. Known limit: two equal awards at one spot that never share a frame and start within `max_life_ns` count once.

_analyzer_number_lines_ and _analyzer_number_advance_ (ABI v1, additive) find and count floating numbers without a prefix, such as damage dealt above a target or damage taken on a portrait. Lines: one calibrated colour and normal digit height; glyphs from 0.6x to 1.8x that height count, so pop-in and enlarged (critical) text is kept while small labels and wide shapes are not. Glyphs of one number share a baseline within a quarter of their height and sit less than 0.6 heights apart; a narrow glyph (a "1" whose flag is antialiased away) down to 0.6x the tallest joins, while a normal digit never joins an enlarged one. More than 7 glyphs is a word and is dropped. Each 40-byte analyzer_number_line carries the padded box to read and its tallest glyph_height. Tracks and events are the award ones (end them with analyzer_award_finish); advance differs only by its value gate: a read continues only a track that already holds the same value, so a different number or an unread candidate (spell sparkle) never absorbs it, and there is no camera hand-off. Callers count unreadable events as unknown, not zero. Known limit: two equal numbers at one spot within `max_life_ns` count once.

### Combat HUD plan (additive v1)

analyzer_hud_prepare(version, request, request_len, out_plan) takes UTF-8 JSON (max 4 MiB) with profile (resolved profile JSON string), detectors (ordered list of IDs), target (width, height, uiScalePercent) and x, y, width, height of one physical crop (1..4096 by 1..2160). Every named detector must be enabled, a calibrated colorCoverage without normalXp or a colorState, and lie with its anchors inside the crop; otherwise NO_EVENT and nothing is prepared (never a silent subset). analyzer_hud_read(plan, frame_id, monotonic_ns, pixels, pixels_len, readings, capacity, count) reads tightly packed BGRA8 of exactly that crop and writes one 12-byte analyzer_hud_reading per detector in request order: kind 0 unknown (an anchor failed, the view was invalid, a fill was not one clean prefix, or two states tied), 1 fill with basis points, 2 no fill colour at all, 3 state with its index, 4 no state reached its minimum (coverage_bp is then the best state's coverage). Capacity below the detector count is BUFFER_TOO_SMALL. analyzer_hud_release(plan) once after all reads (null is a no-op). Meaning (a red ring is combat, a missing border is no target) belongs to the caller; see [Combat HUD](COMBAT_HUD.md).

_analyzer_rolling_rate_ (ABI v1, additive, P16.03) computes one rate over (max(now - window, since), now] from caller-owned covered spans (16-byte [start, end) pairs, ordered, non-overlapping, ending by now) and timed gains (16-byte at/amount, ordered, not after now). `since` is the scope start (watch start or last confirmed baseline), so a window never spans a level restart. Gains at or before the window start are outside it. The 40-byte result has one numerator and two denominators: covered time (active) and wall time since the window start, gaps included (elapsed). NO_EVENT when covered time is zero or below warm-up, or the input is inconsistent; the result is then untouched. A zero gain with enough coverage is a measured zero. At most 65,536 spans or gains per call (INVALID_ARGUMENT).

_analyzer_ledger_reconcile_ (ABI v1, additive, P17.01) reconciles a caller-owned slice of 40-byte entries (source, sequence, capture_ns, amount, signal, kind) for one signal; source 0 aggregates all sources. Identity is (source, sequence, kind) within the signal: a repeat is a duplicate (first wins), equal amounts at different identities are separate events. Gains need a positive amount; gap and baseline need zero. Zero source/sequence/time, unknown kind or a decreasing sequence within a source are rejected. Gaps never change totals; a baseline restarts since_baseline only. Totals saturate. At most 2^20 entries per call (INVALID_ARGUMENT); entries may be null only with len 0.

### Prepared bar reader (P08.09, additive v1)

Use analyzer_bar_prepare(version, request, request_len, out_plan) with the same JSON and limits as analyzer_bar_sample. Only OK writes an owned opaque plan. A valid profile without a usable detector, exact layout or complete strip returns NO_EVENT. The plan copies only the calibrated track, fill settings, anchor checks and dimensions. No input pointers, frame data or profile JSON are retained.

analyzer_bar_read(plan, frame_id, monotonic_ns, pixels, pixels_len, out_bp, out_mode) uses the same pixel and output contracts as analyzer_bar_sample. Every read rechecks the supplied frame and anchors. State such as grant identity, duplicate filtering, capture age and discontinuities stays with the caller. Call analyzer_bar_release(plan) once after all reads finish (null is a no-op). The desktop uses SafeHandle to protect in-flight reads during cancellation. Rebuild the plan for each new grant.
