# Purpose & scope

AnalyzerII continues the methodological direction of ClientAnalyzer: an educational and experimental software engineering project concerned with how visible graphical interfaces can be represented as structured, testable state. It is also intended to develop a practical observational dashboard. The implementation uses C++ for native systems work, Rust for recognition and deterministic analysis, and C# for desktop presentation.

## Primary operational objective

Live-first development is now the primary product and acceptance model. AnalyzerII must continuously observe an authorized running game, interpret visible state in its edition/build and activity context, update the dashboard and provide timely, useful feedback during play. Replay and synthetic fixtures are supporting regression and research tools, not substitutes for representative live validation. Reuse existing capture, OCR, profile, event, chart and rule components; avoid duplicate pipelines or speculative systems detached from observed game behavior.

The project follows the practical live-observation approach of Screen Watcher and ClientAnalyzer: the running game is the principal source of evidence, and useful player-facing outputs are the primary measure of success. Study actual game mechanics through supported visible information, corroborate with edition-specific reference sources, and provide context-sensitive feedback while the user plays. The educational laboratory is a secondary validation environment. See [Live Gameplay](LIVE_GAMEPLAY.md).

## Educational and technical objectives

- **Dynamic state detection:** identify relevant fields, panels and indicators even when their positions or presentation change.
- **Computer vision and OCR:** investigate pixel statistics, text recognition, calibration, temporal consistency and uncertainty under different rendering conditions.
- **Event monitoring:** distinguish valid zero, unavailable data, estimated values and explicitly observed state; study event deduplication, rates, thresholds and lifecycle transitions.
- **Simulated interactions:** use deterministic virtual scenarios and console/structured event outputs to examine state transitions, rule evaluation and scheduling without sending external-client commands from the laboratory.
- **Session analysis:** measure progression, resource consumption, activity, performance, connectivity and recovery using authorized visible input or synthetic recordings.
- **Controlled performance experiments (MaxDPS):** compare manually performed target-dummy rotations using fixed-duration damage measurements, repeated matched trials, observed ability timelines and isolated simulations. Study uncertainty and reproducibility instead of claiming an absolute optimum.
- **Learning from demonstrations and transfer:** study how observed progression milestones, ability sequences and companion development become reusable class knowledge, test compatible transfer to new characters, and measure uncertainty using held-out evidence and reproducible experiments.
- **Reproducibility:** publish testable hypotheses, sanitized fixtures, benchmark procedures and documented limitations; enable independent verification without requiring access to the target application.

## Practical scope and boundaries

The live application is intended to provide observation, accessible notifications, analytics and explanatory recommendations. The roadmap separately describes simulated action scheduling and optional explicitly authorized integration interfaces, including recovery. These are distinct from the educational replay laboratory. Do not claim that all future functionality is simulation-only or that a feature is implemented merely because it appears in the roadmap.

Use supported, user-authorized data sources and verify applicable integration permissions for the particular environment. No injection, protected memory access, private traffic interception, restriction bypass, credentials collection or stealth. Educational motivation does not override usage restrictions. Public terminology is application-neutral to support transferable research; descriptions must remain accurate about actual capabilities, limitations and side effects.

## Reproducible learning workflow

1. Start with an authorized running-game observation; derive synthetic or replay fixtures from verified scenarios for regression.
2. Define expected fields and a hypothesis.
3. Run continuous capture, OCR, typed analysis and real-time feedback under documented live conditions; reproduce failures using replay.
4. Compare outputs with ground truth; distinguish false positives, missed events and abstention.
5. Inspect a clearly labeled dashboard, reproduce errors, and document results.

See [Master Roadmap](MASTER_ROADMAP.md), [Research Applications](RESEARCH_APPLICATIONS.md) and [Cross-game reuse inventory](CROSS_GAME_REUSE.md) and [MaxDPS](MAXDPS.md). Current implementation status is tracked separately in [Development Status](DEVELOPMENT_STATUS.md).

## Single-edition domain scope

AnalyzerII supports one designated game edition only. Neutral domain terminology and reusable engineering components do not imply a multi-game product, a compatibility target for other editions, or a need for a universal game engine. Validate every game-specific semantic rule against the designated edition, current build, ruleset and actual visible evidence. The neutral vocabulary represents this game's mechanics and workflows, with explicit provenance from publisher and edition reference sources. See GAME_ONTOLOGY.md and GAMEPLAY_USE_CASES.md for the domain model and expanded practical roadmap.
