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
