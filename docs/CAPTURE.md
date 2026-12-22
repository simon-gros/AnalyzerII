# Capture

Status: P02.01-P02.05 implemented. Full P02 acceptance matrix and soak pending.

## Backend interface

`CaptureBackend` is a read-only source of frames from one target:

- `client_size()`: the target's client area in physical pixels.
- `grab(region)`: copies a client-relative region. The region must lie entirely inside the client area; backends never clip and return `region_out_of_bounds` instead (same rule as the [frame contract](FRAME_CONTRACT.md)).
- `grab_client()`: the whole client area.

Every returned frame is an `OwnedFrame` (descriptor plus BGRA8 pixels, stride `width * 4`) that satisfies the frame contract. Frame ids increase across grabs of new content; timestamps come from `monotonic_now_ns()` (QueryPerformanceCounter), never wall time. One thread at a time per backend.

Errors (`CaptureError`): `unavailable`, `target_gone`, `target_minimized`, `empty_client`, `region_out_of_bounds`, `capture_failed`, `end_of_stream`, `untrusted_frame`.

`ReplayCaptureBackend` puts [offline replay](REPLAY.md) behind the same interface: the current replay frame is the client area, `advance()` moves to the next frame, grabs of the same position return the same frame id, and after the last frame every call returns `end_of_stream`. Detectors can therefore be developed and tested against replay and later run unchanged on live capture.

## Window discovery

`list_windows()` returns visible, uncloaked, unowned top-level windows with a title, in z-order, as `WindowInfo`: handle, process id, executable file name, class name, title (UTF-8), client size in physical pixels, the window's DPI (96 = 100%) and whether it is minimized. `describe_window(handle)` refreshes one window and returns nothing once it is gone. Discovery only reads window properties and the process image name; it never sends input to other windows or processes.

`WindowQuery` selects by executable, class name and a title substring; empty fields match anything. ASCII letters compare case-insensitively, other characters exactly. Real selectors belong in local configuration, never in tracked files.

`select_window(windows, query)` returns the single matching window that is not minimized and has a non-empty client area. If several qualify it returns `ambiguous` rather than guessing (for example between a launcher and a client of the same program); refine the query. If none qualify it returns `not_found`.

## DPI

`enable_per_monitor_dpi_awareness()` makes the process per-monitor DPI aware (v2) and reports whether that is in effect. Call it before measuring windows: without it Windows reports logical sizes on scaled displays (at 175% a 3840-pixel-wide client would appear 2194 pixels wide). With it, client sizes and capture coordinates are physical pixels, and `WindowInfo::dpi` gives the scaling of the window's monitor.

## Windows Graphics Capture (P02.02)

WgcCaptureBackend (include/analyzer/wgc.hpp) opens an explicitly selected HWND. Enable per-monitor DPI awareness first. Probe, open, grab and destroy on one thread. WinRT stays initialized until thread exit. By default the Windows capture indicator is retained and cursor capture is disabled where supported. Nothing is recorded.

The free-threaded frame pool feeds a private D3D11 texture. Only the requested client rectangle is staged for CPU access; mapped row padding is stripped. WGC supplies QPC-relative timestamps in 100 ns units, converted to ns. Repeated reads can reuse the same id and timestamp; do not treat these as new observations. Resize rebuilds the pool, retaining a complete new-size crop on shrink but discarding clipped surfaces on growth. Observed minimization invalidates the cached texture. A missing matching frame times out after 1000 ms by default (capture_failed). Device removal/reset triggers one rebuild attempt; after failure call reset_device or reopen. Frame numbering survives reset.

Shutdown (reset_device and destruction) closes the session and pool on a short-lived worker thread. Meanwhile the calling thread dispatches only inbound sent messages (posted messages stay queued) for up to 2000 ms. Synchronous Close on the owner thread intermittently blocked indefinitely in the capture server's StopCapture RPC after the target window was destroyed (stack captured with cdb; 4/50 launches). After the bound, the worker is detached, stats().close_timeouts is incremented and shutdown continues; the abandoned close completes or is reclaimed at process exit. The calling thread may therefore run its own window procedures for sent messages during shutdown.

CTest native.wgc uses a temporary non-activating window with a known marker. It checks exact marker placement, bounds, grow/shrink, minimize/restore, forced device rebuild, ordering and closure. Unsupported hosts skip (77). Run build/native/wgc-tests.exe for timings. ROI readback measures 100 grabs of 19 x 13 pixels including cached frames, not fresh-frame throughput.

