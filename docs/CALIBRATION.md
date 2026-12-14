# Calibration (P04.03)

Status: slices 1-2 of 3. The profile bridge and the editor model are implemented and tested. The WPF editor view, zoom/overlay UI and the OCR value/confidence preview are pending.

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
