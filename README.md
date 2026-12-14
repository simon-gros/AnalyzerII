# AnalyzerII

AnalyzerII is a Windows-only, live-first gameplay observation, contextual intelligence and player-assistance application with supporting offline replay and analysis tools. It is built on Windows, for Windows. It follows the architectural direction of ClientAnalyzer while establishing an independent codebase and data model.

## Purpose & scope

AnalyzerII is intended as an educational and experimental software engineering project as well as a practical client-observation and session-analysis application. Following ClientAnalyzer's methodological approach, it studies dynamic state detection, visual recognition, event monitoring and deterministic simulated interactions through reproducible experiments. The offline laboratory works with synthetic or authorized recordings and does not send commands to an external application. Live analytics, recommendations and any authorized integrations are separate, explicitly documented capabilities. See [Purpose & Scope](docs/PURPOSE_AND_SCOPE.md) for the research principles and boundaries.

## Live-first product direction

Live-first development is now the primary product and acceptance model. AnalyzerII must continuously observe an authorized running game, interpret visible state in its edition/build and activity context, update the dashboard and provide timely, useful feedback during play. Replay and synthetic fixtures are supporting regression and research tools, not substitutes for representative live validation. Reuse existing capture, OCR, profile, event, chart and rule components; avoid duplicate pipelines or speculative systems detached from observed game behavior.

The intended operational loop is running game → continuous authorized capture → calibrated OCR/pixel recognition → typed game-context observations → temporal analysis → live dashboard, contextual reference sheets, notifications and player-facing actions (such as alerts, watchlists, checklists and suggested next steps). External game-control integrations remain separately permission-gated under P09; the default live experience does not issue game inputs. The operator plays the game.

Development must use repeated actual gameplay sessions, not just one recorded session or synthetic windows. The first priority is a validated live vertical slice using existing infrastructure, then incremental game-derived features. On-demand Wowhead enrichment extends to items, NPCs, spells, abilities and other supported observed entities; provider access and edition coverage must be verified.

See [Live gameplay development and acceptance](docs/LIVE_GAMEPLAY.md) and [Reference Data](docs/REFERENCE_DATA.md).

## Single-edition gameplay ontology

AnalyzerII supports one designated game edition only. Neutral domain terminology and reusable engineering components do not imply a multi-game product, a compatibility target for other editions, or a need for a universal game engine. Validate every game-specific semantic rule against the designated edition, current build, ruleset and actual visible evidence.

[Game ontology](docs/GAME_ONTOLOGY.md) establishes the neutral semantic model derived from the designated edition's published mechanics and reference database. [Gameplay use cases](docs/GAMEPLAY_USE_CASES.md) specifies 30 player-assistance workflows, including travel and service stops, trainer/rank/proficiency planning, supply contracts, reputation and trade currencies, collections and seasonal reminders, interaction explanations and recovery, companion care, equipment preparation and profession synergies. All are planned until validated in actual gameplay; shared capture, events and reference infrastructure must serve them.

## Prepopulated game reference database

The [Game Database](docs/GAME_DATABASE.md) provides curated edition/build-scoped offline class, ability, rank and other reference knowledge, separate from actual character observations. The first [Hunter pack](game-data/README.md) contains 71 ability definitions and 277 level/rank records plus selected Wowhead spell mechanics; coverage and build compatibility remain partial. Build a local SQLite projection without running the game or making network requests. Future P33 integration will check the local pack before cache or targeted live enrichment.

## Core learning curve

AnalyzerII is intended to accumulate persistent class-specific knowledge from successive character sessions. Observed leveling milestones, ability acquisition and ranks, rotation experiments and companion progression inform versioned, level-appropriate plans for new characters of the same class. Knowledge transfer preserves evidence and uncertainty without copying character-specific achievements or totals. The learner is a foundational component, not a separate optional utility. See [Learning Curve](docs/LEARNING_CURVE.md).

## Technology

- C++23 and CMake: native capture abstractions, frame handling and replay tooling.
- Rust (edition 2024) and Cargo: deterministic parsing, recognition and rules engine.
- C# and .NET 11: desktop dashboard, session lifecycle, settings and reporting.

The project has progressed beyond the initial scaffold to an integrated desktop prototype (P08.06). Native capture, recognition, profile calibration and deterministic replay are implemented in bounded slices; general live analytics and release acceptance remain open. The current implementation is observational: it processes user-authorized visible data and recorded fixtures; it does not inject code, read protected process memory, or intercept private traffic.

## Current development state — 2026-12-14

