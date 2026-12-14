# AnalyzerII

AnalyzerII is a Windows-only, profile-driven client observation and session analytics application with offline replay and analysis components. It is built on Windows, for Windows. It follows the architectural direction of ClientAnalyzer while establishing an independent codebase and data model.

## Purpose & scope

AnalyzerII is intended as an educational and experimental software engineering project as well as a practical client-observation and session-analysis application. Following ClientAnalyzer's methodological approach, it studies dynamic state detection, visual recognition, event monitoring and deterministic simulated interactions through reproducible experiments. The offline laboratory works with synthetic or authorized recordings and does not send commands to an external application. Live analytics, recommendations and any authorized integrations are separate, explicitly documented capabilities. See [Purpose & Scope](docs/PURPOSE_AND_SCOPE.md) for the research principles and boundaries.

## Core learning curve

AnalyzerII is intended to accumulate persistent class-specific knowledge from successive character sessions. Observed leveling milestones, ability acquisition and ranks, rotation experiments and companion progression inform versioned, level-appropriate plans for new characters of the same class. Knowledge transfer preserves evidence and uncertainty without copying character-specific achievements or totals. The learner is a foundational component, not a separate optional utility. See [Learning Curve](docs/LEARNING_CURVE.md).

## Technology

- C++23 and CMake: native capture abstractions, frame handling and replay tooling.
- Rust (edition 2024) and Cargo: deterministic parsing, recognition and rules engine.
- C# and .NET 11: desktop dashboard, session lifecycle, settings and reporting.

The initial milestone is a buildable development scaffold. Live capture, recognition, profile calibration, and desktop integration are subsequent milestones. The application is observational: it processes user-authorized visible data and recorded fixtures; it does not inject code, read protected process memory, or intercept private traffic.

## Capture CLI

After a Release build, run `build\native\analyzer-capture.exe --help`. See the [capture guide](docs/CAPTURE.md#capture-cli-p0205) for explicit window selection, local screenshots and recordings, offline replay and benchmarking.

## Planned capabilities

Dynamic interface discovery, capture/OCR, cooldowns, health, threat, fishing, inventory and supplies, progression goals, loot/currency/combat telemetry, unified OCR EXP/hour, gold/hour and individual item drops/hour multicolored dashboard, edition-specific reference database enrichment (item quality, source drop rates, acquisition tips), status effects, AFK and capture-health monitoring, session efficiency/history, native notifications, connectivity recovery and Battle.net launcher-to-designated-character login. All are roadmap requirements, not claims of implemented functionality. Reusable cross-application infrastructure is a central design objective. Additional planned research modules cover account-wide challenges and perk planning, competitive match review, professions and production, camp preparation, quests and instances, combat/companion learning, MaxDPS target-dummy training and rotation comparisons, equipment and economy, interface variants and ruleset compatibility.

## Development roadmap

- [Learning Curve](docs/LEARNING_CURVE.md) — class knowledge, progression milestones and cross-character transfer.
- [Login & Character Selection](docs/LOGIN_AND_CHARACTER.md) — launcher integration, dashboard character profiles and verified session re-entry.
- [Reference Data](docs/REFERENCE_DATA.md) — Wowhead reference integration, item metadata, source probabilities and contextual tips.
- [Earnings Dashboard](docs/EARNINGS_DASHBOARD.md) — OCR-derived experience, gold and individual drop rates with layered charts.
- [MaxDPS](docs/MAXDPS.md) — controlled target-dummy trials, DPS and rotation analysis.
- [Research applications](docs/RESEARCH_APPLICATIONS.md) — domain-specific educational experiments and rationale.
- [Master Roadmap](docs/MASTER_ROADMAP.md) — product requirements, implementation phases and acceptance gates.
- [Cross-game reuse inventory](docs/CROSS_GAME_REUSE.md) — predecessor source audit and adaptation plan.
- [Agent instructions](AGENTS.md) — coding workflow and handoff requirements.
- [Development status](docs/DEVELOPMENT_STATUS.md) — verified progress and next task.
- [Architecture](docs/ARCHITECTURE.md) and [development guide](docs/DEVELOPMENT.md) — technical baseline.
- [Frame contract](docs/FRAME_CONTRACT.md) — frame descriptor, regions, bounds and ordering rules.
- [Event stream contract](docs/EVENTS.md) — NDJSON observation and session events, strict validation and stream rules.
- [Offline replay](docs/REPLAY.md) — replay manifests, BMP decoding and deterministic playback.
- [Native/Rust C ABI](docs/ABI.md) — session handles, ownership, buffer negotiation, back-pressure and panic containment.
- [Capture](docs/CAPTURE.md) — capture backend interface, window discovery and DPI handling.
