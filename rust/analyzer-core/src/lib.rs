#![forbid(unsafe_code)]

/// Parse a finite numeric observation; absent or invalid input is unknown.
pub fn parse_measurement(input: &str) -> Option<f64> {
    input.parse::<f64>().ok().filter(|v| v.is_finite())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn distinguishes_zero_from_unknown() {
        assert_eq!(parse_measurement("0"), Some(0.0));
        assert_eq!(parse_measurement("12.5"), Some(12.5));
        for invalid in ["", "12x", "NaN", "inf"] {
            assert_eq!(parse_measurement(invalid), None);
        }
    }
}
