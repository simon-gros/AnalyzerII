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

#[cfg(test)]
mod tests {
    use super::*;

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
            assert_eq!(
                time_to_level_seconds(current, required, Some(3600.0)),
                None
            );
        }
        assert_eq!(
            time_to_level_seconds(Some(0), Some(u64::MAX), Some(f64::MIN_POSITIVE)),
            None
        );
    }
}
