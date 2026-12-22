<div align="center">

<img src="docs/assets/readme-banner.svg" alt="AnalyzerII — Understand your game as you play" width="100%">

**A desktop companion for understanding your gameplay, tracking your progress and making better-informed decisions.**

[![Platform](https://img.shields.io/badge/Platform-Windows%2011-0078D4?style=flat-square&logo=windows)](#try-the-prototype)
[![Status](https://img.shields.io/badge/Status-Active%20development-D97706?style=flat-square)](#where-the-project-stands)
[![Reference data](https://img.shields.io/badge/Knowledge-Local%20reference%20packs-0F766E?style=flat-square)](#knowledge-that-stays-with-you)

[Explore the features](#what-can-it-help-with) · [See development progress](docs/DEVELOPMENT_STATUS.md) · [Browse the roadmap](docs/MASTER_ROADMAP.md) · [Try the prototype](#try-the-prototype)

</div>

> [!IMPORTANT]
> AnalyzerII is a **Windows 11 prototype**. Overview runs one approved watch at a time. Choose a bar, a numeric field or the experimental combat HUD. XP bar movement and estimated Time to Level have been observed in gameplay. Combat XP coverage is incomplete.

## Meet AnalyzerII

Imagine leveling a character while a second window keeps track of what you accomplish, explains the items you discover, and reminds you about useful opportunities you might otherwise miss.

AnalyzerII is being built to do exactly that. It is a Windows desktop companion focused on a single designated game edition. Its aim is to turn visible gameplay information into useful insights, without requiring you to manually record every statistic or repeatedly look up familiar game mechanics.

You play the game. AnalyzerII helps you understand what is happening.

## What can it help with?

The following is the **planned player experience**. Individual features become available as they are implemented and tested against actual gameplay.

<table>
<tr>
<td width="50%" valign="top">

### 📈 Leveling & progress

Track experience per hour, estimated time to the next level, levels, milestones and personal goals. Find candidate ability ranks to learn when visiting your class trainer.

</td>
<td width="50%" valign="top">

### 🎣 Fishing & professions

Understand catch rates, gathering yields, skill improvements, recipe requirements and material shortages.

</td>
</tr>
<tr>
<td valign="top">

### ⚔️ Combat & companions

Review health, ability readiness, threat and companion status. Compare manually performed combat trials to understand your damage output.

</td>
<td valign="top">

### 🪙 Gold, loot & inventory

See experience, gold and individual item acquisition rates together. Understand item rarity, documented uses and available bag space.

</td>
</tr>
<tr>
<td valign="top">

### 🧭 Quests & exploration

Follow objective progress, discover relevant reference information, and prepare for travel, trainer visits or instance entry.

</td>
<td valign="top">

### 🔔 Contextual reminders

Receive configurable notifications for meaningful observed changes, such as a progression milestone or a low supply of an important item.

</td>
</tr>
</table>

Additional planned workflows include reputation, supply contracts, equipment comparison, campsite preparation, collections, personal match review and cross-character progression. Explore the [31 gameplay use cases](docs/GAMEPLAY_USE_CASES.md) for the full picture.

<p align="center">
<img src="docs/assets/dashboard-concept.svg" alt="Illustrative dashboard concept showing fictional experience, gold, loot, activity trends and contextual reminders" width="100%">
<br>
<sub>Design illustration with fictional values — not a screenshot of the current application.</sub>
</p>

## How it works

<p align="center"><img src="docs/assets/workflow.svg" alt="Intended workflow: play, observe visible information, add knowledge and provide feedback" width="100%"></p>

AnalyzerII uses screen capture and **optical character recognition (OCR)** — technology that reads text from images — alongside visual recognition to understand selected parts of the game interface. It combines qualified observations with a local reference database, so it can distinguish what is happening now from what is documented about the game.

For example, after a character gains a level, a future trainer assistant could consult the local ability database to identify ranks worth checking. It would only mark an ability as learned when there is actual evidence of that change.

The goal is continuous analysis during play. Recording and replay support testing and retrospective review; they are not required for the intended live experience.

## Knowledge that stays with you

Four versioned packs cover Hunter abilities, the starting region, a supplemental combat NPC and level progression. The progression pack lists 59 XP requirements for advancing from levels 1 through 59. All four can be queried offline with the Python/SQLite tools. Compatibility with the current game build still needs verification.

<table>
<tr>
<td align="center" width="25%"><h2>71</h2>Hunter ability definitions</td>
<td align="center" width="25%"><h2>277</h2>Rank / level records</td>
<td align="center" width="25%"><h2>93</h2>Starting-region quests</td>
<td align="center" width="25%"><h2>85</h2>NPCs and quest targets</td>
</tr>
</table>

The Hunter and Alliance starting-region packs cover selected class abilities, companion training, racial abilities, quests, NPCs, areas and travel connections. They are partial reference datasets, not an exhaustive catalog, and their compatibility with the current game build must be verified.

The [Thendal Grove grinding profile](docs/COMBAT_PROFILES.md) links an enemy, location and manual leveling goal for offline inspection. The Combat workspace, automatic reference lookup and cross-character learning are planned.

[Explore the reference database](game-data/README.md) · [Starting-region data](docs/SKYBORNE_STARTER_DATA.md) · [Learning system](docs/LEARNING_CURVE.md)

## Where the project stands

As of **December 22, 2026**, the desktop starts maximized and idle. You can try the bundled replay immediately after building. Live monitoring requires an authorized window and a calibrated local profile.

| Area | Available today | What still needs work |
| --- | --- | --- |
| Overview | One active watch and recent Activity in the maximized desktop | Concurrent monitoring across workspaces, Threat and Cooldowns |
| Leveling | [Bar pace, recent pace and estimated Time to Level](docs/EARNINGS_DASHBOARD.md#current-implementation). Enter a level for estimated XP remaining and XP/hour. | Reliable award-based EXP/hour, gold and item rates |
| [Combat HUD](docs/COMBAT_HUD.md#combat-in-overview-2026-12-22) | Health, mana, target, damage, kills, attributed XP and a chart of settled fights | The reader ran live. The integrated panel needs a gameplay run. Target changes, gaps and late XP can distort totals. |
| Numeric OCR | Manual snapshots and a persistent local worker tested with synthetic fields | Verification on a real numeric game field |
| Windows alerts | XP rises and [low health or mana](docs/COMBAT_HUD.md#low-health-and-mana-offline-2026-12-22), mute, cooldown and a silent test in Windows history | Verify gameplay delivery, recovery and Do Not Disturb |
| Replay and calibration | Offline Health, Threat and Cooldowns tools, calibration editor with draft protection and demo export | Live Threat and Cooldown panels, interactive editor checks |
| Reference data | Four offline packs, eight passing database tests and a desktop progression reader | Hunter rank validation, build compatibility and observed entity lookup |

The live estimate uses confirmed changes in the XP bar after five active minutes. The game can award different amounts of XP at different levels. A percentage change alone cannot establish the exact award. The multi-series EXP, gold and drops chart still uses labeled sample data.

[Evidence and limitations](docs/DEVELOPMENT_STATUS.md#current-checkpoint) · [Roadmap](docs/MASTER_ROADMAP.md#immediate-queue--live-first) · [December 22 audit](docs/AUDIT_2026-12-22.md) · [Earlier audits](docs/SOURCE_AUDIT.md) · [GUI review](docs/GUI_REVIEW.md)

## Try the prototype

AnalyzerII currently targets **Windows 11 x64**. There is no finished consumer installer advertised here; the current workflow is to build the prototype from source.

1. Install the prerequisites listed in the [development guide](docs/DEVELOPMENT.md).
2. Clone or download this repository.
3. Open PowerShell in its root directory and run:

```powershell
.\scripts\check.ps1
dotnet run --project desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release
```

Select **Start demo** in Overview to explore the synthetic health replay without running the game. The tracked detectors start disabled. For live use, [calibrate a local profile](docs/CALIBRATION.md#editor-wpf), then [connect an authorized window](docs/CAPTURE.md#overview-live-window-status-p0806).

- Choose **Review strip** for a [calibrated bar](docs/CAPTURE.md#continuous-bar-measurement). For XP, **Your level** enables a reference estimate. The level is entered manually.
- Choose **Review number** for a [numeric field](docs/OCR.md#continuous-numeric-watch) using the local OCR service.
- Choose **Review combat** for the [experimental HUD](docs/COMBAT_HUD.md#combat-in-overview-2026-12-22). It requires a matching local HUD profile, a 3840 × 2036 client, 100% game UI scale and the local Medium OCR service and models. Review both the unit frames and the floating-text region.

Check the proposed regions before selecting **Watch without preview**. Leaving Overview ends the watch. Register [Windows alerts](docs/CAPTURE.md#optional-windows-alerts) in Settings for desktop notifications. Low health defaults to enabled at 30%. Low mana (20%) and XP rises are opt-in.

To experiment with the reference database independently, install Python 3.11+ and follow the [database guide](game-data/README.md).

## Your control and privacy

AnalyzerII is designed around user-authorized visible information. The current software does not inject code into the game, read protected process memory, intercept private traffic or issue external gameplay commands. Recording is opt-in. The default planned experience provides information and guidance while the player remains in control. Any future integration involving external actions is separately permission-gated; prohibited automation and restriction bypass are outside the project scope.

The project also serves as an educational software-engineering laboratory for computer vision, OCR, data analysis and reproducible experiments. See [Purpose & Scope](docs/PURPOSE_AND_SCOPE.md).

## Explore the project

| For players and curious visitors | For developers and contributors |
| --- | --- |
| [Gameplay use cases](docs/GAMEPLAY_USE_CASES.md) | [Development guide](docs/DEVELOPMENT.md) |
| [Live gameplay vision](docs/LIVE_GAMEPLAY.md) | [Architecture](docs/ARCHITECTURE.md) |
| [Game database](docs/GAME_DATABASE.md) | [Master roadmap](docs/MASTER_ROADMAP.md) |
| [Earnings dashboard](docs/EARNINGS_DASHBOARD.md) | [Development status](docs/DEVELOPMENT_STATUS.md) |
| [MaxDPS research](docs/MAXDPS.md) | [Agent instructions](AGENTS.md) |
| [Character learning](docs/LEARNING_CURVE.md) | [Game ontology](docs/GAME_ONTOLOGY.md) |

<details>
<summary><strong>Technical stack and component documentation</strong></summary>

| Technology | Role |
| --- | --- |
| C++23 / CMake | Native capture, frame handling and replay |
| Rust 2024 / Cargo | Recognition, parsing and deterministic analysis |
| C# / .NET 11 / WPF | Windows interface, settings and session presentation |
| Python / SQLite | Offline reference pack authoring and queries |

- [Capture](docs/CAPTURE.md), [OCR](docs/OCR.md), [Calibration](docs/CALIBRATION.md)
- [Frame contract](docs/FRAME_CONTRACT.md), [Event stream](docs/EVENTS.md), [Native/Rust ABI](docs/ABI.md), [Replay](docs/REPLAY.md)
- [Cooldowns](docs/COOLDOWNS.md), [Health](docs/HEALTH.md), [Threat](docs/THREAT.md)
- [Reference data](docs/REFERENCE_DATA.md), [Login and character selection](docs/LOGIN_AND_CHARACTER.md)
- [Research applications](docs/RESEARCH_APPLICATIONS.md), [Predecessor reuse inventory](docs/CROSS_GAME_REUSE.md)

After a Release build, run `build\native\analyzer-capture.exe --help` for the capture CLI.

</details>

---

<div align="center">

**AnalyzerII** · Observe. Understand. Learn.

[Development history](https://github.com/simon-gros/AnalyzerII/commits/main/) · [Report an issue](https://github.com/simon-gros/AnalyzerII/issues)

</div>
