<div align="center">

<img src="docs/assets/readme-banner.svg" alt="AnalyzerII — Understand your game as you play" width="100%">

**Track your leveling pace, review combat and see when your health or mana runs low.**

[![Platform](https://img.shields.io/badge/Platform-Windows%2011%20x64-0078D4?style=flat-square&logo=windows)](#try-the-prototype)
[![Status](https://img.shields.io/badge/Status-Prototype-D97706?style=flat-square)](#where-the-project-stands)
[![Reference data](https://img.shields.io/badge/Knowledge-Local%20reference%20packs-0F766E?style=flat-square)](#knowledge-that-stays-with-you)

[Try the prototype](#try-the-prototype) · [Live results](#where-the-project-stands) · [Learning from play](#learning-from-play) · [Roadmap](docs/MASTER_ROADMAP.md)

</div>

AnalyzerII is a Windows desktop companion for a single game edition. Open **Overview** alongside the game, choose which part of the interface to watch and review the readings as you play. Capture and analysis run locally. You control the character.

> [!TIP]
> **First visit?** After building, choose **Start demo** in Overview. The bundled replay shows simulated health readings without opening the game, setting up a profile or downloading OCR models.

## Where the project stands

**22 December 2026** · Overview opens maximized and idle. It runs **one watch at a time** and keeps the eight most recent Activity entries in view.

| Watch | What you can see | What the tests showed |
| --- | --- | --- |
| [XP bar](docs/EARNINGS_DASHBOARD.md#current-implementation) | Level progress, recent pace and estimated **Time to Level** | A seven-minute gameplay run recorded **21 rises** across 756 usable frames out of 816. At that pace, the estimate was **17–18 active minutes** to the next level. |
| [Combat HUD](docs/COMBAT_HUD.md#combat-in-overview-2026-12-22) | Health, mana, target, hits, kills, attributed XP and a damage chart for the last 12 completed fights | The reader tracked **four kills** in [two live sessions](docs/COMBAT_HUD.md#live-sessions-2026-12-22). It linked XP to **one fight**. The panel itself has only been tested offline. |
| [Numeric field](docs/OCR.md#continuous-numeric-watch) | A number, its unit, the age of the reading and how many frames were usable | The local text reader handled ten synthetic fields. Testing on a calibrated in-game number is still pending. |

**Combat history** · After a fight, the tracker waits up to eight seconds for late XP. The [chart](docs/COMBAT_HUD.md#settled-combat-statistics) compares damage dealt and taken on the same scale. Hover over a fight or use the left and right arrow keys to inspect its values. Gaps in a line indicate missing readings. Switching targets or starting another fight quickly can still affect the totals.

**Windows alerts** can flag an XP bar rise or low health or mana. The [resource rules](docs/COMBAT_HUD.md#low-health-and-mana-offline-2026-12-22) passed offline checks, and a silent test reached Windows notification history. Delivery during gameplay still needs verification. A [bar rebound](docs/AUDIT_2026-12-22.md#4-a-rebound-can-generate-a-false-xp-notification) can trigger an XP alert even when the pace calculation credits no gain.

[Development status](docs/DEVELOPMENT_STATUS.md#current-checkpoint) · [December 22 audit](docs/AUDIT_2026-12-22.md) · [Earlier reviews](docs/SOURCE_AUDIT.md) · [GUI review](docs/GUI_REVIEW.md)

## Try the prototype

Install the [Windows 11 x64 build prerequisites](docs/DEVELOPMENT.md#prerequisites), clone or download the repository, then run these commands in PowerShell from the repository root.

```powershell
.\scripts\check.ps1
dotnet run --project desktop/AnalyzerII.Desktop/AnalyzerII.Desktop.csproj -c Release
```

### Watch a live window

[Calibrate a local profile](docs/CALIBRATION.md#editor-wpf), select it in Overview and [connect an authorized window](docs/CAPTURE.md#overview-live-window-status-p0806). The bundled detectors start disabled. Choose the control that matches the field you want to monitor.

- **Review strip** selects a [calibrated bar](docs/CAPTURE.md#continuous-bar-measurement) using the detector ID and game UI scale. For XP, fill in **Your level** to add reference estimates.
- **Review number** selects a [numeric field](docs/OCR.md#continuous-numeric-watch). Enter the detector ID and game UI scale. This watch requires the local Medium OCR service and models.
- **Review combat** selects the [experimental HUD](docs/COMBAT_HUD.md#combat-in-overview-2026-12-22). It requires the same OCR setup, a matching HUD profile, a 3840 × 2036 client area and 100% game UI scale. Check both the unit frames and the floating text.

Inspect the proposed regions before choosing **Watch without preview**. Choose **Stop watching** or leave Overview to end the watch.

<details>
<summary><strong>Set up optional Windows alerts</strong></summary>

In **Settings → Alert preferences**, select **Register Windows alerts**. Use **Send silent test toast** and check Windows notification history with **Win + N**.

**Low health** is enabled by default at 30%. **Low mana** (20%) and **XP bar rise** alerts are opt-in. Choose **Save alerts** before starting the watch. Muting Windows alerts leaves detection and Activity running.

[Alert settings and delivery](docs/CAPTURE.md#optional-windows-alerts)

</details>

## How it works

<p align="center"><img src="docs/assets/workflow.svg" alt="Intended workflow: play, observe visible information, add knowledge and provide feedback" width="100%"></p>

AnalyzerII measures bar fills from pixels and reads text with **optical character recognition (OCR)**. The distinction matters when you ask how much XP you earned.

- **Observed** · Suppose the reader sees the XP bar at 75%. You are three quarters of the way through the level.
- **Estimated** · If you enter level 3, the local table gives a requirement of 1,400 XP. At 75%, about **350 XP** remain. After five active minutes, the reader uses confirmed gains to estimate Time to Level and XP/hour. The level table still needs verification against the current game build.
- **Attributed** · A floating XP number can tell you how much a fight awarded. If the reader cannot confirm the amount or link it to that fight, a dash means **unknown**. A change in the bar alone cannot identify the source.

[Recent pace](docs/EARNINGS_DASHBOARD.md#current-implementation) covers the last 60 seconds and shows how gaps affect the rate. The combined XP, gold and drops chart still uses sample data.

## Learning from play

**Why might a kill appear without XP?** The [proposed combat summary](docs/PROACTIVE_GAMEPLAY_REVIEW.md#the-first-player-facing-feature) would explain what the reader could verify after a fight. The reader might have lost sight of the text, seen the digits only once or confirmed an award between two fights. In that last case, the goal is to count the XP once for the session and leave its source open.

Two planned studies take this further. After a confirmed level gain, AnalyzerII would compare a suggested ability rank with the trainer’s visible offers. At the start of a fight, it would [estimate the chance of low health](docs/RESEARCH_APPLICATIONS.md#a-prediction-to-test-at-fight-start) from similar encounters and quietly check the forecast against later results. Personal learning requires a verified character and explicit opt-in. Neither study currently sends advice.

[Learning plan](docs/LEARNING_CURVE.md) · [Gameplay research](docs/RESEARCH_APPLICATIONS.md#proactive-gameplay-studies) · [Roadmap milestones](docs/MASTER_ROADMAP.md#learn-from-play-during-a2a4)

## Knowledge that stays with you

The desktop reads **59 XP requirements** from the progression pack, one for each level from 1 through 59. The [offline database tools](game-data/README.md) query all four packs with Python 3.11+ and SQLite. The Hunter and Skyborne starting-region packs include the following records.

<table>
<tr>
<td align="center" width="25%"><strong>71</strong><br>Hunter ability definitions</td>
<td align="center" width="25%"><strong>277</strong><br>Rank / level records</td>
<td align="center" width="25%"><strong>93</strong><br>Starting-region quests</td>
<td align="center" width="25%"><strong>85</strong><br>NPCs and quest targets</td>
</tr>
</table>

The fourth pack adds the Juvenile Vuldren, the target in the [Thendal Grove profile](docs/COMBAT_PROFILES.md). This example pairs a specific enemy and location with a player’s goal of advancing from level 3 to 4. You can inspect the profile offline. Hunter ranks are now type-checked when packs are built. Compatibility with the current game build and automatic lookup during play remain open.

[Starting-region data](docs/SKYBORNE_STARTER_DATA.md) · [Reference database](docs/GAME_DATABASE.md)

<details>
<summary><strong>Try an offline Hunter lookup</strong></summary>

With Python 3.11+ and SQLite JSON support, run these commands from the repository root. The first builds a local database. The second lists candidate ranks through level 4. The bundled Hunter pack returns **Aspect of the Monkey** and **Serpent Sting**. Check availability at the trainer.

```powershell
python game-data/build_database.py
python game-data/build_database.py --level 4
```

</details>

## What can it help with?

The [31 gameplay use cases](docs/GAMEPLAY_USE_CASES.md) describe the **planned experience** beyond the [current prototype](#where-the-project-stands).

<table>
<tr>
<td width="50%" valign="top">

### 📈 Leveling & progress

Track XP per hour and time to the next level against personal goals. See which ability ranks to check on your next trainer visit.

</td>
<td width="50%" valign="top">

### 🎣 Fishing & professions

Understand catch rates, gathering yields, skill improvements, recipe requirements and material shortages.

</td>
</tr>
<tr>
<td valign="top">

### ⚔️ Combat & companions

Track threat, cooldowns and companion status alongside health. Compare manual combat trials and use enemy profiles to review progress toward a leveling or loot goal.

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

Choose when to get a reminder, such as reaching a level goal or running low on a crafting material.

</td>
</tr>
</table>

<p align="center">
<img src="docs/assets/dashboard-concept.svg" alt="Illustrative dashboard concept showing fictional experience, gold, loot, activity trends and contextual reminders" width="100%">
<br>
<sub>Dashboard design concept with fictional values.</sub>
</p>

## Your control and privacy

Recording is opt-in. The current prototype keeps readings scoped to a watch. It does not verify character identity or build a personal history. AnalyzerII does not inject code, read protected process memory, intercept private traffic or issue gameplay commands. Any future external actions require separate authorization. Prohibited automation and restriction bypass are outside the [project scope](docs/PURPOSE_AND_SCOPE.md).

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
