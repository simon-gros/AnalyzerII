# Agent instructions — AnalyzerII

Read docs/MASTER_ROADMAP.md first. It is the authoritative task sequence, acceptance matrix and scope. Read docs/DEVELOPMENT_STATUS.md for verified current state and docs/ARCHITECTURE.md for component boundaries.

- C++23 owns capture and native infrastructure; Rust 2024 owns recognition, detectors and deterministic rule evaluation; C#/.NET 10 owns WPF/MVVM and session presentation.
- Preserve target-neutral public wording. Use local configuration for real window selectors and layouts; do not include target names, proprietary assets, private screenshots or secrets in tracked content.
- Select a roadmap task ID, check prerequisites, use a focused change set, and add tests. Keep offline replay reproducible and usable without model downloads. Never substitute sample data for live readings.
- Keep observed, estimated, stale and unknown distinct. Missing is not zero. Separate recommendations, simulated actions and any explicitly authorized execution adapter. Do not enable execution by default; follow P09 permission and mode gates.
- Do not use injection, protected process-memory access, private traffic interception or restriction bypass. Keep capture local and opt-in for recording.
- Implement Windows native notification routing (P11), cutoff detection and relog recovery (P12), and OCR fishing recognition (P13) as specified. Preserve totals across outages, re-prime OCR baselines on re-entry, and keep replay isolated from real probes and notifications. Complete these phases before P10 release acceptance.
- Read docs/CROSS_GAME_REUSE.md and begin P21 reuse/provenance audit early. Implement P14–P20 with modular reusable primitives, target-neutral profiles, independent calibration and deterministic tests. Do not copy source/models before applicable rights are confirmed; do not modify ClientAnalyzer or create a separate shared repository without owner approval. Complete P11–P21 before final release.
- Ignore GitHub Actions failures caused by billing or billing-related runner nonexecution. Do not investigate, retry, or change workflows to resolve billing. Use local build/test results as the verification source and record unavailable hosted checks as not run (billing); investigate genuine code/test failures normally.
- Run applicable commands in docs/DEVELOPMENT.md; do not claim tests passed without observed results. Record commands, outcomes, blockers, changes and next task in docs/DEVELOPMENT_STATUS.md before handoff.
- Prefer small commits with task ID. Never force-push or overwrite another agent's unrelated edits. Do not change licensing or repository permissions without owner approval.
- Keep new interfaces versioned and document ownership, units, threading and failure semantics. Test edge cases and recovery. Update roadmap when requirements change, not merely when code is incomplete.

First assignment: P00.02, local build and test verification; then begin the P21.01/P21.02 cross-cutting audit and interface design alongside foundational tasks. P00.01 billing-related CI investigation is waived by the owner.
