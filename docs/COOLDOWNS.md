# Per-ability cooldown model v1 (P05.01)

`analyzer_core::cooldown::Tracker` is a synchronous, in-memory reducer. The analysis worker owns one tracker per stable profile-style ability ID per capture epoch. Recreate it on stream change, reconnect, replay seek or profile replacement. Do not mix clocks or reuse a slot ID for a different ability. No pixels, raw text, system clock, I/O or actions are involved.

1. Construct with an ID, minimum score in basis points (0..10000), and stale timeout in milliseconds (1..86400000). A missing score passes only a zero floor. Scores are not calibrated probabilities.
2. Call `observe` once per processed frame with its validated descriptor and the consolidated observation. An ambiguous observation must be `Unknown`, not a skipped update. With no frame, let evidence age. Invalid scores, inconsistent timers and frame order errors leave the last sample unchanged. Treat a rejected new reading as an error, not fresh evidence. Frame IDs must strictly increase; capture times may tie.
3. Call `snapshot` with monotonic nanoseconds on the same timeline. `last` retains observed state, duration, score and frame identity for diagnostics. `freshness` describes sample age, not quality. Use `current` for the effective state. Missing evidence, age at or beyond timeout, insufficient confidence or expired duration yields `Unknown`. Querying before the last observation is an error.

Only `Active` and `Cooldown` may carry observed remaining milliseconds. A missing duration means the state was seen without a readable timer. `estimated_remaining_ms` rounds a positive remainder up to whole milliseconds; expiry removes the estimate and never implies `Ready`. New evidence may shorten, extend or clear the countdown. `Unavailable` is distinct from unknown. An explicit `Ready` observation is not permission to act.

P05.02 owns recognition and shared cooldown/resource/casting distinctions; this model does not detect or schedule actions. Run `cargo test --locked --offline -p analyzer-core cooldown::` for deterministic synthetic transitions.
