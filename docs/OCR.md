# OCR provider v1 (P03.01)

`analyzer_core::ocr::read` validates a frame and a client-relative physical rectangle, then lends the selected BGRA8 rows to a synchronous provider on a worker thread. Padding and neighboring pixels are excluded. Results carry frame id, monotonic nanoseconds, region, provider, language and ordered lines. Bounds are optional region-relative physical pixel rectangles. Confidence is optional in [0,1], not an accuracy guarantee. Invalid geometry, blank line strings or invalid scores reject the whole result. An empty successful result means no text; provider failure and the string `0` are distinct. Text is transient: no serialization, persistence or event publication here.

The scripted fake exists only in core unit tests. `analyzer-windows-ocr` uses Microsoft windows 0.62.2 (MIT OR Apache-2.0) with installed Windows.Media.Ocr languages. No language packs, model weights or system binaries are bundled. Word rectangles form line bounds; Windows exposes no confidence. No OCR engine is loaded by the native replay path.

Run `cargo test --locked -p analyzer-core ocr::` and, with en-US installed, `cargo test --locked -p analyzer-windows-ocr -- --ignored --nocapture`. The latter checks a blank region and an original synthetic 28739 glyph strip, and separately reports a harder block-tail variant. These are development diagnostics, not held-out accuracy estimates.

## Accuracy-first local provider

With the `medium` feature, `analyzer_ppocr::open_preferred(root, fallback_language)` selects **PP-OCRv6 Medium** with DirectML requested and CPU execution allowed. The selected engine and optional startup fallback reason are visible to the caller. Pass `None` to require Medium or `Some("en-US")` to explicitly allow installed Windows OCR if startup fails. Never silently replace a blank reading with another engine's guess. Recognition scores are model outputs, not calibrated probabilities. Do not treat an unverified line as a confirmed measurement. No live UI or FFI routing is implied.

Only an explicitly supplied local model directory is used. Size and SHA-256 pins in `rust/analyzer-ppocr/src/cache.rs` match the oar-ocr-core 0.11.2 registry for `pp-ocrv6_medium_det.onnx`, `pp-ocrv6_medium_rec.onnx` and `ppocrv6_dict.txt`. No automatic model or runtime download. The detector uses Medium preset thresholds; if no boxes are found on a line-shaped image, try whole-line recognition. Disable the optional feature for the normal offline replay build.

Build on Windows x64 with Rust 1.95+, the Windows SDK, compatible preinstalled static ONNX Runtime with DirectML, and the dependencies in Cargo.lock. Set `ORT_LIB_LOCATION` to the directory containing onnxruntime.lib and make the matching DirectML.dll available. Set `ANALYZER_OCR_MODELS` to the verified local directory. With cached dependencies:

```powershell
$env:ORT_SKIP_DOWNLOAD = '1'
cargo test --locked --offline -p analyzer-ppocr --features medium
cargo clippy --locked --offline -p analyzer-ppocr --features medium --all-targets -- -D warnings
cargo run --locked --offline -p analyzer-ppocr --features medium --example compare
cargo run --locked --offline -p analyzer-ppocr --features medium --example compare -- --holdout
```

The comparison renders synthetic labels in memory using installed fonts. Exact equality includes case and punctuation. Model selection set: 32 Segoe UI/Consolas light/dark samples plus two block digits strips. A second set uses different labels, Arial/Calibri and three different sizes. Two solid blank controls must return no Medium text. No private captures or fonts are stored.

2026-12-14 local results: Windows en-US 29/34 and 56/72; Medium 34/34 and 72/72. Before enabling the line retry, Medium scored 32/34. The second set was run after choosing the policy, not used to tune it. These tests are synthetic and not the representative P03.05 accuracy gate. No claim of exclusive GPU execution, real-world accuracy, or latency parity.

