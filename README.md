# AnalyzerII

AnalyzerII is a Windows-first, profile-driven client observation and session analytics application, with portable offline replay and analysis components. It follows the architectural direction of ClientAnalyzer while establishing an independent codebase and data model.

## Technology

- C++23 and CMake: native capture abstractions, frame handling and replay tooling.
- Rust (edition 2024) and Cargo: deterministic parsing, recognition and rules engine.
- C# and .NET 10: desktop dashboard, session lifecycle, settings and reporting.

The initial milestone is a buildable development scaffold. Live capture, recognition, profile calibration, and desktop integration are subsequent milestones. The application is observational: it processes user-authorized visible data and recorded fixtures; it does not inject code, read protected process memory, or intercept private traffic.

## Planned capabilities

Dynamic interface discovery, capture/OCR, cooldowns, health, threat, fishing, inventory and supplies, progression goals, loot/currency/combat telemetry, status effects, AFK and capture-health monitoring, session efficiency/history, native notifications and connectivity recovery. All are roadmap requirements, not claims of implemented functionality. Reusable cross-application infrastructure is a central design objective.

## Development roadmap

- [Master Roadmap](docs/MASTER_ROADMAP.md) — product requirements, implementation phases and acceptance gates.
- [Cross-game reuse inventory](docs/CROSS_GAME_REUSE.md) — predecessor source audit and adaptation plan.
- [Agent instructions](AGENTS.md) — coding workflow and handoff requirements.
- [Development status](docs/DEVELOPMENT_STATUS.md) — verified progress and next task.
- [Architecture](docs/ARCHITECTURE.md) and [development guide](docs/DEVELOPMENT.md) — technical baseline.
