//! Pure P16 next-level estimate. Input qualification belongs to the observation/rate pipeline.

/// Estimate seconds until the next level at the supplied EXP/hour pace.
///
/// Call only with fresh, qualified, same-scope current-level progress and rate.
/// Missing inputs, a zero/nonfinite/negative rate, a zero threshold or a full/invalid
/// bar awaiting a new-level snapshot return None. Max-level state is handled upstream.
/// This does not advance a clock or assume a level table.
pub fn time_to_level_seconds(
    current_xp: Option<u64>,
    required_xp: Option<u64>,
    xp_per_hour: Option<f64>,
) -> Option<f64> {
    let current = current_xp?;
    let required = required_xp?;
    let rate = xp_per_hour?;
    if current >= required || !rate.is_finite() || rate <= 0.0 {
        return None;
    }
    let seconds = (required - current) as f64 / rate * 3600.0;
    (seconds.is_finite() && seconds > 0.0).then_some(seconds)
}

/// Bar movement per active hour and the matching next-level estimate, both in basis
/// points of the current level (0..=10000). Not absolute XP: levels differ in size.
///
/// The caller sums confirmed rises and the time covered by continuous fresh evidence
/// since the last baseline (watch start, gap, mode switch or a drop such as level rollover).
/// Before `warmup_ns` of active time there is no rate. A zero rate has no estimate.
pub fn bar_pace(
    gained_bp: u32,
    active_ns: u64,
    current_bp: u32,
    warmup_ns: u64,
) -> (Option<f64>, Option<f64>) {
    if active_ns == 0 || active_ns < warmup_ns || gained_bp > 10000 {
        return (None, None);
    }
    let rate = gained_bp as f64 * 3_600_000_000_000.0 / active_ns as f64;
    if !rate.is_finite() {
        return (None, None);
    }
    let eta = (1..=10000)
        .contains(&current_bp)
        .then(|| time_to_level_seconds(Some(current_bp.into()), Some(10000), Some(rate)))
        .flatten();
    (Some(rate), eta)
}

/// Time covered by consecutive fresh samples, [start_ns, end_ns). Layout matches analyzer_covered_span.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct CoveredSpan {
    pub start_ns: u64,
    pub end_ns: u64,
}

/// One credited gain at its confirming capture time. Layout matches analyzer_timed_gain.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct TimedGain {
    pub at_ns: u64,
    pub amount: u64,
}

/// P16.03 rolling rate. Both rates share one numerator: gains inside the window.
/// active_per_hour divides by covered time; elapsed_per_hour by wall time since the
/// window start, gaps included. Units are the caller's (basis points of a level here).
#[derive(Clone, Copy, Debug, Default, PartialEq)]
#[repr(C)]
pub struct RollingRate {
    pub active_per_hour: f64,
    pub elapsed_per_hour: f64,
    pub gained: u64,
    pub covered_ns: u64,
    pub elapsed_ns: u64,
}

/// Rate over (max(now - window, since), now]. `since` is the scope start: watch start or
/// the last confirmed baseline, so a window never mixes levels.
///
/// None (unavailable, never zero) when covered time in the window is below `warmup_ns` or
/// zero, or when inputs are inconsistent: window zero, since after now, spans unordered,
/// overlapping, empty or ending after now, gains unordered or after now. Gains at or before
/// the window start are outside it. A zero gain with enough coverage is a measured zero.
pub fn rolling_rate(
    spans: &[CoveredSpan],
    gains: &[TimedGain],
    now_ns: u64,
    window_ns: u64,
    warmup_ns: u64,
    since_ns: u64,
) -> Option<RollingRate> {
    if window_ns == 0 || since_ns > now_ns {
        return None;
    }
    let start = now_ns.saturating_sub(window_ns).max(since_ns);
    let mut covered = 0u64;
    let mut previous_end = 0u64;
    for span in spans {
        if span.start_ns >= span.end_ns || span.end_ns > now_ns || span.start_ns < previous_end {
            return None;
        }
        previous_end = span.end_ns;
        let from = span.start_ns.max(start);
        if span.end_ns > from {
            covered += span.end_ns - from;
        }
    }
    let mut gained = 0u64;
    let mut previous_at = 0u64;
    for gain in gains {
        if gain.at_ns > now_ns || gain.at_ns < previous_at {
            return None;
        }
        previous_at = gain.at_ns;
        if gain.at_ns > start {
            gained = gained.saturating_add(gain.amount);
        }
    }
    let elapsed = now_ns - start;
    if covered == 0 || covered < warmup_ns {
        return None;
    }
    let per_hour = |ns: u64| gained as f64 * 3_600_000_000_000.0 / ns as f64;
    let (active, wall) = (per_hour(covered), per_hour(elapsed));
    (active.is_finite() && wall.is_finite()).then_some(RollingRate {
        active_per_hour: active,
        elapsed_per_hour: wall,
        gained,
        covered_ns: covered,
        elapsed_ns: elapsed,
    })
}

