# GUI review — integrated gameplay monitoring workspace

Date: 2026-12-14. Source reviewed at [172e559](https://github.com/simon-gros/AnalyzerII/commit/172e5592249238ff01cbdde183de362c8f963b54). Scope: static inspection of WPF XAML, shell/navigation and presentation models, replay tool windows, shared theme/chart controls and existing tests. No actual rendered screenshots or Windows usability test. Owner direction: large information-rich dashboard, maximized by default; Health and Threat should be monitoring modules integrated into the dashboard, not distracting standalone pop-ups. Apply this direction to Cooldowns and future live modules too; optional explicitly opened offline diagnostic tools may remain during migration. The existing active queue and feature scope remain unchanged.

## December 22 follow-up

The [combat watch](COMBAT_HUD.md#combat-in-overview-2026-12-22) adds 11 Overview tiles, including Health and Mana, and a comparison of up to 12 settled fights. The integrated layout has offscreen checks. Activity combines settled fights with [resource warnings and recoveries](COMBAT_HUD.md#low-health-and-mana-offline-2026-12-22). The recorded live sessions used a probe. The separate Combat grinding workspace and concurrent Threat and Cooldown monitoring remain planned.

The XP watch adds [recent pace and reference estimates](EARNINGS_DASHBOARD.md#current-implementation). Calibration now protects unsaved drafts and refreshes the shell profile list. Verify the prompt interactively and check target swaps, gaps and rebound alerts against the [new audit](AUDIT_2026-12-22.md).

## December 21 follow-up

The [reviewed desktop](../desktop/AnalyzerII.Desktop/MainWindow.xaml) now starts maximized, has 20 navigation entries including Combat, and displays one live watch with coverage and age. An XP watch adds Activity, level pace and estimated Time to Level. Settings supports registration, a silent Windows test and an opt-in XP rise rule. Health, Threat and Cooldowns still open offline tools.

| Workflow | Recommended change | Check |
| --- | --- | --- |
| Connect | Offer selectable windows from the native discovery list and enabled detectors from the chosen profile. Retain manual PID and rectangle controls under diagnostics. | Ambiguous targets require an explicit choice. Review the crop before any watch begins. |
| Calibrate | Add visual fill-colour sampling, row choice, divider masks and alternate XP colour. Protect dirty drafts and refresh the shell profile list. | Create and use a local profile without restarting. Cancel a switch without losing edits. |
| Monitor | Group live Start, Pause and Stop in the session bar. Keep diagnostics and replay actions separate. | Today leaving Overview revokes the grant. Require explicit session-wide permission and visible status before enabling monitoring across sections. |
| Compare | Project Health, Mana, Threat and Cooldowns from shared observations. Show measured rates only when qualified. | Exercise concurrent fields, missing data and resize without extra windows, duplicate capture or sample substitutions. |

See the [source review](SOURCE_AUDIT.md#review-findings) for reproducible checks. The remaining sections preserve the original December 14 assessment and target design.

## December 14 inventory and assessment

| Surface | Current source behavior | Assessment |
| --- | --- | --- |
| Main window | [MainWindow.xaml](../desktop/AnalyzerII.Desktop/MainWindow.xaml): 1180×740 DIP initial restore size, min 760×480, centered; no maximized state before this review | Start maximized using normal Windows work area; keep restore/resize/minimize, no fullscreen/topmost. |
| Session header | Wrapped brand/status/profile (210 DIP)/disabled character/realm (210 DIP), Start demo/Pause/Stop; muted static status dot | Preserve persistent session controls but distinguish live Start analysis and replay controls, source/window state and verified identity; compact responsive layout. |
| Sidebar | [Navigation.cs](../desktop/AnalyzerII.Core/Shell/Navigation.cs): 19 entries in six groups at the reviewed source baseline, 7 available (Overview, Cooldowns, Health, Threat, Profiles, Settings, Diagnostics), 12 planned; 232 DIP fixed width, phase IDs, keyboard navigation, remembered selection | Stable IDs useful. Prioritize available player workflows, place roadmap IDs/unfinished navigation under a collapsed planned/features section; retain routes. Allow compact rail and readable labels/tooltips. No new standalone page per UC. |
| Overview | [Overview.cs](../desktop/AnalyzerII.Core/Shell/Overview.cs): 14 equal-weight cards, 210 DIP column sizing up to six, sample/replay/none/live enum, sample EXP/gold/drops chart, activity timeline | Information hierarchy absent; health/threat/cooldown and critical status need compact always-visible prominence, rates and session context next. Unknown must not look like measured zero. |
| Capture/diagnostics | Overview contains expandable WGC PID, X/Y/W/H, detector ID, UI scale, manual Read number and optional image preview. Export control describes demo frames. | Move technical controls and demo export to Setup/Diagnostics/History as appropriate, leaving an explicit friendly attach/profile/start workflow. Keep preview hidden by default and revoke on hide; analysis authorization independent. |
| Health | [HealthWindow.xaml](../desktop/AnalyzerII.Desktop/Health/HealthWindow.xaml), [code-behind](../desktop/AnalyzerII.Desktop/Health/HealthWindow.xaml.cs): standalone replay, entity cards, HP bars, amounts/ratio/role/trend/quality, threshold settings and 30 s replay chart; own timer | Reuse cards, trend and evidence models; extract a compact embedded summary and full detail in main shell. Retain historical replay/rule editing under explicit History/Settings. No popup or independent live timer. |
| Threat | [ThreatWindow.xaml](../desktop/AnalyzerII.Desktop/Threat/ThreatWindow.xaml), [code-behind](../desktop/AnalyzerII.Desktop/Threat/ThreatWindow.xaml.cs): standalone replay, status/advice, 10-column table (965 DIP combined fixed widths), target-specific 30 s trend, own timer | Compact target/role-aware summary and ranked rows, full table/trend in main content on selection. Hide diagnostic association/metric scores by default but retain in detail. No inference of aggro from unsupported data. |
| Cooldowns | [AbilityWindow.xaml](../desktop/AnalyzerII.Desktop/Abilities/AbilityWindow.xaml), [code-behind](../desktop/AnalyzerII.Desktop/Abilities/AbilityWindow.xaml.cs): standalone replay with sortable cards, priorities, readiness status, independent timer and opt-in sound/flash | Integrate same read-only readiness into Combat workspace/Overview; replay priority controls stay in isolated lab. Replace replay sound path with silent visual demonstration, except explicit P11 test notification; current opt-in replay sound conflicts with no replay side effects requirement. |
| Earnings | [RateChartView](../desktop/AnalyzerII.Desktop/Design/RateChartView.cs): independent scales, gaps, legend toggles, keyboard inspection, up to 9 series/240 points in model; only 3 palette colors reused | Preserve chart. Add explicit item selection, stable series identity/colors plus dash/labels as needed, actual units/time/coverage, distinct no-data vs zero. Limit visible series, paginate/select remaining items rather than discard data. |
| Settings | MainWindow appearance, reduced-motion and saved alert policy editing, textual previews; no actual delivery | Retain, group settings by monitoring, appearance and alerts. Separate mute from stop, add opt-in real notification test and no focus-stealing. |
| Diagnostics/History | Imported bounded NDJSON event log with filters and sortable list, synthetic validation, replay/export | Retain and expand to incremental live diagnostics and historical review; never replace the live Overview with a loaded replay without explicit mode transition. |
| Calibration | Separate recording-based editor and capture preview | Keep explicitly opened setup tool until it can reuse live authorized regions. No requirement to make every configuration dialog an embedded page now. |
| Design system | [Controls.xaml](../desktop/AnalyzerII.Desktop/Design/Controls.xaml), [Dark](../desktop/AnalyzerII.Desktop/Design/Dark.xaml), [Light](../desktop/AnalyzerII.Desktop/Design/Light.xaml), [CardColumns](../desktop/AnalyzerII.Desktop/Design/CardColumns.cs) | Preserve navy/teal dark/light, shared resource keys, keyboard/focus, reduced motion and contrast tests. Improve semantic state hierarchy, typography, spacing and adaptive content; no wholesale XAML rewrite. |

Actual live functionality is still limited to explicit WGC window status and manual numeric preview. The health replay can populate the Overview during demo playback; none of the Health/Threat/Cooldown views currently receives continuous live game data. 14 metrics and 19 routes are UI inventory, not completed live features.

## Target layout

One normal, maximized AnalyzerII window on its selected Windows monitor, with ordinary taskbar and system window controls; never automatically cover or activate over the game. Do not equate maximized with exclusive fullscreen or always-on-top. Multi-monitor companion use is supported as a layout objective; do not assume everyone has a second monitor. On one monitor the user can restore, snap, minimize or explicitly switch. No forced monitor selection or automatic focus on notifications.

Wide workspace (illustrative, not measured breakpoints):

```text
+-----------------------------------------------------------------------+
| AnalyzerII | Source / character / quality | Start Pause Stop | Mute    |
+-----------+-----------------------------------------------------------+
| Overview  | HEALTH / target / freshness | THREAT | ABILITIES          |
| Combat    |-----------------------------------------------------------|
| Activities| XP / h    Time to Level    Gold / h    Drops / h          |
| Progress  |------------------------------+----------------------------|
| Economy   | Earnings trends              | Activity / contextual      |
| Reference | selectable item series       | reminders / reference      |
| History   |                              | details (selected entity)  |
|-----------|------------------------------+----------------------------|
| Setup     | bags / effects / fish / session coverage / other metrics   |
+-----------+-----------------------------------------------------------+
| Nonintrusive session status | capture / OCR age | alert count           |
+-----------------------------------------------------------------------+
```

This is a hierarchy, not a requirement to fit every future value at once. Existing IDs and features remain; group cards and use compact strips/summary + drill-down. First screen should prioritize session controls, observed player vitals, relevant threat and ability state, core progression and earnings (EXP/hour and adjacent estimated Time to Level, remaining XP and rate window), and latest meaningful events; move technical metadata to details. A consistent compact monitoring strip remains visible when navigating to other main-workspace pages. No second capture subscription per panel. Overview is the clean default on first launch; retain last-view preference (an optional explicit return-to-Overview setting can be added later if useful).

At wide widths arrange compact combat summary across top and main chart/activity columns. At narrower effective DIP widths (including high Windows DPI), collapse sidebar and stack or tab secondary content, use bounded local scroll for lists and preserve access to essential controls without horizontal clipping. At small restored size, prioritize source/status and stop/pause plus selected view; not all cards must fit without scroll. Reuse CardColumns; choose and test actual breakpoints based on available content width, not physical monitor pixels. Chart/activity grid currently hardcodes a 230 DIP minimum for the right column; adapt it rather than force two columns at all sizes. Avoid nested unbounded scroll and repeated full view rebuilds. Keep high contrast, keyboard focus, screen-reader names and meaningful noncolor labels.

## Monitoring modules: one state, multiple views

**Health:** on Overview show player health bar with numeric current/max and percent only when qualified, status and age, optional target/pet/group rows when actually visible and supported. Existing aggregate Lowest HP is insufficient to identify the player or entity needing attention; keep lowest party HP as a separate labeled context metric. Role/identity unknown remains explicit. No false zero bar when missing, and no last-known value styled as current. Detail view inside main shell provides entity cards, shared percent trend/gaps and actual threshold settings/reasons. HP threshold transitions use existing reconciled evidence and shared rules, not a WPF timer. Player/pet/group/target support is conditional on actual evidence.

**Threat:** on Overview show current target context, observed player/party threat state, appropriate role-based warning/margin and age only when qualified; distinguish raw vs normalized meter and target changes. Solo/unavailable/unknown not presented as safe or zero; no invented threat without a readable supported indicator. A few important rows and optional trend in summary; full table and target-specific role history in same-window detail. Reuse tracker/quality/association and separate recommendation from observed fact. No modal warnings.

**Cooldowns:** compact visible ability readiness with actual observed state, estimate distinguished and stale/unknown; sortable full view in same main window. No automatic ability input. Health/threat/cooldowns consume the same authorized observation state and remain active when navigation changes. A user clicking Health or Threat, including Ctrl+2/3, navigates to embedded detail; no ToolWindows.Open for these live views. Ctrl+1 likewise for cooldowns. Historical replay tools remain explicitly labeled under History/Diagnostics, with independent playback and no live alerts. Prefer extracting reusable UserControls/DataTemplates and view models from current windows; remove standalone wrappers only after all replay/threshold/sort/trend functionality and tests have migrated. The live UI may not have a separate dispatcher playback clock, and it must not start a new OCR worker on navigation.

## Notifications and attention management

Dashboard is the default output: compact inline status, timeline and persistent alert list; optional configured Windows toast/sound via P11 on qualified transitions only. No automatic popups, modal dialogs, focus stealing, flashing windows, always-on-top or switching navigation for monitoring events. Respect reduced motion, user mute, OS notification settings/Do Not Disturb, category cooldown/dedup and explicit acknowledgement without erasing measured event history. Only explicit user actions such as file picker or configuration can open a dialog; notification activation may navigate if the user chooses it. Do not override Windows foreground behavior. No audio/OS toast in sample/replay except explicit test toast; preserve offline feedback as silent visual indicator.

## Implementation and verification mapping (not a second roadmap)

| Existing task | Change |
| --- | --- |
| P08.02/.06 now | Maximized MainWindow startup with normal restore dimensions and test guard; no topmost or forced focus. |
| P08.03–.05 with A1/A2 | Reorganize Overview around real field, add shared compact health/threat/cooldown placeholders that state unavailable until evidence, same-window navigation for implemented monitors; move PID/crop/detector diagnostic controls out of primary surface. Avoid implementing all planned pages first. |
| P08.09/P05–P07/P09/P11 with A2/A6 | Integrate one real data field via SA01–SA07; bind shared monitor view model to Overview and detail, extend existing detectors incrementally; one policy/sink. No separate live timer or window. |
| P32/P33/P35 with A3/A4 | Measured rates, entity sheet and class/quest/trainer checklist in main content/context pane. Reuse charts; no new window or speculative visualization framework. |
| P08.06/.07/P11/P34 with A5 | Responsive layout, tray/minimize behavior and verified session identity; test native window focus, monitor work area and actual live pause/recovery. |
| P08.07/P10 | Complete visual and accessibility checks before release. |

Acceptance additions: static XAML guard for maximized startup (added with this review); Windows launch/restoration/minimize smoke at actual setup, 1920×1080/2560×1440/3840×2160 as available or equivalent synthetic viewport fixtures, 100/125/150/175% DPI where available (do not require user to change game setup), restored minimum and snap/secondary-monitor behavior; dark/light and high-contrast accessibility, text length/scale and keyboard-only navigation, screen-reader status and focus, visible essential controls, no clipping or horizontal overflow in primary workspace. Verify Health/Threat/Cooldowns navigation and shortcuts don't create additional top-level windows, and page switches don't stop approved monitoring or restart worker. Explicit replay access remains; sample/live isolation; no unrequested focus activation on normal or threshold events; no replay sounds. Test stale/unknown/no target/no pet/party, disabled alerts and capture interruption, bounded updates and chart behavior under high-rate input. Compare actual Windows screenshots before claiming visual acceptance. Use existing DesignTests/NavigationTests/OverviewTests/ShellTests and add targeted assertions, not a new UI framework. Actual game validation remains A1/A2 and domain gates.

## Status of the December 14 review

Only the initial maximized window attribute and static test are implemented here. All embedded monitor migration, layout changes, no-popup routing and live integration remain planned. Original windows, navigation and tests are preserved for now; no feature deletion. No Windows build, screenshot or runtime test was performed. See [Master Roadmap](MASTER_ROADMAP.md) and [Source Audit](SOURCE_AUDIT.md) for active implementation sequence and code seams.

## Combat grinding-profile workspace (owner direction)

Add a dedicated Combat entry (distinct from Combat Analytics) for profile selection, NPC/area reference, manual grind goals and measured throughput. Keep active profile/goal visible in Overview; Health, Threat and Cooldowns stay shared. Use existing chart and reference context pane; no separate window or monitoring engine. See [Combat Profiles](COMBAT_PROFILES.md).