## GDI fallbacks (P02.03)

Construct GdiCaptureBackend (include/analyzer/gdi.hpp) with a selected window handle and explicit GdiSource. Neither mode activates automatically. Both require per-monitor v2 awareness, return owned opaque BGRA8 pixels, and advance the acquisition id only on success. A new acquisition does not imply changed content. No recording is performed.

- print_window (gdi): PrintWindow renders the client into a temporary top-down DIB, then the requested rectangle is copied. This is synchronous and depends on target cooperation. A hung-window precheck cannot guarantee a timeout; keep off the UI thread.
- desktop: after DwmFlush, BitBlt reads only the selected rectangle from the screen, including layered overlays. Use only for opaque clients on a visible desktop.

Before and after the read, check geometry, target identity (HWND and PID), visibility and higher windows intersecting the requested rectangle. Reject hidden, cloaked, shaped, layered or transparent targets, detected display restrictions, cross-monitor or off-screen crops, untouched pixels and all-black crops as untrusted_frame. Conservative rejection can include legitimate black content and transparent overlays. Checks are not atomic: transient overlays, compositor effects and stale nonblack renders cannot be ruled out. Prefer WGC. No attempt is made to bypass capture restrictions.

CTest native.gdi draws a known marker, covers part with a second test window, and checks both rejected and still-clear crops, BGRA layout, black output, bounds, move/resize, ordering, hidden/shaped clients, minimize and destruction.

## Capture lifecycle (P02.04)

CaptureSession (include/analyzer/capture_session.hpp) is a caller-driven, full-client live source. Enable per-monitor v2 DPI awareness and use one worker thread for construction, polling and destruction. No worker, timer, disk recording or external input starts automatically. Replay remains independent.

- Idle until start(query, source, stop_token). Supply executable and class, optionally a title substring, and explicitly choose wgc, gdi or desktop. Start clears the old session even on invalid input. First poll selects; multiple matches, including minimized siblings, are ambiguous. Refine the query rather than guessing.
- While attached, pin the HWND and PID. Pause and release the backend on minimization, zero size, hidden/cloaked window or selector drift. Resume on a subsequent poll of the same eligible window. After disappearance or PID change, reconnect by the original query only. A matching query is not proof of account or character identity.
- poll() returns only a new owned frame, never a placeholder. Frame ids are session-local and survive backend replacement. Duplicate backend ids yield no frame; malformed frames and regressing timestamps are rejected. Inspect state(), error() and selection_error() for details.
- Selection/open/grab failures schedule up to five retries at 250, 500, 1000, 2000 and 4000 ms from poll start. Poll uses steady-clock time and never sleeps for retry. A delivered frame resets the budget. Exhaustion requires explicit restart.
- stop() releases resources immediately on the owner thread. Another thread can request cooperative cancellation via the stop token. Poll observes it even during retry wait and discards a cancelled grab after the OS call returns. It cannot interrupt synchronous PrintWindow; do not block the UI thread.

CTest native.session uses temporary real windows, a GDI acquisition and an injected frame source with controlled timestamps, resource counters, cancellation and synthetic retry times.

## Capture CLI (P02.05)

Release examples from the checkout root (PowerShell). Replace the example selector with one authorized window from the local list. Window titles may be private; do not share raw listings.

~~~powershell
$cli = '.\build\native\analyzer-capture.exe'
& $cli info
& $cli backends
& $cli windows
& $cli shot wgc Example.exe ExampleClass 'Example title'
& $cli record 30 wgc Example.exe ExampleClass 'Example title'
& $cli bench 60 gdi Example.exe ExampleClass
& $cli replay '.\tests\fixtures\replay\basic'
~~~

