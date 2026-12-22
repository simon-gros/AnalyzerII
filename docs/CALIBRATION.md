# Calibration (P04.03)

Status: slices 1-4. Profile bridge, editor model, WPF editor and OCR value/confidence preview are implemented. Live capture preview is pending; the editor works on recordings.

## Model

`AnalyzerII.Core.Profiles.CalibrationDraft` edits one profile's **local override** (profiles/README.md). Every change re-resolves catalog + draft (+ target) through `analyzer_profile_resolve` (docs/ABI.md), so `Preview` is exactly what would load: merged profile, laid-out geometry, or an error with field path and source (`local draft`). Invalid intermediate edits are allowed and reported. They cannot be saved.

- `Create(catalog, id, target)` starts empty, pinned to the baseline digest. `Import(..., text, ...)` accepts only an override that resolves against the current baseline; a stale digest is refused, not reapplied.
- `SetRegion` / `SetAnchor` / `SetDetectorEnabled` edit reference coordinates and fields by id, adding entries when new; merge rules as in profiles/README.md.
- `SelectRegion` / `SampleAnchor` take client pixels from a frame (anchor colour sampled from the pixel). They require a layout whose target equals the reference at that frame size; scaled layouts are refused rather than inverse-mapped.
- `AdoptReference(frame, uiScale)` makes the frame's client size and UI scale the reference with `fixed` scaling, for a layout calibrated directly on the user's client. Existing coordinates are kept and must be re-selected; validation reports any that no longer fit.
- `Reset()` discards edits. `ToOverrideJson()` is the export format. `Save(path, protectedRoots)` writes atomically, refuses invalid drafts and any path inside a protected root (pass the tracked `profiles/` directory), and never touches baseline documents. Default location: `%LOCALAPPDATA%\AnalyzerII\profiles\overrides\<id>.json`.
- Not thread-safe. Each edit performs one synchronous native call; keep it off the UI thread for large catalogs.

`AnalyzerII.Core.Replay.Recording` reads analyzer replay directories (manifest v1 and the BMP subset in docs/REPLAY.md) for calibration tooling, decoding frames on demand. The native reader remains authoritative for analysis. On 2026-12-14 managed and native FNV-1a digests matched on the shared fixtures and on the first and last 3840x2036 frames of a local WGC recording.

## Tests

`tests/managed/CalibrationTests.cs` (managed smoke) covers:
- fixture digests against the generator oracle, every truncated BMP prefix, and six manifest error codes
- sampled anchor and selected region, invalid edits reported with field and source, invalid drafts not saved
- client editing refused on a non-reference frame
- export/import round trip, stale import refused, save into the protected directory refused, atomic save to a temporary directory, baseline untouched
- adopted reference and reset

A wrong expected colour fails the suite (negative check).

## Editor (WPF)

Main window > **Profiles / Calibration**, or for development `AnalyzerII.Desktop.exe --calibrate RECORDING_DIR [--profile ID] [--frame N]` (N is 1-based). Requires `analyzer_ffi.dll` from the native build next to the executable; the desktop project copies it.

- Left panel: open a recording (defaults to `%LOCALAPPDATA%\AnalyzerII\recordings`) and a profile folder (defaults to the repository's `profiles/` when found above the executable). It also has a frame slider, zoom (also Ctrl+wheel) and the UI scale used for the layout target.
- Selecting a profile loads its valid saved local override or starts an empty draft. Select an anchor and click a pixel to move it and sample its colour. Select a region and drag a rectangle to edit it. These gestures require a layout matching the reference. Otherwise use **Adopt frame as reference**. **Add anchor/region** uses the typed ID. New regions reference the first anchor. Detector checkboxes set `enabled` in the override.
- The canvas is sized in client pixels and scaled by a layout transform, so pointer positions are client pixels at any zoom. The overlay draws regions in green, anchors in cyan and the selection in orange from the resolved layout, not from the edit gesture.
- Diagnostics show the chain, exact/scaled state, or the first error with field path and source. **Save local** writes `%LOCALAPPDATA%\AnalyzerII\profiles\overrides\<id>.json` and refuses the tracked folder. Import refuses stale overrides, export refuses the tracked folder, and **Reset** discards edits. Closing with unsaved changes asks first.

Verified 2026-12-14: Release build with warnings as errors. Launched with `--calibrate` on a local 3840x2036 recording and the `demo-scaled` profile, then captured with `analyzer-capture shot`. Frame 20 rendered, the chain and scale 509/270 were reported, and the `meter` overlay was placed at 158,121 604x181, which matches the rounding rule by hand. Pointer gestures were not exercised by automation; their effect is covered by the `CalibrationDraft` tests.
**OCR preview:** select a region and press **Preview OCR**. The region's laid-out rectangle on the current frame is sent to `analyzer-ocr-service` (docs/OCR.md, "Preview service") at the chosen scale (1-4). The panel shows the text, the single parsed number (or none), the minimum confidence, latency, provider and frame. Models come from `ANALYZER_OCR_MODELS` or **OCR models...**. The service is found via `ANALYZER_OCR_SERVICE`, next to the app, or `target/release` above it (development). It starts on first use and stops when the window closes. Service failures are shown and never affect editing.

When you change profiles, import a draft, create a local profile, switch folders or close with unsaved edits, choose **Save**, **Discard** or **Cancel**. Cancel or a failed save keeps the draft. The shell refreshes its profile list after saving, creating a profile or closing the editor. A changed calibration stops the reviewed watch. Review it again before monitoring.

If a saved override fails validation, the editor reports the error and starts empty. Preserve the old file before saving over it. The [offline checks](SOURCE_AUDIT.md#review-findings) cover draft decisions and profile refresh. Interactive verification of the prompt remains open.

The editor exposes geometry, anchors and detector enablement. Configure bar colours, direction, divider columns and optional normal XP in the [local profile](../profiles/README.md#horizontal-bar-calibration-a1--sa04). Review the [strip](CAPTURE.md#continuous-bar-measurement) or [numeric field](OCR.md#continuous-numeric-watch) in Overview after saving.

Verified 2026-12-14 with UI Automation (no pointer emulation). A temporary override saved through `CalibrationDraft` (adopted 3840x2036 reference, `meter` on the coordinate box, sampled anchor) auto-loaded. Selecting `region meter` and invoking **Preview OCR** on frame 20 showed `'43.8, 25.9'`, number none, min confidence 0.957, 324 ms. Closing the window left no service process. The temporary override was removed afterwards.
**Local profiles (P04.04):** the editor loads tracked `profiles/` and `%LOCALAPPDATA%\AnalyzerII\profiles\local\` together. **New local profile from selected** creates a local profile with the typed id that extends the selected one, then selects it. Calibrate it through the override or by editing the local file. Verified 2026-12-14 with UI Automation: from `starter`, the editor created `local/uia-local-test.json` (`extends: starter`), reported it and switched to it. The diagnostics correctly refused the fixed 1920x1080 layout on the 3840x2036 frame until calibrated. The test file was removed.