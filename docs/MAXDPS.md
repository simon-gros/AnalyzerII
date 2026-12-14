# MaxDPS — rotation training and comparative DPS research

Status: planned (P31). MaxDPS is the internal AnalyzerII module name, not a claim of affiliation with another product or of mathematically guaranteed optimal damage. Its objective is to help the operator improve manually performed ability rotations through repeatable target-dummy experiments, accurate measurement and retrospective analysis. It is an applied educational laboratory in computer vision, temporal event reconstruction, statistics and controlled experimentation.

Implementation checkpoint (2026-12-14): planned navigation only. P05 cooldown evidence and isolated simulation, P06/P07 offline panels, and P01 replay/contracts are prerequisites; no MaxDPS trial coordinator, observed damage timeline, matched-trial comparison or validated DPS result exists in the reviewed tree.

## 1. User workflow

1. Select the MaxDPS view, character/profile and supported target-dummy scenario; confirm calibrated regions and source availability. Use a single stationary dummy by default; separate multi-target scenarios.
2. Choose a baseline rotation or priority description, warm-up, duration (default 180 seconds, configurable), and a trial label. Record comparable build/equipment, relevant effects, consumables, target count/type, starting resources and available cooldowns; unknown conditions remain unknown. The operator performs abilities manually.
3. Start the measurement window explicitly or opt into a verified observed combat boundary. The display shows current DPS and observed timeline without sending commands. At expiry, close the observation window and notify the operator if enabled. Late periodic damage is excluded from fixed-window totals unless a separately defined tail-analysis metric is selected.
4. Review the completed trial, ability contribution, observed sequence, resource/effect/cooldown utilization and quality flags. Save as baseline or candidate if desired.
5. Repeat under matched conditions. Change one rotation/priority variable at a time where practicable, alternate A/B trial order and allow resources, effects, cooldowns and meter baseline to return to comparable starting states. Compare distributions rather than isolated peaks.
6. Review evidence-based post-trial suggestions and try a revised rotation manually. Offline simulation may generate candidate sequences; validate them with new observed trials before making performance claims.

## 2. Source hierarchy and observation model

Use the common C++ capture and Rust OCR/pixel infrastructure. Select calibrated visible damage meter regions, cast bar, cooldown icons, combat messages, effect indicators and resource gauges; optionally accept permitted user-provided combat records. Do not assume any optional panel or format is available. If only a DPS meter is readable, retain the displayed value and quality but do not claim a reconstructed sequence. Meter resets, cumulative counters, target changes, clipping and OCR drift require explicit detection; suppress unreliable intervals instead of treating them as zero.

Suggested typed contracts (extend P01 versioned envelopes, do not introduce a parallel event bus):
- TrialSpec: trial_id, scenario_id, profile_version, client_build (optional local), character_id (pseudonymous), rotation_id, warmup_ms, duration_ms, target_count, conditions and source capabilities.
- TrialEvent: event_id, session_id, trial_id, event_time_ms (optional), observed_time_ms, ability_id (optional), actor_kind, target_id (optional), event_kind, amount (optional), unit, confidence, quality, source and provenance.
- TrialResult: effective window, observed damage, elapsed DPS, optional active DPS, measured/estimated status, event coverage, ability timeline summary, validity, invalidation reasons and comparison cohort.

Events include cast start/completion/cancel, damage, periodic tick, auto-attack, companion damage, effect application/refresh/expiry, resource observation and cooldown observation. Never treat a damage tick as a separate cast without supporting evidence; aggregate and per-ability events must not be added together. Store only supported timestamps and report timing granularity.

## 3. Metrics and experiment design

Primary metric: sustained DPS = confirmed damage attributed to the selected actor scope and target scope within the fixed measurement window / elapsed measurement seconds. For zero-length windows the metric is unavailable; for valid nonzero windows with confirmed zero damage it is zero. When meter and event sources disagree, preserve provenance and flag discrepancy. Active DPS, meter-displayed DPS and burst DPS (e.g. 10-second or 30-second window) are separate labeled metrics. Do not compare trials with different denominators, target counts, actor scopes, source definitions or incompatible build conditions without explicit warnings.

Secondary metrics, where supported: total damage, peak rolling DPS with window, cast completions, per-ability damage and share, observed cast intervals, ability use frequency, effect uptime with coverage, resource caps/starvation, critical-hit rate, active time and idle gaps. Distinguish measured from derived and estimated quantities. Personal and companion damage may be combined only if explicitly disjoint and selected.