- info prints frame and format limits. backends probes WGC support, not target usability. windows prints tab-separated metadata in UTF-8. No pixels are saved by these commands.
- Live syntax: shot SOURCE EXE CLASS [TITLE], or record/bench COUNT SOURCE EXE CLASS [TITLE]. record --every-ms MS (1..600000) waits at least MS after each saved frame, for varied samples within the pixel budget. Source must be wgc, gdi or desktop. Count is 1?10000. Quote arguments containing spaces. Title is a nonempty substring if supplied. No automatic fallback or retargeting: selection and capture errors end the command. No new frame for 10 seconds between polls also ends it; this does not interrupt an OS call. A static WGC window may not produce the requested count.
- Only shot and record write images. Each creates a new directory under %LOCALAPPDATA%\AnalyzerII\recordings on the first frame and prints directory= followed by its path. No selector metadata is written. Both produce a v1 replay manifest and top-down BMP V4 files with explicit BGRA masks. The 2 GiB pixel budget is per invocation. Completed frames are flushed to the manifest after their image closes. An error may leave partial output; inspect and remove private files locally when no longer needed.
- replay DIRECTORY is offline and shares the analyzer-replay frame digest output. Use the directory printed above, not an individual BMP file.
- bench does not write frames. delivered_fps includes startup and waits; first_poll_ms and nearest-rank p50/p95 measure successful full-client polls only. GDI acquisitions may contain identical pixels. These are delivery metrics, not the target's render rate. For shot/record, elapsed time also includes file writes.
- Exit codes: 0 success, 1 operational failure, 2 invalid syntax. Use --help for a short reference.

## Tests

`tests/native/capture_tests.cpp` (CTest `native.capture`): region copies, the replay backend against `expected.tsv` (full and partial grabs, no clipping, end of stream), window matching and selection (case rules, minimized and empty windows, ambiguity), the monotonic clock, and live discovery of a window the test creates itself, positioned off-screen and never activated, sized to a 320 x 200 physical client area, then minimized and destroyed. On the development machine (2026-12-14) it reported DPI 168 (175% scaling) with the client measured at exactly 320 x 200.

The P02 gate (window movement and resize, 100/125/150/175% DPI, multiple monitors, covered and minimized windows, 1080p/1440p/4K, 30-minute soak) has not yet been run in full.

## Opt-in acceptance checks

Use build/native/capture-acceptance.exe after a Release build. Normal CTest does not start these runs. Only synthetic windows are used; no pixels are saved.

- --matrix exercises WGC on each attached monitor at its current DPI, moves and covers the client, checks 1080p, 1440p and 4K client sizes on the primary display, then shrinks, minimizes and restores. Repeat on other display configurations for full coverage.
- --smoke runs a three-second freshness check at 320 x 200 for development.
- --soak runs the same check for 1800 seconds for acceptance. Review minute-by-minute handle and GDI counts and require a clean process exit. A smoke run does not replace the soak.

Each repaint encodes a new sequence in 24 cells. Only a matching sequence and bottom-right marker count as verified. Duplicate reads and earlier compositor updates are counted separately. A three-second marker timeout, regressing frame order, changed timestamp on a duplicate or insufficient verified throughput fails the run.

## Provenance

Designed with reference to ClientAnalyzer `src/capture/Backend.h`, `Window.h` and `Window.cpp` at b5c2660 (same owner). Independently implemented for AnalyzerII; no source was copied. Deliberate differences: regions are rejected instead of clamped, ambiguous window matches are an error instead of "largest wins", matching and selection are pure functions, and frames carry the P01 frame contract.
## Diagnostics: offline capture preview (P08.05)

Open recording selects a local v1 replay.tsv (up to 4 MiB). Previous/Next decode one BMP at a time (64 MiB input limit). This is not a live feed. The managed reader checks lengths on the open streams. No path, frame or region is saved by this panel.

Every frame starts hidden. Show region takes whole physical pixel X/Y from the top left and a positive width/height. Only that rectangle is copied into an opaque black buffer before WPF scaling. Selecting the entire frame or choosing Show full frame reveals all pixels. This is a display mask, not a redacted export: the source recording and calibration views are unchanged.

Decode and rendering run off the UI thread. Editing, hiding or switching frames clears the image; invalid bounds and read failures leave it hidden. Close or leave Diagnostics to release the recording. The dispatcher discards obsolete results so a late completion cannot restore hidden pixels.

## Overview: live window status (P08.06)

Stop any demo, expand Live window status (WGC), enter the current process ID of an authorized app with one selectable window and choose Check live window. The PID is not persisted. Check the PID before each start; Windows can reuse IDs. The shell reports delivery and physical client dimensions, not game connectivity, OCR accuracy or character identity. An unchanged frame is not a new observation. Stop disconnects; no automatic reconnect or fallback.