/// One published XP position. The caller scopes a window to one watch and
/// clears it on unknown evidence, expiry or dropped analysis.
#[derive(Clone, Copy, Debug)]
#[repr(C)]
pub struct XpPosition {
    pub frame: u64,
    pub capture_ns: u64,
    pub bp: u32,
    pub mode: u32,
}

/// The trailing edge of A,A,B,B fires once, even during a long B plateau.
/// WGC can skip source IDs between polls; only observed samples must be ordered.
pub fn confirms_bar_rise(points: &[XpPosition; 4], lifetime_ns: u64) -> bool {
    let [a, b, c, d] = points;
    matches!(a.mode, 1 | 2)
        && points.iter().all(|p| {
            p.frame != 0 && p.capture_ns != 0 && (1..=10000).contains(&p.bp) && p.mode == a.mode
        })
        && points.windows(2).all(|pair| {
            let (prev, next) = (pair[0], pair[1]);
            prev.frame < next.frame
                && prev.capture_ns < next.capture_ns
                && next.capture_ns - prev.capture_ns < lifetime_ns
        })
        && a.bp == b.bp
        && b.bp < c.bp
        && c.bp == d.bp
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn requires_two_stable_plateaus_in_one_continuous_mode() {
        let mut points = [0, 1, 2, 3].map(|i| XpPosition {
            frame: 1 + i * 3,
            capture_ns: 10 + i * 5,
            bp: if i < 2 { 916 } else { 1008 },
            mode: 2,
        });
        assert!(confirms_bar_rise(&points, 6));
        assert!(!confirms_bar_rise(&points, 5));
        for p in &mut points {
            p.mode = 1;
        }
        assert!(confirms_bar_rise(&points, 6));
        for i in 0..4 {
            let mut bad = points;
            bad[i].mode = 2;
            assert!(!confirms_bar_rise(&bad, 6));
            bad = points;
            bad[i].bp += 1;
            assert!(!confirms_bar_rise(&bad, 6));
            bad = points;
            bad[i].frame = if i == 0 { 0 } else { points[i - 1].frame };
            assert!(!confirms_bar_rise(&bad, 6));
            bad = points;
            bad[i].capture_ns = if i == 0 { 0 } else { points[i - 1].capture_ns };
            assert!(!confirms_bar_rise(&bad, 6));
        }
        for (x, y) in [(10000, 1), (400, 400), (0, 600), (1, 10001)] {
            let mut bad = points;
            for (p, bp) in bad.iter_mut().zip([x, x, y, y]) {
                p.bp = bp;
            }
            assert!(!confirms_bar_rise(&bad, 6));
        }
        for p in &mut points {
            p.mode = 0;
        }
        assert!(!confirms_bar_rise(&points, 6));
    }

    #[test]
    fn bar_pace_uses_active_time_and_waits_for_warmup() {
        const S: u64 = 1_000_000_000;
        // 5% of the level in 30 active minutes: 10%/h, 4,000 bp left -> 4 h.
        assert_eq!(
            bar_pace(500, 1800 * S, 6000, 10 * S),
            (Some(1000.0), Some(14400.0))
        );
        assert_eq!(bar_pace(500, 9 * S, 6000, 10 * S), (None, None));
        assert_eq!(bar_pace(500, 0, 6000, 0), (None, None));
        // No movement yet: a measured zero pace, never an estimate.
        assert_eq!(bar_pace(0, 600 * S, 6000, 10 * S), (Some(0.0), None));
        // Full, missing or impossible positions keep the rate but drop the estimate.
        for current in [0, 10000, 10001] {
            assert_eq!(bar_pace(100, 3600 * S, current, 0), (Some(100.0), None));
        }
        assert_eq!(bar_pace(10001, 3600 * S, 5000, 0), (None, None));
    }

    #[test]
    fn rolling_rate_uses_the_window_and_both_denominators() {
        const S: u64 = 1_000_000_000;
        let span = |a: u64, b: u64| CoveredSpan {
            start_ns: a * S,
            end_ns: b * S,
        };
        let gain = |t: u64, amount: u64| TimedGain {
            at_ns: t * S,
            amount,
        };
        // 100..160 s, a 20 s gap at 120..140: 40 s covered of a 60 s window.
        let spans = [span(90, 120), span(140, 160)];
        // 95 s and 100 s are at or before the window start; 130 s falls in the gap but is still a gain.
        let gains = [gain(95, 999), gain(100, 50), gain(130, 7), gain(160, 50)];
        let r = rolling_rate(&spans, &gains, 160 * S, 60 * S, 10 * S, 0).unwrap();
        assert_eq!((r.gained, r.covered_ns, r.elapsed_ns), (57, 40 * S, 60 * S));
        assert_eq!(r.active_per_hour, 57.0 * 90.0);
        assert_eq!(r.elapsed_per_hour, 57.0 * 60.0);
        // A gain exactly at the window start is outside; one at now is inside.
        let edge =
            rolling_rate(&spans, &[gain(100, 5), gain(160, 1)], 160 * S, 60 * S, 0, 0).unwrap();
        assert_eq!(edge.gained, 1);
        // since clamps the window: after a baseline at 140 s only 20 s count.
        let scoped = rolling_rate(&spans, &gains, 160 * S, 60 * S, 10 * S, 140 * S).unwrap();
        assert_eq!(
            (scoped.gained, scoped.covered_ns, scoped.elapsed_ns),
            (50, 20 * S, 20 * S)
        );
        // Warm-up is covered time, not elapsed time.
        assert_eq!(
            rolling_rate(&spans, &gains, 160 * S, 60 * S, 41 * S, 0),
            None
        );
        assert!(rolling_rate(&spans, &gains, 160 * S, 60 * S, 40 * S, 0).is_some());
        // Coverage that ended long ago is not a rate.
        assert_eq!(
            rolling_rate(&spans, &gains, 400 * S, 60 * S, 10 * S, 0),
            None
        );
        // Enough coverage and no gains: a measured zero.
        let zero = rolling_rate(&spans, &[], 160 * S, 60 * S, 10 * S, 0).unwrap();
        assert_eq!((zero.active_per_hour, zero.elapsed_per_hour), (0.0, 0.0));
    }

    #[test]
    fn rolling_rate_rejects_inconsistent_input() {
        let ok = [CoveredSpan {
            start_ns: 10,
            end_ns: 20,
        }];
        let g = [TimedGain {
            at_ns: 15,
            amount: 1,
        }];
        assert!(rolling_rate(&ok, &g, 20, 100, 0, 0).is_some());
        assert_eq!(rolling_rate(&ok, &g, 20, 0, 0, 0), None);
        assert_eq!(rolling_rate(&ok, &g, 20, 100, 0, 21), None);
        assert_eq!(rolling_rate(&[], &[], 20, 100, 0, 0), None);
        for bad in [
            [
                CoveredSpan {
                    start_ns: 10,
                    end_ns: 10,
                },
                CoveredSpan {
                    start_ns: 12,
                    end_ns: 14,
                },
            ],
            [
                CoveredSpan {
                    start_ns: 10,
                    end_ns: 15,
                },
                CoveredSpan {
                    start_ns: 14,
                    end_ns: 18,
                },
            ],
            [
                CoveredSpan {
                    start_ns: 10,
                    end_ns: 15,
                },
                CoveredSpan {
                    start_ns: 16,
                    end_ns: 21,
                },
            ],
        ] {
            assert_eq!(rolling_rate(&bad, &[], 20, 100, 0, 0), None);
        }
        let late = [TimedGain {
            at_ns: 21,
            amount: 1,
        }];
        assert_eq!(rolling_rate(&ok, &late, 20, 100, 0, 0), None);
        let unordered = [
            TimedGain {
                at_ns: 18,
                amount: 1,
            },
            TimedGain {
                at_ns: 12,
                amount: 1,
            },
        ];
        assert_eq!(rolling_rate(&ok, &unordered, 20, 100, 0, 0), None);
        let huge = [
            TimedGain {
                at_ns: 12,
                amount: u64::MAX,
            },
            TimedGain {
                at_ns: 13,
                amount: 5,
            },
        ];
        assert_eq!(
            rolling_rate(&ok, &huge, 20, 100, 0, 0).unwrap().gained,
            u64::MAX
        );
    }

    #[test]
    fn uses_remaining_xp_and_current_rate() {
        assert_eq!(
            time_to_level_seconds(Some(1200), Some(3000), Some(3600.0)),
            Some(1800.0)
        );
        assert_eq!(
            time_to_level_seconds(Some(1200), Some(3000), Some(7200.0)),
            Some(900.0)
        );
        assert_eq!(
            time_to_level_seconds(Some(0), Some(100), Some(400.0)),
            Some(900.0)
        );
        assert_eq!(
            time_to_level_seconds(Some(99), Some(100), Some(7200.0)),
            Some(0.5)
        );
    }

    #[test]
    fn rejects_missing_or_invalid_inputs() {
        for rate in [
            None,
            Some(0.0),
            Some(-1.0),
            Some(f64::NAN),
            Some(f64::INFINITY),
        ] {
            assert_eq!(time_to_level_seconds(Some(1), Some(100), rate), None);
        }
        for (current, required) in [
            (None, Some(100)),
            (Some(1), None),
            (Some(0), Some(0)),
            (Some(100), Some(100)),
            (Some(101), Some(100)),
        ] {
            assert_eq!(time_to_level_seconds(current, required, Some(3600.0)), None);
        }
        assert_eq!(
            time_to_level_seconds(Some(0), Some(u64::MAX), Some(f64::MIN_POSITIVE)),
            None
        );
    }
}