Comparison protocol:
- Minimum suggested starting sample: three valid trials per candidate, with five or more preferred; this is a practical starting point, not a guarantee of statistical power. Show individual runs, sample size, mean, median, standard deviation where n>=2, range and optionally confidence intervals with assumptions.
- Compare identical duration, actor/target scope, measurement definition, build, buffs and gear/resource conditions; flag unknown metadata and allow explicitly labeled exploratory comparisons.
- Relative improvement = (candidate mean - baseline mean) / baseline mean * 100, only for positive comparable baseline. Show absolute difference too. Small samples and overlapping variability warrant cautious language. No causal or statistical significance claim without an appropriate design and analysis.
- Predefine invalidity rules: lost capture/network, ambiguous target, counter reset, extraneous participants/targets where detectable, inadequate coverage, incomplete window, or configuration changes. Retain the trial and reason; never silently discard low-DPS runs.
- Compare opener and sustained segments separately, and avoid reusing a peak burst as sustained DPS. Save configuration and versioned metric definitions for reproducibility.

## 4. Rotation analysis and optimization

The initial MaxDPS implementation is an observational coach, not an external input executor. Build a timeline of what was observed and compare manually labeled sequences or priority policies. Post-trial reports may identify candidate changes with explicit evidence and limitations: longer-than-expected intervals, unused opportunities when readiness is reliably observed, resource constraints, observed buff gaps and ordering differences. Distinguish unobserved events from confirmed missed opportunities.

Use the P27 isolated virtual combat laboratory to investigate candidate policies with configurable synthetic ability parameters, cooldowns, cast durations, shared cooldown, resource regeneration/cost, effects and random seed if modeled. Search or compare alternative policies within the simulator, with bounded search budget and reproducible seeds. Treat simulation results as hypotheses and never conflate model output with real-client measurements. The module does not send keys, mouse actions, ability commands, or autonomous rotation execution to the external application. Any future integration proposal is separate and subject to P09 authorization and explicit scope review.

## Integration with persistent class learning

P35 consumes qualified P31 trial results as reusable class-level evidence, scoped by level, specialization, available abilities/ranks, equipment, scenario and build. Preserve source trial IDs, measured vs simulated status, uncertainty and approval/version history. Compare compatible level-specific plans for future characters using independently observed trials; do not transfer unavailable abilities or assume an optimum. See [Learning Curve](LEARNING_CURVE.md).

## 5. Desktop UI

- Trial setup: scenario, duration, warm-up, target count, baseline/candidate label, recorded conditions, calibration and source-health indicators.
- Live trial: elapsed and remaining seconds, confirmed total damage, elapsed DPS and rolling chart, observed ability sequence, status and coverage. No live next-action automation.
- Review: chronological ability timeline (cast, completion, damage, periodic effects, unknown gaps), damage by ability, cooldown and effect coverage, personal/companion scope, opener/sustained segments, validity reasons.
- Comparison: baseline and candidates, run-by-run results, mean/median/variance, absolute and percentage differences, comparable-condition flags, historical records and manual test notes.
- Research export: versioned derived trial data, metric definition, source quality, exclusions and reproducibility metadata. Persistence opt-in. Synthetic demo data labeled throughout.

## 6. Implementation ownership and tests

C++ owns calibrated capture and frame timestamps; Rust owns typed recognition, deduplication, event reconstruction, pure window aggregators and simulator interfaces; C# owns experiment setup, trial lifecycle, statistics/presentation (using shared validated metric semantics), comparisons, history, notifications and export. Reuse P17/P27 and P19 instead of duplicating pipelines.

Implement pure fixture tests first, then replay integration, then live observation and UI. Golden test: 18,000 confirmed damage over a 60-second fixed measurement window yields 300 DPS; if 6,000 is a periodic subset already included in the total, it is not added again. Candidate results of 310, 320, 330 DPS have mean 320, median 320 and sample SD 10; versus a matched positive 300-DPS baseline this is +20 DPS (+6.67%), not proof of optimality. Add zero/unknown, duplicate ticks, cross-window effects, interrupted cast, counter reset, other actor, missing timestamps, target mismatch, source discrepancy, aborted trial and mixed-condition rejection tests. Verify UI using labeled synthetic data, compare actual authorized recordings with independent ground truth, and document unverified panels. Release gate P31 must pass before P10.

## Live-first validation

Target-dummy training is an actual player-performed, running-game experiment. Establish visible damage/ability evidence and calibrated continuous acquisition before building additional simulation features. Show measured in-trial metrics and appropriately qualified real-time guidance, then compare repeated matched trials retrospectively. No automatic gameplay input or execution is part of MaxDPS. If the necessary live evidence is unavailable, mark that measurement unsupported; simulated damage is not a substitute.
