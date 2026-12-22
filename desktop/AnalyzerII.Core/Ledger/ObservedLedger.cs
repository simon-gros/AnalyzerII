using System.Runtime.InteropServices;
using AnalyzerII.Core.Profiles;

namespace AnalyzerII.Core.Ledger;

/// Signal IDs and units. Each signal keeps one unit; never sum across signals.
public static class LedgerSignal
{
    /// Basis points of the current level's XP bar (confirmed geometric rises). Not absolute XP.
    public const uint XpBarBasisPoints = 1;
    /// Exact XP read from floating award text (`XP: 60`), one gain per award. Observed, not inferred.
    public const uint XpAwardPoints = 2;
}

public enum LedgerKind : uint { Gain = 1, Gap = 2, Baseline = 3 }

/// One measured event. Identity is (Source, Sequence, Kind) within a signal; Sequence is the
/// confirming frame or producer sequence. Field order and size match analyzer_ledger_entry.
[StructLayout(LayoutKind.Sequential)]
public readonly record struct LedgerEntry(ulong Source, ulong Sequence, ulong CaptureNs, long Amount, uint Signal, LedgerKind Kind);

[StructLayout(LayoutKind.Sequential)]
public readonly record struct LedgerSummary(ulong Events, ulong Duplicates, ulong Rejected, ulong Gaps, ulong Baselines, long Total, long SinceBaseline);

/// P17.01 canonical observed-event ledger for one session. Append-only and bounded: when full it
/// refuses new entries and reports Overflowed, so totals are known to be incomplete rather than
/// silently wrong. Reconciliation (duplicates, multiplicity, order, gaps) is the pure Rust
/// analyzer_ledger_reconcile. Dispatcher-owned; not thread-safe.
public sealed class ObservedLedger(int capacity = ObservedLedger.DefaultCapacity)
{
    public const int DefaultCapacity = 65536;
    private LedgerEntry[] entries = new LedgerEntry[Math.Min(capacity, 256)];
    private ulong nextSource;
    // Append-only: a summary computed at a given Count stays exact until the next append.
    private readonly Dictionary<(uint Signal, ulong Source), (int Count, LedgerSummary Summary)> cache = [];

    public int Count { get; private set; }
    public bool Overflowed { get; private set; }

    /// A new producer scope (one watch). Sources start at 1; 0 means all sources.
    public ulong NewSource() => ++nextSource;

    public bool Append(LedgerEntry entry)
    {
        if (Count >= capacity) { Overflowed = true; return false; }
        if (Count == entries.Length) Array.Resize(ref entries, Math.Min(capacity, entries.Length * 2));
        entries[Count++] = entry;
        return true;
    }

    [DllImport("analyzer_ffi", EntryPoint = "analyzer_ledger_reconcile", ExactSpelling = true)]
    private static extern int Reconcile(uint version, [In] LedgerEntry[] entries, nuint len, uint signal, ulong source, out LedgerSummary summary);

    /// Source 0 aggregates every source. Reconciles only when entries were appended since the last
    /// read of this signal and source. Throws only on an ABI contract failure.
    public LedgerSummary Summary(uint signal, ulong source = 0)
    {
        if (cache.TryGetValue((signal, source), out var hit) && hit.Count == Count) return hit.Summary;
        var summary = Recompute(signal, source);
        cache[(signal, source)] = (Count, summary);
        return summary;
    }

    /// Full reconciliation without the cache (reference path for checks).
    public LedgerSummary Recompute(uint signal, ulong source = 0)
    {
        var status = Reconcile(ProfileResolver.AbiVersion, entries, (nuint)Count, signal, source, out var summary);
        return status == 0 ? summary : throw new InvalidOperationException($"analyzer_ledger_reconcile failed: {status}");
    }
}
