#![forbid(unsafe_code)]

pub mod award;
pub mod cooldown;
pub mod events;
pub mod fishing;
pub mod frame;
pub mod health;
pub mod ledger;
pub mod ocr;
pub mod pixels;
pub mod profile;
pub mod progression;
pub mod session;
pub mod threat;

/// Parse a finite numeric observation; absent or invalid input is unknown.
pub fn parse_measurement(input: &str) -> Option<f64> {
    input.parse::<f64>().ok().filter(|v| v.is_finite())
}

#[cfg(test)]
mod tests {
    use super::*;

    const CONTRACT: &str = include_str!(concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../tests/fixtures/measurement_contract.tsv"
    ));

    #[test]
    fn distinguishes_zero_from_unknown() {
        assert_eq!(parse_measurement("0"), Some(0.0));
        assert_eq!(parse_measurement("12.5"), Some(12.5));
        for invalid in ["", "12x", "NaN", "inf"] {
            assert_eq!(parse_measurement(invalid), None);
        }
    }

    #[test]
    fn matches_shared_contract() {
        let mut cases = 0;
        let mut failures = Vec::new();
        for line in CONTRACT.lines() {
            if line.starts_with('#') {
                continue;
            }
            let Some((input, expected)) = line.split_once('\t') else {
                continue;
            };
            let actual = parse_measurement(input);
            let ok = if expected == "unknown" {
                actual.is_none()
            } else {
                let want: f64 = expected.parse().expect("expected literal must parse");
                actual.map(f64::to_bits) == Some(want.to_bits())
            };
            cases += 1;
            if !ok {
                failures.push(format!("'{input}': expected {expected}, got {actual:?}"));
            }
        }
        assert!(cases > 0, "contract fixture contained no cases");
        assert!(
            failures.is_empty(),
            "contract mismatches:\n{}",
            failures.join("\n")
        );
    }
}
