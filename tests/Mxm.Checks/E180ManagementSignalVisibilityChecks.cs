// E14/E180 remediation check: the entry-admission filters of NativeExecutiveAuthority (capital partition and
// already-open pair) must not hide valid causal information from the management of EXISTING positions.
// Entry authority (ExecutableSignals) and the canonical decision digest must remain unchanged.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

public static class E180ManagementSignalVisibilityChecks
{
    private const long HourMs = 3_600_000L;

    public static void Run(Action<bool, string> check)
    {
        var cfg = new CausalMacroMicroConfig { Arm = MacroMicroArm.Arm1MacroDir, MinEffectiveObsForLive = 5d, PriorLambda0 = 10d, LcbZ = 0.25d, CostHurdleMultiplierK = 1.25d };
        var history = BuildHistory(720);
        var syms = new[] { "BTCUSD", "SpotCrude", "SpotBrent", "EURUSD" };
        // A: WCL 13 EUR, margin 40 EUR at equity 300 -> WCL cap 4.5% = 13.50 -> executable (E180 numbers).
        // B: identical economics at equity 280 -> WCL cap 12.60 < 13 -> NOT executable (threshold 288.89 EUR).
        var econ = syms.ToDictionary(s => s, s => new ExecutiveInstrumentEconomics(s, 40m, 13m), StringComparer.Ordinal);
        var a = new NativeExecutiveAuthority(null, new UniversePartitionConfig(), cfg);
        var b = new NativeExecutiveAuthority(null, new UniversePartitionConfig(), cfg);
        var c = new NativeExecutiveAuthority(null, new UniversePartitionConfig(), cfg);
        int informational = 0, aExec = 0, bExec = 0, cExec = 0, hiddenBefore = 0, mismatch = 0, digestsDiffer = 0, entryLeak = 0;
        foreach (var (t, bars) in history)
        {
            var sa = a.Decide(new ExecutiveSnapshot(t, bars, 300m, econ));
            var sb = b.Decide(new ExecutiveSnapshot(t, bars, 280m, econ));
            // C: every (symbol, horizon) that A emits is already open -> ALREADY_OPEN rejects for entries.
            var opens = sa.ManagementSignals.Select(x => (x.Symbol, x.HorizonHours)).Distinct().ToList();
            var sc = c.Decide(new ExecutiveSnapshot(t, bars, 300m, econ, opens));
            informational += sa.ManagementSignals.Count;
            aExec += sa.ExecutableSignals.Count; bExec += sb.ExecutableSignals.Count; cExec += sc.ExecutableSignals.Count;
            // What the evaluator manager saw before the fix (ExecutableSignals) vs. the information available.
            hiddenBefore += sb.ManagementSignals.Count - sb.ExecutableSignals.Count;
            string Key(CausalRlsSignalCandidate x) => x.Symbol + "|" + x.HorizonHours + "|" + x.Direction + "|" + x.EdgeLcbBps.ToString("R") + "|" + x.ScoreLowerBound.ToString("R");
            if (!sa.ManagementSignals.Select(Key).SequenceEqual(sb.ManagementSignals.Select(Key)) ||
                !sa.ManagementSignals.Select(Key).SequenceEqual(sc.ManagementSignals.Select(Key))) mismatch++;
            if (sb.ExecutableSignals.Any(x => !sb.Partition.IsExecutable(x.Symbol)) ||
                sc.ExecutableSignals.Any(x => opens.Contains((x.Symbol, x.HorizonHours)))) entryLeak++;
            if (sa.ManagementSignals.Count != sa.Decisions.Count) digestsDiffer++;
        }
        Console.WriteLine($"E180_PROBE informational={informational} execA(300EUR)={aExec} execB(280EUR)={bExec} execC(allOpen)={cExec} hiddenFromManagerBeforeFix(B)={hiddenBefore}");
        check(informational > 0, "E180_PROBE_EMITS_CAUSAL_CANDIDATES");
        check(aExec > 0 && bExec == 0 && cExec == 0, "E180_ENTRY_FILTERS_UNCHANGED_WCL_THRESHOLD_AND_ALREADY_OPEN_STILL_REJECT");
        check(hiddenBefore == informational && hiddenBefore > 0, "E180_DEFECT_REPRODUCED_EXECUTABLE_ONLY_STREAM_HIDES_ALL_SIGNALS_BELOW_288_89_EUR");
        check(mismatch == 0, "E180_MANAGEMENT_SIGNALS_INDEPENDENT_OF_CAPITAL_FILTER_AND_OPEN_PAIRS");
        check(entryLeak == 0, "E180_NO_ENTRY_AUTHORITY_LEAK_FROM_MANAGEMENT_SIGNALS");
        check(digestsDiffer == 0, "E180_MANAGEMENT_SIGNALS_ONE_TO_ONE_WITH_CANONICAL_DECISIONS");
    }

    private static List<(long, IReadOnlyList<CausalRlsH1Bar>)> BuildHistory(int hours)
    {
        var h = new List<(long, IReadOnlyList<CausalRlsH1Bar>)>(hours);
        double btc = 60_000d, crude = 75d, brent = 80d, eur = 1.10d; ulong rng = 0x9E3779B97F4A7C15UL;
        double U() { rng = rng * 6364136223846793005UL + 1442695040888963407UL; return ((rng >> 11) / (double)(1UL << 53)) - 0.5d; }
        for (var i = 0; i < hours; i++)
        {
            var t = (i + 1) * HourMs; var hi = ((i / 96) % 2) == 1; var md = hi ? -1d : 1d; var sc = hi ? 5d : 1d;
            var pb = btc; var pc = crude; var pr = brent; var pe = eur;
            btc *= Math.Exp(((i % 2 == 0) ? 1d : -1d) * (hi ? 0.018d : 0.003d) + U() * 0.001d);
            var ne = U() * 0.002d * sc; var nf = U() * 0.0012d * sc;
            crude *= Math.Exp(md * 0.0022d + ne); brent *= Math.Exp(md * 0.0022d + ne * 0.95d); eur *= Math.Exp(-md * 0.0018d + nf);
            h.Add((t, new[] { Bar("BTCUSD", t, pb, btc, 6d), Bar("SpotCrude", t, pc, crude, 2d), Bar("SpotBrent", t, pr, brent, 2d), Bar("EURUSD", t, pe, eur, 2d) }));
        }
        return h;
    }

    private static CausalRlsH1Bar Bar(string s, long t, double o, double c, double cost)
    {
        var op = (decimal)Math.Round(o, 6); var cl = (decimal)Math.Round(c, 6);
        return new CausalRlsH1Bar(s, t - HourMs, t, op, Math.Max(op, cl) * 1.001m, Math.Min(op, cl) * 0.999m, cl, Math.Min(cost, 1.5d), cost, null, double.NaN);
    }
}