Licensing: upstream [detector](https://huggingface.co/PaddlePaddle/PP-OCRv6_medium_det) and [recognizer](https://huggingface.co/PaddlePaddle/PP-OCRv6_medium_rec) cards list Apache-2.0. oar-ocr 0.11.2 and ab_glyph are Apache-2.0; ort rc.15, image and sha2 are MIT OR Apache-2.0. Local use only here: no weights, dictionary, fonts or runtime binaries distributed. Review redistribution notices and conversion provenance before packaging.

## Region analysis (P03.02)

Use `analyzer_core::ocr::region::analyze` with a validated frame, client rectangle, provider and per-region `Settings`. The default path borrows original pixels. Optional integer enlargement (1–4x) replicates pixels; black/white points clamp and stretch each color channel, preserving alpha. Transformed buffers are limited to 128 MiB and the frame dimension cap. The configured language must match the opened provider tag, ignoring ASCII case (e.g. en-US or mul); choose the language when opening the engine. No implicit engine switch.

Output boxes are in original physical client pixels, not enlarged or desktop coordinates. Rows are ordered top-down, fragments left-to-right. A fragment needs vertical overlap of at least half the taller height with the current row anchor. Boxes without geometry remain separate. Only `keep_text: true` retains strings in analysis results; the lower-level provider API is transient. No text is automatically logged.

`NumberFormat` accepts one complete signed ASCII decimal with an explicit dot or comma convention. Thousands grouping is disabled by default; enabling it permits the opposite separator in groups of three. `Number` retains an exact signed i64 coefficient and a scale up to 18. Malformed punctuation, unsupported letters, overflow, and ambiguous multi-fragment fields return no single value. A parsed number is not proof of recognition accuracy.

The `compare` example runs this path on both providers. Add `--enhance` after `--` (optionally with `--holdout`) for 2x scaling and levels 28–218. Ground truth for numeric fields is defined independently from the parser. On the two synthetic sets combined, unmodified Medium yielded 106/106 exact strings and 74/74 exact numbers. Enhancement yielded 103/106 and 72/74 with two numeric abstentions. Neither setting emitted a wrong number. Use enhancement only after testing the intended region; these samples are not a real-world accuracy estimate.

## Offline readiness and device comparison (P03.03)

Reuse an operator-provisioned local cache via `ANALYZER_OCR_MODELS`; no duplicate cache, downloads, uploads or silent repairs. Manifest `pp-ocrv6-medium/oar-0.11.2/v1` pins the detector, recognizer and dictionary by name, byte count and SHA-256. Before obtaining missing files, require explicit operator consent for the source, license, sizes and destination. Provision separately, then recheck; do not change the pins just to admit an unknown model. Keep the directory trusted and unchanged during initialization.

With the local dependencies described above:

```powershell
cargo build --offline --locked --release -p analyzer-ppocr --features medium --example compare
$bench = '.\target\release\examples\compare.exe'
& $bench --check-cache
& $bench --cpu --holdout
& $bench --directml --holdout
```

Cache check reports every file without opening a session (0 verified, 1 missing/unreadable or corrupt, 2 unset root). This is file readiness, not proof of device availability. Forced benchmark modes skip Windows OCR and application-level retry. `--directml` still allows ORT to place unsupported operations on CPU. Omit `--holdout` for the development set. Timings use nearest-rank percentiles around region analysis, including RGB conversion and parsing but not fixture generation, initialization, blank checks or one warm-up. These tiny single-region measurements are not whole-frame throughput.

Local Release run, RTX 5080 host, synthetic 72-case set: DirectML requested 41.919/44.159 ms p50/p95, 613.96 ms open; CPU-only (4 intra, 1 inter) 57.867/59.200 ms, 372.73 ms open. A separate PID-scoped Windows GPU counter run showed device activity, not exclusive placement. Both matched 72/72 plus 34/34 development labels, 74/74 numeric fields and zero wrong numeric outputs. Startup includes verifying the cache. Hardware and system load affect timings.

`open_preferred` handles a runtime startup failure by opening a CPU-only session. A later recognition failure can trigger one CPU-only rebuild and retry of the same borrowed region; successful recovery stays on CPU (`pp-ocrv6-medium-cpu`). This is separate from internal ORT operator placement. Missing or corrupt files never trigger a CPU reload. Blank, malformed and low-confidence outputs are not retried. Windows fallback is an explicit startup option only. Treat errors as unavailable OCR; the borrowed frame remains usable by independent pixel readers. Device failure paths are tested with injected errors, not a physical GPU reset.

## Pixel evidence v1 (P03.04)

`analyzer_core::pixels` runs synchronously on the analysis worker, borrowing an immutable BGRA8 frame. No model, conversion buffer or network access is required. All locations are physical client pixels; masks and templates are row-major. Thresholds use basis points (100 = one percentage point). RGB tolerances are inclusive per channel; alpha and row padding are ignored.

1. Call `Visible::check` for each field with stable, profile-calibrated reference pixels around and within the layout. All anchors must match. A mismatch suppresses the measurement, not a zero or an absent icon. Recheck each frame. These guards cannot detect an overlay that leaves every sampled anchor unchanged.
2. `coverage` counts color hits over a rectangle or a nonempty shape mask. `counts` retains the exact fraction; `basis_points` truncates for display. Pixel readings remain available when OCR fails.
3. `icon` slides a fixed-size color template over a small search rectangle. Wildcards are excluded from scoring. The best exact fraction decides present or absent at inclusive thresholds; the gap is unknown. A tied positive peak proves presence but has no unique location. Searches above 16,777,216 candidate-cell comparisons fail before scanning. This is not a scale-invariant locator. Use calibrated templates for each UI scale.
4. For a linear percentage bar, call `Coverage::confirm_percent` with the corresponding OCR analysis and expected text rectangle. Use only a single stream and the same calibrated layout. The frame ID, monotonic timestamp and text region must match. Only a single parsed number in 0..100 within the configured tolerance is returned, unchanged. Missing, stale, competing or contradictory evidence never becomes an inferred number. The caller must still enforce its OCR quality policy; agreement is not a probability.

These are Rust primitives, not live routing. Run `cargo test --locked --offline -p analyzer-core pixels::` for synthetic examples.

## Synthetic challenge v1 (P03.05)

With the same local build environment and cache as above, run:

```powershell
cargo run --release --locked --offline -p analyzer-ppocr --features medium --example validate
```

`examples/validate.rs` freezes the labels, independent numeric answers, effects and ordering. The generator uses installed Tahoma and Verdana, 1080p/1440p/2160p BGRA frames and 100/150% scale. Each of 12 configurations places a 320x96 field near the bottom right and tests 15 cases: clean, halo, three frames of a moving highlight, covered leading digits, and blank or letter/digit controls. This is a fixed synthetic challenge, not 180 independent labels. Do not tune the recognizer on these examples. Version any generator or label change; check the printed font hashes and concatenated ROI SHA-256 before comparing runs. No font files or screenshots are distributed.

Local Release, 2026-12-14, Medium DirectML requested with CPU allowed. ROI SHA-256 `30a880234a3dbf6c44c7c5acb226dd36fcad3cb99ba639eb168de27dd1af4483`.

| Raw OCR | Exact numbers | Wrong / abstained | Character edits / reference chars | Numeric false positives | p50 / p95 ms |
|---|---:|---:|---:|---:|---:|
| Clean | 36/36 | 0 / 0 | 0/132 | - | 7.095 / 8.530 |
| Glow | 36/36 | 0 / 0 | 0/180 | - | 7.287 / 8.283 |
| Moving highlight | 36/36 | 0 / 0 | 0/180 | - | 7.129 / 7.922 |
| Covered | - | - | - | 36/36 | 7.045 / 7.907 |
| Blank or mixed | - | - | - | 0/36 | 7.111 / 7.996 |

Readable degraded total: 72/72 exact, CER 0/360, p50/p95 7.232/8.169 ms. Exact means identical coefficient and decimal scale. CER sums Unicode character Levenshtein edits over all readable references, including missed text. A negative case emitting any number is a false positive, even if a visible suffix was transcribed correctly. Timing covers region analysis and text extraction, excluding fixture generation, model startup and one warm-up; nearest-rank percentiles. Different workloads are not a speedup over `compare`. Provider errors abort the run; an exit code of zero means measurement completed, not acceptance.

**Exploratory guard replay:** after observing the raw errors, applied the same four background corner checks to every case. The P03.04 guard rejected all 36 covered cases (0/36 numeric false positives) without losing a readable number. Guarded timings are estimates: reused OCR duration plus check duration for clear fields, check alone for rejected fields, truncated to microseconds. A displayed zero is below timer resolution. This only tests occluders crossing those anchors; interior obstructions may escape detection. Not live routing. The representative P03 gate remains open pending independent, authorized layouts and unseen overlay patterns.

## Representative v1 (P03.05)

`representative` (analyzer-ppocr example, `medium` feature) scores PP-OCRv6 Medium on a local, operator-authorized `analyzer-capture` recording against a local `labels.tsv`. Both stay outside the repository; only the tool and these aggregate results are tracked. Label columns (tab-separated, header `frame field x y width height expected condition split`): client-pixel region, the exact expected text, `-` for `displaced`/`absent` negative cases, condition, and `dev` or `holdout`. Scoring compares whitespace-free text, independent of the production numeric parser. A reading without digits is an abstention, and any digit on a negative case is a false positive. Timings exclude frame decoding and one warm-up.

```powershell
cargo run --release --offline --locked -p analyzer-ppocr --features medium --example representative -- RECORDING_DIR --split dev --scale level=3
```

**Corpus 2026-12-14:** one owner-authorized session, WGC, 3840x2036 client at DPI 168 with the default UI scale. It has 60 frames 3 s apart, one character, and three HUD fields per frame: map coordinates over varied terrain, the clock, and character level (a serif digit in a ring). That gives 180 labels. The labels are unreviewed agent visual transcriptions at 2x/4x zoom: draft ground truth, not verified ground truth. The owner has declined label review; automated consistency checks are required by the P03 gate. The split was fixed before any OCR run: frames 1-30 dev, 31-60 holdout (labels sha256 718cb754...).

**Dev (frames 1-30), raw settings:** clock 29/29 and clean coordinates 27/27 exact. Coordinates with a nameplate crossing the text: 1/2 (frame 17 read `43.3,25.`, a wrong reading, not an abstention). Level: 0/29 (no text detected). In frame 3 a quest-objectives panel opened and shifted the HUD. Both shifted boxes produced digits (`8,23.3`, `0`): 2/3 false positives without a guard. Level scale sweep on dev only: 1 gives 0/29, 2 gives 4/29 with 25 wrong, 3 gives 29/29, and 4 gives 0/29 plus a false positive. This is non-monotonic, and the dev split shows only the digit 1.

**Holdout (frames 31-60), frozen at level scale 3, others 1, run once:** clock 30/30, coordinates 30/30 and level 30/30 (levels 1 and 2) exact. CER 0/450, p50/p95 40.4/44.9 ms per region (coordinates 8.5/10.3 ms), DirectML requested.

**Limits:** consecutive frames are strongly correlated (holdout distinct values: 21 coordinates, 3 clock, 2 level). The holdout has no overlay or displaced cases. This is a single resolution, UI scale, session and character, and the level scale choice is fragile. This is not the P03 gate. Displaced layouts need an anchor guard (P03.04 `Visible::check`) calibrated on the target before any of these fields is enabled, and that guard has not yet been measured on this corpus. Next: automated label consistency checks (temporal plausibility, independent recognizer agreement or explicit annotator notes), additional same-resolution/UI-scale authorized held-out recordings with overlays and panel changes, then guarded evaluation. The owner will not supply another resolution/UI scale; synthetic fixtures cover that variation. Report labels as unreviewed.
## Preview service

`analyzer-ocr-service` (analyzer-ppocr binary, `medium` feature) runs OCR out of process for interactive previews, so the OCR runtime and GPU stay isolated from the UI. Build: `cargo build --release --offline --locked -p analyzer-ppocr --features medium --bin analyzer-ocr-service` (same ORT prerequisites as above). It opens PP-OCRv6 Medium from `ANALYZER_OCR_MODELS` (DirectML requested, CPU recovery, no Windows fallback, no downloads). It writes one ready line, `{"ready":true,"version":1,"provider","language","fallback"}`, or `{"ready":false,"error"}` and exits 1. Then it answers one JSON line per stdin line until EOF.

- Request: `{"id","width","height","hex","scale"?,"levels"?}`. `hex` holds exactly `width*height*4` BGRA8 bytes, top-down without padding; at most 4096 per side and 4 Mpx. Unknown keys are rejected.
- Response: `{"id","ok":true,"provider","language","text","rows","number":{"coefficient","scale"}|null,"minConfidence"|null,"fragments":[{"text","confidence","bounds"}],"micros"}`, or `{"id","ok":false,"error"}` (`id` is null if unreadable). `number` is set only for exactly one numeric fragment (`Analysis::single_number`). Blank is not zero, and confidence is a model score, not a probability.
- Recognized text goes only to the requesting process; the service logs and stores nothing. Protocol logic lives in `analyzer_core::ocr::service`, tested with a fake provider. The managed client is `AnalyzerII.Core.Ocr.OcrPreviewClient`: one request in flight, a 60 s startup and 15 s request timeout, and a timed-out service is stopped rather than reused.

Verified 2026-12-14 on the local recording. The service alone read frame 20 coordinates/clock/level as `43.8, 25.9` / `11:51` / `1` (level at scale 3). The C# client read the same plus frame 45 `42.5, 23.8` / `11:52` / `2`, all matching the draft labels. A missing model folder returned `Missing("pp-ocrv6_medium_det.onnx")` with no process left. The first request includes warm-up (0.3-1.8 s); later requests took 8-50 ms.
## Live numeric snapshot (P08.06)

Set ANALYZER_OCR_MODELS for the desktop process and build the Medium service described above. ANALYZER_OCR_SERVICE can point at the executable; otherwise the same discovery as the calibration editor applies. No models are downloaded or bundled.

In Overview select a calibrated live profile, connect to an authorized window and show a region containing the **entire** numeric field and every referenced anchor. Enter the enabled ocrNumber detector ID and the target application's UI scale percent, then choose Read number. The tracked defaults are disabled. The Rust resolver applies the saved local override, including its baseline digest check, and resolves physical coordinates. The preview checks each RGB channel against its inclusive anchor tolerance on that same image. It never expands the authorized rectangle.

The worker sends only the detector field at original scale to the local service. It requires a single parsed number and a Medium score at least max(9500, confidenceFloorBp) basis points. Missing, mismatched and stale evidence stays unknown. The freshness budget starts at WGC frame time and includes startup and inference. Repeated static frames do not refresh it. The numeric snapshot expires at staleAfterMs. Edits, profile changes and hiding the preview cancel publication. No raw text, result or image is logged or exported by this preview; it does not feed metrics, alerts or actions.

## Continuous numeric watch

The desktop can watch one enabled `ocrNumber` detector on an exact-layout live profile. The [manual snapshot](#live-numeric-snapshot-p0806) remains available for diagnosis. The continuous path uses the same [local Medium service](#preview-service) and requires its executable and models.

1. Select the live profile in Overview and [connect the authorized window](CAPTURE.md#overview-live-window-status-p0806). Enter the detector ID and the target application's UI scale.
2. Choose **Review number**. Inspect the proposed physical rectangle. It includes the field, its anchors and any intervening pixels. Review alone starts neither OCR nor a field capture.
3. Choose **Watch without preview**. The worker starts once for this watch. Only the field goes to OCR after the anchors match. The full rectangle must fit 1920 × 1080 and the field is limited to 1,048,576 pixels.
4. Check the value, unit, usable/analyzed count and capture age in Overview. **Stop watching** ends the watch and keeps the window connection. Pause, navigation away from Overview and edits revoke the grant. Review again to resume. **Stop** disconnects the helper.

[LiveNumber.cs](../desktop/AnalyzerII.Core/Shell/LiveNumber.cs) uses capture identity and the profile polling interval. The numeric monitor waits 500 ms between replies. A new frame replaces the single pending frame. A completed answer can still publish in frame order while a newer frame waits, provided the watch and capture generation are valid and the evidence is fresh. The [slow-worker regression](SOURCE_AUDIT.md#review-findings) used synthetic input.

The score must reach the greater of 95% and the configured floor. The field must contain a single parsed number with fresh capture time. Failed anchors skip inference. Expiry clears the value even during capture silence. Repeated frames cannot renew it. Coverage measures availability only. This watch does not issue alerts or record XP awards. The [current checkpoint](DEVELOPMENT_STATUS.md#current-checkpoint) records synthetic results and the remaining real-field check.