Reviewed source baseline: [39bed4d](https://github.com/simon-gros/AnalyzerII/commit/39bed4d24f6925184b81f98cf53aebae45716c86) (2026-12-14). Status below reflects that revision, not a release or independent execution of its tests.

| Area | Current capability | Remaining work |
| --- | --- | --- |
| P00–P01 | Windows build/check script, shared frame/event contracts, BMP replay and C ABI | Hosted verification unavailable under billing exception |
| P02 | WGC, explicit GDI/desktop fallback, window discovery, capture CLI and bounded lifecycle | Remaining DPI/multi-monitor matrix and post-fix soak |
| P03–P04 | Windows OCR, optional local PP-OCRv6 Medium, guarded pixel recognition, profile v2 and recording calibration editor | Representative guarded OCR acceptance and live editor source |
| P05–P07 | Offline ability readiness, health and threat panels, contextual advice and isolated simulation | Continuous calibrated live detector routing |
| P08 | WPF/MVVM shell, themes, 19 navigation entries, labeled sample dashboard, filtered events, masked previews and health replay/export | Tray, notification delivery, broader UI acceptance and integrated live metrics |
| P08.06 | Explicit PID WGC monitoring, opt-in region display and manual calibrated numeric snapshot | No continuous OCR metrics, automatic reconnect or verified character session |
| P32 | Synthetic EXP/hour, gold/hour and aggregate drops/hour chart with independent scales and gaps | Observed ledger, exact rates, selectable individual items and history |
| P31/P33/P34/P35 | Specifications and planned navigation (character selector disabled) | Implementation and acceptance pending |

The latest source handoff reports all eight local Release check stages passed, including 27 OCR preview checks and 91 shell checks. The live OCR demonstration used a synthetic window, not representative client accuracy evidence. Hosted Actions are reported as not run (billing) per the owner decision; no hosted pass or release readiness is claimed.

## Getting started (Windows 11 x64)

Install the prerequisites in [Development](docs/DEVELOPMENT.md), then run from the repository root:

```powershell
.\scripts\check.ps1
dotnet run --project desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release
```

The desktop starts idle. Choose Start demo in Overview for the bundled health replay; pause or finish to export played derived metrics to a new JSON/CSV file. Cooldowns, Health and Threat open independent offline tools. Sample mode is explicit and labeled. Diagnostics supports masked local replay previews. For authorized live window monitoring, see [Capture](docs/CAPTURE.md#overview-live-window-status-p0806) and [OCR](docs/OCR.md#live-numeric-snapshot-p0806); local verified models and a calibrated enabled field are required for numeric preview. No automatic external commands are issued.

## Capture CLI

After a Release build, run `build\native\analyzer-capture.exe --help`. See the [capture guide](docs/CAPTURE.md#capture-cli-p0205) for explicit window selection, local screenshots and recordings, offline replay and benchmarking.

## Remaining product capabilities

Beyond the implemented slices, the roadmap requires continuous calibrated capture/OCR and cooldown, health and threat integration; dynamic interface discovery; fishing, inventory and supplies; progression goals; loot/currency/combat telemetry; measured EXP/hour, gold/hour and individual item drops/hour; edition-specific contextual enrichment of observed items, NPCs, spells, abilities and other supported entities; status effects; AFK/capture health; efficiency/history; native notifications; connectivity recovery; and Battle.net launcher-to-designated-character login. These remain incomplete or planned as detailed in the phase status matrix. Reusable cross-application infrastructure is a central design objective. Additional planned research modules cover account-wide challenges and perk planning, competitive match review, professions and production, camp preparation, quests and instances, combat/companion learning, MaxDPS target-dummy training and rotation comparisons, equipment and economy, interface variants and ruleset compatibility.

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
- [OCR](docs/OCR.md), [Calibration](docs/CALIBRATION.md), [Cooldowns](docs/COOLDOWNS.md), [Health](docs/HEALTH.md) and [Threat](docs/THREAT.md) — implemented component contracts and limitations.

- [Live gameplay](docs/LIVE_GAMEPLAY.md) — primary development workflow, continuous analysis, proactive feedback, representative session validation and acceptance criteria.

- [Game ontology](docs/GAME_ONTOLOGY.md) and [Gameplay use cases](docs/GAMEPLAY_USE_CASES.md) — source-backed single-edition domain model and roadmap expansion P36–P40.
- [High Order starting-region data](docs/SKYBORNE_STARTER_DATA.md) — populated Alliance Hunter starting-zone reference pack, quest and NPC relations, racial abilities and departure handoff.
