# Capture

Status: P02.01 (abstractions, window discovery, DPI). Live pixel backends follow in P02.02 (Windows.Graphics.Capture) and P02.03 (GDI and desktop fallback); lifecycle in P02.04; the CLI in P02.05. Headers: `include/analyzer/capture.hpp`, `include/analyzer/windows.hpp`.

## Backend interface

`CaptureBackend` is a read-only source of frames from one target:

- `client_size()`: the target's client area in physical pixels.
- `grab(region)`: copies a client-relative region. The region must lie entirely inside the client area; backends never clip and return `region_out_of_bounds` instead (same rule as the [frame contract](FRAME_CONTRACT.md)).
- `grab_client()`: the whole client area.

Every returned frame is an `OwnedFrame` (descriptor plus BGRA8 pixels, stride `width * 4`) that satisfies the frame contract. Frame ids increase across grabs of new content; timestamps come from `monotonic_now_ns()` (QueryPerformanceCounter), never wall time. One thread at a time per backend.

Errors (`CaptureError`): `unavailable`, `target_gone`, `target_minimized`, `empty_client`, `region_out_of_bounds`, `capture_failed`, `end_of_stream`.

`ReplayCaptureBackend` puts [offline replay](REPLAY.md) behind the same interface: the current replay frame is the client area, `advance()` moves to the next frame, grabs of the same position return the same frame id, and after the last frame every call returns `end_of_stream`. Detectors can therefore be developed and tested against replay and later run unchanged on live capture.

## Window discovery

`list_windows()` returns visible, uncloaked, unowned top-level windows with a title, in z-order, as `WindowInfo`: handle, process id, executable file name, class name, title (UTF-8), client size in physical pixels, the window's DPI (96 = 100%) and whether it is minimized. `describe_window(handle)` refreshes one window and returns nothing once it is gone. Discovery only reads window properties and the process image name; it never sends input to other windows or processes.

`WindowQuery` selects by executable, class name and a title substring; empty fields match anything. ASCII letters compare case-insensitively, other characters exactly. Real selectors belong in local configuration, never in tracked files.

`select_window(windows, query)` returns the single matching window that is not minimized and has a non-empty client area. If several qualify it returns `ambiguous` rather than guessing (for example between a launcher and a client of the same program); refine the query. If none qualify it returns `not_found`.

## DPI

`enable_per_monitor_dpi_awareness()` makes the process per-monitor DPI aware (v2) and reports whether that is in effect. Call it before measuring windows: without it Windows reports logical sizes on scaled displays (at 175% a 3840-pixel-wide client would appear 2194 pixels wide). With it, client sizes and capture coordinates are physical pixels, and `WindowInfo::dpi` gives the scaling of the window's monitor.

## Tests

`tests/native/capture_tests.cpp` (CTest `native.capture`): region copies, the replay backend against `expected.tsv` (full and partial grabs, no clipping, end of stream), window matching and selection (case rules, minimized and empty windows, ambiguity), the monotonic clock, and live discovery of a window the test creates itself, positioned off-screen and never activated, sized to a 320 x 200 physical client area, then minimized and destroyed. On the development machine (2026-12-14) it reported DPI 168 (175% scaling) with the client measured at exactly 320 x 200.

The P02 gate (window movement and resize, 100/125/150/175% DPI, multiple monitors, covered and minimized windows, 1080p/1440p/4K, 30-minute soak) needs the live backends and is not yet run.

## Provenance

Designed with reference to ClientAnalyzer `src/capture/Backend.h`, `Window.h` and `Window.cpp` at b5c2660 (same owner). Independently implemented for AnalyzerII; no source was copied. Deliberate differences: regions are rejected instead of clamped, ambiguous window matches are an error instead of "largest wins", matching and selection are pure functions, and frames carry the P01 frame contract.