The managed worker runs the adjacent analyzer-capture.exe monitor-v1 PID without a shell. Each ASCII p on stdin requests one status. Native selection rejects missing or ambiguous matches and pins HWND, PID and class. Revalidate before and after each WGC grab. The Windows capture indicator is retained. For status-only requests a 1 x 1 client region is read back. No pixels are sent to WPF in that mode. Neither mode writes images to disk or transmits window titles to WPF.

Each status line is v1 frame WIDTH HEIGHT or v1 unchanged WIDTH HEIGHT, or v1 followed by missing, ambiguous, lost, minimized, hidden or unavailable (terminal). The worker waits 500 ms by default or 200 ms after a combat crop request. It bounds each reply to six seconds and treats malformed replies as failure. Stop closes stdin; the worker allows 2.5 seconds for exit before terminating its own helper. Dispatcher callbacks from obsolete sessions are ignored. Replay, samples and export are disabled during monitoring.

### Opt-in live region (P08.06)

After WGC connects, set X, Y, width and height in physical client pixels from the top left. Show live region authorizes a rectangle up to 1920 x 1080. For a wide horizontal bar, explicitly choose Show bar strip instead (up to 4096 x 32). Enter the exact rectangle including all needed anchors. Neither mode expands, clips or falls back to another rectangle. The native backend stages only this crop for preview. Anything moving inside the rectangle can be seen; hide it before displaying sensitive content. Editing, hiding, collapsing the panel, leaving Overview or stopping revokes permission and clears the image. Resize invalidates the region and may require restarting the monitor.

After the first status, monitor-v1 also accepts ASCII r CLIENT_W CLIENT_H X Y W H followed by LF. The helper validates bounds and checks client dimensions before and after the grab. Success returns v1 crop W H followed by LF, exactly W*H*4 top-down BGRA8 bytes and the usual status line. Invalid or resized requests can end with v1 invalid or v1 resized. A mismatch or truncated packet fails closed. Only one image awaits dispatcher publication. In-flight replies from previous requests are discarded even if the same rectangle is selected again.

Legacy diagnostics can use the timestamped t request with the same six arguments as r. Its header is v1 crop W H MONOTONIC_NS. MONOTONIC_NS is the WGC system-relative frame time in QPC nanoseconds, not the time of the request. Unchanged frames retain their original age. The original r command remains available to older clients.

### Identified crops (P08.09 / SA03)

After the initial p, the desktop sends i CLIENT_W CLIENT_H X Y W H followed by LF on the same monitor-v1 pipe. Successful reply: v2 crop X Y W H FRAME_ID MONOTONIC_NS followed by LF, the same exact BGRA payload and the existing v1 status line. The helper keeps r/t for older clients. Each MonitorReader owns a fresh in-memory generation for one helper lifetime. Status-only replies have no observation identity. A reader rejects mismatched geometry, truncated payload, zero or regressing IDs/times, a changed timestamp for the same ID and legacy crop headers. Retire the helper on interrupted I/O or protocol failure.

Use (generation, frame ID, field) for continuous deduplication, not timestamp or the trailing frame/unchanged label. A status poll can have already seen the frame before the first authorized crop. Different crops may share one frame; reselecting a rectangle changes authorization, not capture identity. Manual OCR retains the original ID and QPC stamp. Legacy diagnostic packets lack identity and are not continuous evidence.

The bar-strip command s CLIENT_W CLIENT_H X Y W H uses the same LF framing, v2 crop reply and revocation rules as i, with a separate native and managed budget of 4096 x 32 (at most 512 KiB BGRA). The r, t and i limits are unchanged. Authorizing a strip displays pixels only; it does not select a detector or establish an XP reading.

### Continuous bar measurement

In Overview, select a calibrated live profile, connect the authorized window and enter the detector ID and application scale. Choose **Review strip** to revoke any previous crop and calculate the bounding rectangle of the track, both XP rows when configured, and all required anchors. This does not request strip pixels. Check the displayed size and location, including the space between the rows and anchors. If the rectangle exceeds 4096 x 32, the request fails rather than clipping or expanding the limits.

**Watch without preview** authorizes just that reviewed rectangle and calibration. The helper sends the strip to the local reader, but the shell never assigns those pixels to Preview. Only frames captured after approval are eligible. **Stop watching** revokes the grant while retaining status checks. Editing the settings, resizing, changing profiles, collapsing the panel, leaving Overview, pausing or disconnecting also invalidates the review and grant. Review again after calibration changes.

