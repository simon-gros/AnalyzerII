# Calibration (P04.03)

Status: slices 1-3. Profile bridge, editor model and WPF editor are implemented. The OCR value/confidence preview is pending. Live capture preview is pending; the editor works on recordings.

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
- Profile selection starts an empty local draft. The list shows laid-out anchors and regions. Select an anchor and click a pixel to move it there and sample its colour, or select a region and drag a rectangle. Both work only when the layout equals the reference; otherwise use **Adopt frame as reference**. **Add anchor/region** creates entries with the typed id, and a new region references the first anchor. Detector check boxes set `enabled` in the override; detectors stay off until you enable them.
- The canvas is sized in client pixels and scaled by a layout transform, so pointer positions are client pixels at any zoom. The overlay draws regions in green, anchors in cyan and the selection in orange from the resolved layout, not from the edit gesture.
- Diagnostics show the chain, exact/scaled state, or the first error with field path and source. **Save local** writes `%LOCALAPPDATA%\AnalyzerII\profiles\overrides\<id>.json` and refuses the tracked folder. Import refuses stale overrides, export refuses the tracked folder, and **Reset** discards edits. Closing with unsaved changes asks first.

Verified 2026-12-14: Release build with warnings as errors. Launched with `--calibrate` on a local 3840x2036 recording and the `demo-scaled` profile, then captured with `analyzer-capture shot`. Frame 20 rendered, the chain and scale 509/270 were reported, and the `meter` overlay was placed at 158,121 604x181, which matches the rounding rule by hand. Pointer gestures were not exercised by automation; their effect is covered by the `CalibrationDraft` tests.