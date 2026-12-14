# Login and character selection

Status: planned (P34). Goal: reproduce ClientAnalyzer's launcher-to-active-session workflow using the Battle.net desktop client and a character designated in AnalyzerII's dashboard. The specific product/edition selectors and actual character names belong in local configuration, not tracked source or public fixtures.

Implementation checkpoint (2026-12-14): P08.03 includes a disabled character selector. P08.06 explicitly monitors a selected authorized window by PID; it does not locate or launch the desktop client, authenticate, identify the active character or perform same-character recovery. P12/P34 state machine, local identity profiles and supported entry verification remain planned.

## Dashboard and local profiles

Add a prominent character selector, Log in / Start session button, Cancel, and a connection/login progress panel. Manage multiple saved character profiles, with a default profile and explicit selection before each session.

Proposed local profile fields: profile_id, display_label, launcher_kind (battle_net), local launcher path override (optional), product/edition/channel selector, region, account_slot_alias (optional non-secret), realm (optional; omit when the edition has no named realms), ruleset and faction (optional), character_name, character_id (local stable identifier), capture_profile_id, locale, optional class/specification and recovery preference. Keep configured identity distinct from verified active identity. Persist locally under AnalyzerII application data, never in the repository; store no password, auth token, recovery code or MFA secret. Allow edit, remove, import/export of redacted non-secret configuration and explicit switch/new-session behavior.

## Launch and login state machine

Idle → LocateLauncher → LaunchOrReuseLauncher → AwaitLauncherAuthentication → VerifyEditionAndAccount → AwaitInstallationOrUpdate (if needed) → LaunchClient → AwaitClientWindow → ConnectingOrQueue → SelectRealm (if applicable) → LocateCharacter → ConfirmCharacter → EnterSession → Loading → VerifyActiveCharacter → Monitoring.

NeedsAttention, Cancelled, Failed and Interrupted are explicit outcomes. Any state may transition to NeedsAttention when evidence is ambiguous or a manual step is required. Implement timeout and cancellation separately from failure, monotonic timing, one operation per generation, and retry backoff. Do not confuse a running process, a vanished dialog or a loading screen with a verified active session.

1. Find the installed legitimate Battle.net launcher through supported discovery or a user-selected path; verify executable identity. Open only when necessary, reuse already-running processes and do not start duplicate client instances. Do not kill unrelated processes or auto-install/update without user control.
2. Use the launcher's existing authenticated session when present. If signed out, notify the operator to complete sign-in and any MFA in the official launcher; do not capture authentication fields, enter credentials, read tokens or bypass challenges. Suppress sensitive-screen capture/recording and diagnostics.
3. Identify the configured product edition, region and account slot using supported launcher capabilities and visible confirmation where available. If edition missing, update pending, entitlement unavailable or launcher not ready, show a specific status and allow operator action. Do not guess command-line product codes or deep-link schemes; validate supported launch paths on the installed client.
4. Launch through official supported client flow, or guide the operator through required controls. Wait for verified client window, connecting, queue, realm list or character selection. Respect foreground/focus and operator cancellation. For permitted automated selection/entry, use a separately authorized P09 integration; otherwise highlight or describe the next selection and observe its completion. Never infer authorization from a saved character profile alone.
5. Match the requested realm and character using calibrated OCR and positive evidence, including normalized exact name and available realm/account context. When the edition has no named realms, match on edition, region, ruleset and faction context instead, and skip realm selection. Do not choose the first similar name, a prior row index, or a stale capture. When character identity or realm cannot be confirmed, request manual selection. Do not create/delete/rename characters or change account settings.
6. Verify fresh positive in-session evidence and corroborate character identity before starting the capture/OCR analytics pipeline. Reset observation baselines for a new session. If the intended character cannot be confirmed, remain in verification/manual confirmation state; do not label wrong-character data as belonging to the selected profile.

## Recovery

Share the P12 coordinator rather than introduce a second relog loop. Preserve the selected character snapshot and original session ID across interruption. Once connectivity is stable, first check whether the intended character is still active; resume if verified, otherwise reuse the official launch/selection workflow from the actual current state. Do not relaunch blindly, repeatedly click a loading dialog or retry while offline. Use bounded attempts and backoff with explicit stop/override. If sign-in, MFA, queue, account selection, update or ambiguous character requires user action, surface NeedsAttention and retain statistics. Only verified same-character re-entry may continue the original session. Any intentional character switch creates a separate session; keep histories partitioned. Re-prime OCR chat, cumulative metrics and drop-rate baselines after recovery.

## Component ownership and acceptance

C# manages LauncherCoordinator, login/recovery state, local character profiles, dashboard and notifications; C++ owns safe window discovery/capture and timing; Rust owns recognition, typed visible-state classification and deterministic identity matching. Use the common observation bus; login commands and credential handling remain separate from observation. Mock launch adapter and fake clock must exercise every transition without launching a real client.

Test already-running and missing launcher, signed-out and MFA screens, wrong edition/account, updates, queues, window disappearance, multiple same-name or similar-name characters, locale/diacritics, wrong realm, editions without named realms, character mismatch, stale/ambiguous frames, cancellation, re-entry and new session separation. Verify that sensitive screens do not enter logs, recordings or tracked fixtures. Test actual authorized launcher flow separately on Windows; supported launch and character entry capabilities are not yet verified, so retain guided fallback rather than claim automatic sign-in or unattended character entry. P34 is mandatory for release; verified supported or operator-assisted steps must be documented.

## Single-edition identity scope

The only supported product is the designated edition; launcher configuration is not a multi-game selector. Verify edition/build, ruleset, character and applicable account scope before attaching domain observations. Do not assume traditional realm semantics or that all published rulesets are currently available. Keep local identifiers private. See GAME_ONTOLOGY.md.

## Incremental dependency boundary

P34 owns verified character identity and supported session entry. Initial explicitly authorized window/profile monitoring under P08.08/P08.09 can publish unattributed session readings before P34 is complete; it must not claim character identity or retain character-specific totals. Character-attributed persistence, learning and same-character recovery require positive verified identity. Build a single shared P12/P34 session state machine incrementally; do not make complete P12, P22 and P29 phases prerequisites for its first supported transition. All existing P34 gates remain.
