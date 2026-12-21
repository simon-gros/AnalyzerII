//! P17.01/P17.06 canonical observed-event ledger reconciliation (pure).
//!
//! The managed session owns the bounded entry list; this module only reconciles it.
//! Identity is (source, sequence, signal, kind): source scopes one watch or producer,
//! sequence is the confirming frame or producer sequence. A repeated identity is a
//! duplicate and never adds again (first wins). Identical amounts with different
//! identities are distinct events, so multiplicity is preserved. Gaps record missing
//! coverage without changing totals; a baseline (rollover, counter reset) restarts the
//! since-baseline total only.

use std::collections::{HashMap, HashSet};

/// A measured positive gain in the signal's unit.
pub const LEDGER_GAIN: u32 = 1;
/// Coverage was lost after this sequence. Amount must be zero.
pub const LEDGER_GAP: u32 = 2;
/// The cumulative source restarted (level rollover, reset). Amount must be zero.
pub const LEDGER_BASELINE: u32 = 3;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(C)]
pub struct LedgerEntry {
    pub source: u64,
    pub sequence: u64,
    pub capture_ns: u64,
    pub amount: i64,
    pub signal: u32,
    pub kind: u32,
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct LedgerSummary {
    /// Accepted gains.
    pub events: u64,
    pub duplicates: u64,
    /// Malformed, out-of-order or unknown-kind entries; never counted in totals.
    pub rejected: u64,
    pub gaps: u64,
    pub baselines: u64,
    /// Sum of accepted gains (saturating).
    pub total: i64,
    /// Sum of accepted gains after the last accepted baseline (saturating).
    pub since_baseline: i64,
}

/// Reconcile entries for one signal. `source == 0` aggregates every source; then a
/// baseline from any source restarts `since_baseline`. Entry order is append order;
/// within a source, sequences must not decrease.
pub fn reconcile(entries: &[LedgerEntry], signal: u32, source: u64) -> LedgerSummary {
    let mut out = LedgerSummary::default();
    let mut seen = HashSet::new();
    let mut last: HashMap<u64, u64> = HashMap::new();
    for e in entries
        .iter()
        .filter(|e| e.signal == signal && (source == 0 || e.source == source))
    {
        let valid = e.source != 0
            && e.sequence != 0
            && e.capture_ns != 0
            && match e.kind {
                LEDGER_GAIN => e.amount > 0,
                LEDGER_GAP | LEDGER_BASELINE => e.amount == 0,
                _ => false,
            };
        if !valid || last.get(&e.source).is_some_and(|&s| e.sequence < s) {
            out.rejected += 1;
            continue;
        }
        if !seen.insert((e.source, e.sequence, e.kind)) {
            out.duplicates += 1;
            continue;
        }
        last.insert(e.source, e.sequence);
        match e.kind {
            LEDGER_GAIN => {
                out.events += 1;
                out.total = out.total.saturating_add(e.amount);
                out.since_baseline = out.since_baseline.saturating_add(e.amount);
            }
            LEDGER_GAP => out.gaps += 1,
            _ => {
                out.baselines += 1;
                out.since_baseline = 0;
            }
        }
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    fn at(source: u64, sequence: u64, kind: u32, amount: i64) -> LedgerEntry {
        LedgerEntry {
            source,
            sequence,
            capture_ns: sequence * 1000,
            amount,
            signal: 1,
            kind,
        }
    }

    #[test]
    fn preserves_multiplicity_and_drops_repeated_identity() {
        // Two identical +92 bp rises from different frames are two events.
        let e = [
            at(1, 10, LEDGER_GAIN, 92),
            at(1, 20, LEDGER_GAIN, 92),
            at(1, 20, LEDGER_GAIN, 92),
            at(1, 20, LEDGER_GAIN, 500),
        ];
        let s = reconcile(&e, 1, 1);
        assert_eq!((s.events, s.duplicates, s.total), (2, 2, 184));
        assert_eq!(s.since_baseline, 184);
    }

    #[test]
    fn gaps_keep_totals_and_baselines_restart_only_the_running_total() {
        let e = [
            at(1, 1, LEDGER_GAIN, 100),
            at(1, 5, LEDGER_GAP, 0),
            at(1, 5, LEDGER_GAP, 0),
            at(1, 9, LEDGER_GAIN, 50),
            at(1, 12, LEDGER_BASELINE, 0),
            at(1, 12, LEDGER_GAIN, 30),
        ];
        let s = reconcile(&e, 1, 1);
        assert_eq!(
            s,
            LedgerSummary {
                events: 3,
                duplicates: 1,
                rejected: 0,
                gaps: 1,
                baselines: 1,
                total: 180,
                since_baseline: 30,
            }
        );
    }

    #[test]
    fn rejects_malformed_and_out_of_order_entries() {
        let mut no_time = at(1, 7, LEDGER_GAIN, 5);
        no_time.capture_ns = 0;
        let e = [
            at(1, 10, LEDGER_GAIN, 10),
            at(1, 9, LEDGER_GAIN, 10),
            at(0, 11, LEDGER_GAIN, 10),
            at(1, 0, LEDGER_GAIN, 10),
            no_time,
            at(1, 12, LEDGER_GAIN, 0),
            at(1, 13, LEDGER_GAIN, -4),
            at(1, 14, LEDGER_GAP, 3),
            at(1, 15, 99, 0),
            at(1, 16, LEDGER_GAIN, 1),
        ];
        // A source-0 entry is outside source 1's scope; the aggregate view rejects it.
        let s = reconcile(&e, 1, 1);
        assert_eq!((s.events, s.rejected, s.total), (2, 7, 11));
        let all = reconcile(&e, 1, 0);
        assert_eq!((all.events, all.rejected, all.total), (2, 8, 11));
    }

    #[test]
    fn scopes_by_signal_and_source() {
        let mut other = at(1, 3, LEDGER_GAIN, 1000);
        other.signal = 2;
        let e = [
            at(1, 5, LEDGER_GAIN, 40),
            other,
            // Watch 2 restarts frame numbering: same sequence, distinct identity.
            at(2, 5, LEDGER_GAIN, 60),
            at(2, 6, LEDGER_BASELINE, 0),
            at(1, 8, LEDGER_GAIN, 7),
        ];
        assert_eq!(reconcile(&e, 1, 1).total, 47);
        assert_eq!(reconcile(&e, 1, 1).since_baseline, 47);
        let all = reconcile(&e, 1, 0);
        assert_eq!((all.events, all.total, all.since_baseline), (3, 107, 7));
        assert_eq!(reconcile(&e, 2, 0).total, 1000);
        assert_eq!(reconcile(&[], 1, 0), LedgerSummary::default());
    }

    #[test]
    fn totals_saturate() {
        let e = [at(1, 1, LEDGER_GAIN, i64::MAX), at(1, 2, LEDGER_GAIN, 5)];
        assert_eq!(reconcile(&e, 1, 1).total, i64::MAX);
    }
}