For visible diagnostics instead, choose Show bar strip with all calibrated rows and anchors. Enter the enabled colorCoverage detector ID and application scale, then choose Watch bar once. The existing monitor supplies identified strips; the shell resolves calibration at start and runs at most one measurement at a time off the dispatcher. It drops busy or superseded frames. Duplicate frames cannot renew the capture-time staleAfterMs deadline. Expiry clears CurrentBar even in capture silence. Missing anchors, unclear endpoints or stale evidence display unknown, not zero.

Hide, edit, change profile, choose Read number, navigate away or stop to cancel. Restart Watch bar after changing calibration on disk. A generic strip measures physical fill only. Dual-colour XP watches can also produce [confirmed rises](#xp-bar-activity), [bar-relative pace](EARNINGS_DASHBOARD.md#current-implementation) and [optional Windows alerts](#optional-windows-alerts). A reading alone cannot identify an award or a level change. For another watch, see [continuous numeric OCR](OCR.md#continuous-numeric-watch) or [combat in Overview](COMBAT_HUD.md#combat-in-overview-2026-12-22).

### Pause and stop (P08.09)

Pause in a live session clears preview, authorization, OCR and bar state. The pinned WGC helper remains connected for status-only checks (including loss); this is not a recording or a suspended WGC backend. Resume does not silently authorize pixels. Select a region or bar strip again and restart the desired reader. Cached surfaces at or before the resume QPC boundary are discarded. Stop cancels capture, waits for helper retirement and then enables a new selection. If exit cannot be confirmed, capture stays disabled in that app instance. Replay pause and export are separate.

### Watch coverage in Overview

Watch bar shows live geometric fill, usable readings / distinct analyzed frames and capture age at publication (QPC elapsed milliseconds, not a running clock). Counts are per watch. Unknown results count toward the denominator, duplicate frames and dropped work do not. Before the first result there is no denominator. Silent expiry clears fill and age without adding a frame. Canceling the watch clears all three cards. This measures availability, not recognition accuracy, character progression or XP gained.

### XP bar activity

During a watch the Live watch panel replaces the earnings chart. Missing or expired evidence hides the gauge rather than displaying zero. The usable and unknown counts refer to distinct analyzed frames. The confirmed rise count covers the whole current XP watch, not just the visible rows; it is not shown for generic tracks.

For dual-color XP watches, Overview Activity shows the eight latest confirmed bar rises, newest first. Live timestamps are minutes:seconds from the first analyzed frame. Expand an entry to inspect the XP mode and four positions with capture offsets from the first supporting observation and source frame numbers. No pixel history is needed. A rise requires two matching fresh positions, then two matching higher positions in the same mode. Unknown evidence, expired intervals and dropped analysis interrupt confirmation; repeated surfaces cannot confirm it. A drop, a mode change or one isolated high reading never establishes a rise. Rapid changes without stable pairs may be missed intentionally. Activity is historical even if current fill expires; stopping or pausing clears it. Positions are not XP awards, character totals or level changes.

The pace tracker can reject a rebound that still appears in Activity and reaches the alert rule. The [December 22 audit](AUDIT_2026-12-22.md#4-a-rebound-can-generate-a-false-xp-notification) gives the six-frame example. See [pace and restart rules](EARNINGS_DASHBOARD.md#current-implementation) for the distinction between bar progress and awarded XP.

### Optional Windows alerts

In Settings > Alert preferences, choose **Register Windows alerts** for the current Windows user. **Send silent test toast** sends a real test, independently of saved rules. Check Win+N. Preview is text only.

**XP bar rise** is opt-in. For the [combat watch](COMBAT_HUD.md#low-health-and-mana-offline-2026-12-22), **Low health** defaults to enabled at 30% and **Low mana** defaults to disabled at 20%. Two distinct low readings confirm entry. A recovery five percentage points above the threshold resets the warning. Detection and Activity continue when Windows alerts are muted.

Set sound, priority and cooldown (15 seconds by default), then choose **Save alerts** before starting your watch. **Mute Windows alerts** lasts until unchecked or app exit. Windows may suppress banners. Check Activity for recorded events. No game controls are invoked.
