// MXM EXP-AB+C1 V4 (2026-12-25, DIRECTOR ask-ymo44q) — Core checks for Factor P (persistent-evidence cooldown probe on the
// XIX-A adapter and on the V3A class pool) and Factor G support (Track B stop geometry, upper clamp predicate). Synthetic only;
// nothing here is an economic qualification (Economic verdict: UNDEMONSTRATED). Scope DEV_WAVE2EVAL_ONLY.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

public static class ExpAbV4Checks
{
    private const long H = 3_600_000L;
    private const string Fam = "PISTAB_B2_VOLREGIME";

    public static void Run(Action<bool, string> check)
    {
        FactorPPerSymbolDiscriminating(check);
        FactorPClassPoolDiscriminating(check);
        FactorPCausalAndFailClosed(check);
        FactorGStopGeometry(check);
    }

    private static UnitEconomicsObservation O(string sym, double net, long closeMs) => new(sym, Fam, "H24", net, net + 2d, 2d, closeMs, true);

    // P-1: without the switch the cooldown expiry resets W to 0 (Val 12) and one more negative observation cannot re-demote
    //      (W 1 < MinObs 10); with the switch W / mean / stderr persist through the probe and the tuple re-demotes immediately.
    //      Evidence that turned non-negative is NOT re-demoted (the unchanged demote test decides, never the switch itself).
    private static void FactorPPerSymbolDiscriminating(Action<bool, string> check)
    {
        CausalUnitEconomicsAdapter Fed(bool persist)
        {
            var a = new CausalUnitEconomicsAdapter();
            if (persist) a.EnablePersistentEvidenceProbe();
            for (var i = 1; i <= 14; i++) a.ObserveEpisode(O("JPN225-F", -10d - (i % 3), i * H), i * H);
            return a;
        }
        var d = Fed(false);
        var p = Fed(true);
        var beforeD = d.EvaluateTuple("JPN225-F", Fam, "H24");
        var beforeP = p.EvaluateTuple("JPN225-F", Fam, "H24");
        var snapP = p.SnapshotTuples().Single();
        var probeD = d.EvaluateTuple("JPN225-F", Fam, "H24", 0d, 70 * H);
        var probeP = p.EvaluateTuple("JPN225-F", Fam, "H24", 0d, 70 * H);
        var wD = d.SnapshotTuples().Single().EffectiveObservations;
        var postP = p.SnapshotTuples().Single();
        d.ObserveEpisode(O("JPN225-F", -10d, 71 * H), 71 * H);
        p.ObserveEpisode(O("JPN225-F", -10d, 71 * H), 71 * H);
        var afterD = d.EvaluateTuple("JPN225-F", Fam, "H24", 0d, 72 * H);
        var afterP = p.EvaluateTuple("JPN225-F", Fam, "H24", 0d, 72 * H);
        var cntP = p.SnapshotTuples().Single();
        // positive evidence after the persistent probe: no re-demotion (upper >= 0)
        var q = Fed(true);
        q.EvaluateTuple("JPN225-F", Fam, "H24", 0d, 70 * H);
        q.ObserveEpisode(O("JPN225-F", 500d, 71 * H), 71 * H);
        var afterQ = q.EvaluateTuple("JPN225-F", Fam, "H24", 0d, 72 * H);
        check(beforeD.IsDemoted && beforeP.IsDemoted && !d.PersistEvidenceAfterCooldown && p.PersistEvidenceAfterCooldown &&
              probeD.Admitted && probeD.ReasonCode == "ADMIT_ADAPTER_COOLDOWN_PROBE" && probeD.EffectiveObservations == 0d && wD == 0d &&
              probeP.Admitted && probeP.ReasonCode == CausalUnitEconomicsAdapter.ReasonCooldownProbePersistent &&
              probeP.EffectiveObservations == snapP.EffectiveObservations && probeP.EwmaMeanNetBps == snapP.EwmaMeanNetBps &&
              probeP.StdErrBps == snapP.StdErrBps && postP.EffectiveObservations == snapP.EffectiveObservations && !postP.IsDemoted &&
              afterD.Admitted && !afterP.Admitted && afterP.ReasonCode == "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED" &&
              cntP.DemotionCount == 2 && cntP.CooldownExpiryCount == 1 && afterQ.Admitted &&
              p.Config == new CausalUnitEconomicsAdapterConfig() && d.Config == p.Config,
            $"EXPABC1V4_FACTOR_P_PER_SYMBOL_PROBE_WITHOUT_AMNESIA_DISCRIMINATING (W {snapP.EffectiveObservations:R}, default after {afterD.ReasonCode}, P after {afterP.ReasonCode})");
    }

    // P-2: the SAME discrimination on the V3A class x family x horizon pool (persistEvidenceAfterCooldown ctor switch)
    private static void FactorPClassPoolDiscriminating(Action<bool, string> check)
    {
        CausalClassPooledAdapterDemotion Fed(bool persist)
        {
            var pool = new CausalClassPooledAdapterDemotion(new CausalUnitEconomicsAdapterConfig(), persist);
            for (var i = 1; i <= 14; i++) pool.Observe("index_asia", O(i % 2 == 0 ? "JPN225-F" : "HK50", -9d, i * H), i * H);
            return pool;
        }
        var d = Fed(false);
        var p = Fed(true);
        var w0 = p.Peek("CLASS:index_asia", Fam, "H24").EffectiveObservations;
        var probeD = d.EvaluateClass("index_asia", Fam, "H24", 70 * H);
        var probeP = p.EvaluateClass("index_asia", Fam, "H24", 70 * H);
        d.Observe("index_asia", O("JPN225-F", -9d, 71 * H), 71 * H);
        p.Observe("index_asia", O("JPN225-F", -9d, 71 * H), 71 * H);
        var afterD = d.EvaluateClass("index_asia", Fam, "H24", 72 * H);
        var afterP = p.EvaluateClass("index_asia", Fam, "H24", 72 * H);
        var snap = p.SnapshotTuples().Single();
        check(!d.PersistEvidenceAfterCooldown && p.PersistEvidenceAfterCooldown && w0 >= 10d &&
              probeD.Admitted && probeD.EffectiveObservations == 0d && probeP.Admitted && probeP.EffectiveObservations == w0 &&
              probeP.ReasonCode == CausalUnitEconomicsAdapter.ReasonCooldownProbePersistent &&
              afterD.Admitted && !afterP.Admitted && afterP.ReasonCode == "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED" &&
              snap.Symbol == "CLASS:index_asia" && snap.DemotionCount == 2 && p.Config == new CausalUnitEconomicsAdapterConfig() &&
              new CausalClassPooledAdapterDemotion().PersistEvidenceAfterCooldown == false,
            $"EXPABC1V4_FACTOR_P_CLASS_POOL_PROBE_WITHOUT_AMNESIA_DISCRIMINATING (W {w0:R})");
    }

    // P-3: anti-lookahead unchanged with the switch (future observation ignored, no demotion before MinObs), read-only snapshot
    //      (no cooldown side effect), and the switch is fail-closed once a tuple was observed
    private static void FactorPCausalAndFailClosed(Action<bool, string> check)
    {
        var a = new CausalUnitEconomicsAdapter();
        a.EnablePersistentEvidenceProbe();
        for (var i = 1; i <= 11; i++) a.ObserveEpisode(O("US500", -10d, i * H), i * H);
        var fut = a.ObserveEpisode(O("US500", -10d, 99 * H), 11 * H);
        var at11 = a.EvaluateTuple("US500", Fam, "H24", 0d, 11 * H);
        a.ObserveEpisode(O("US500", -10d, 12 * H), 12 * H);
        var s1 = a.SnapshotTuples().Single();
        var s2 = a.SnapshotTuples().Single();
        var peek = a.EvaluateTuple("US500", Fam, "H24"); // no decision time -> never expires the cooldown
        var stillDemoted = a.SnapshotTuples().Single().IsDemoted;
        var late = false;
        try { a.EnablePersistentEvidenceProbe(); } catch (InvalidOperationException) { late = true; }
        check(!fut && a.IgnoredFutureObservations == 1 && at11.Admitted && s1.IsDemoted && s1.Equals(s2) && peek.IsDemoted && stillDemoted &&
              s1.ZOkBelowMinObsCount > 0 && late,
            $"EXPABC1V4_FACTOR_P_CAUSAL_NO_LOOKAHEAD_READ_ONLY_SNAPSHOT_FAIL_CLOSED (zOkBelowMinObs {s1.ZOkBelowMinObsCount})");
    }

    // G: the engine exports the requested stop (1.35 * sigma1h * sqrt(H)) with the SAME expression as the clamp; UpperClamped is
    //    true exactly when the clamp binds at 2.5% (high-vol compression breakout) and false below it (low-vol breakout, where the
    //    applied stop equals the requested one); Signals are not filtered by the engine (decision-neutral support).
    private static void FactorGStopGeometry(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        CausalPistaBSignalSet Last(double quietStep)
        {
            var e = new CausalPistaBSignalEngine();
            CausalPistaBSignalSet? last = null;
            foreach (var b in Path("EURUSD", t0, 270, 29, 0.05d, quietStep, 0.08d)) last = e.OnTimestampClosed(b.CloseTimeUtcMs, new[] { b }, _ => "fx");
            return last!;
        }
        var hi = Last(0.006d);
        var lo = Last(0.0004d);
        var cfg = CausalPistaBConfig.Preregistered;
        bool Consistent(CausalPistaBSignalSet s) => s.StopGeometry is { } g && g.Count == s.Signals.Count &&
            g.Zip(s.Signals).All(z => z.First.Symbol == z.Second.Symbol && z.First.FamilyId == z.Second.FamilyId && z.First.HorizonHours == z.Second.HorizonHours &&
                                      z.First.Direction == z.Second.Direction && z.First.AppliedStopFraction == z.Second.StopDistanceFraction &&
                                      z.First.UpperClamped == (z.First.RequestedStopFraction > cfg.MaxStopFraction) &&
                                      Math.Abs(z.First.RequestedStopFraction - cfg.StopSigmaMultiple * z.Second.SigmaHorizon) <= 1e-12d);
        var gh = hi.StopGeometry!.FirstOrDefault(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB2);
        var gl = lo.StopGeometry!.FirstOrDefault(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB2);
        check(hi.B2Emitted == 1 && lo.B2Emitted == 1 && Consistent(hi) && Consistent(lo) &&
              gh.UpperClamped && gh.RequestedStopFraction > 0.025d && gh.AppliedStopFraction == 0.025d &&
              !gl.UpperClamped && gl.RequestedStopFraction <= 0.025d && gl.AppliedStopFraction == Math.Max(0.0025d, gl.RequestedStopFraction) &&
              CausalPistaBSignalEngine.IsUpperClamped(cfg, 0.0250001d) && !CausalPistaBSignalEngine.IsUpperClamped(cfg, 0.025d) &&
              CausalPistaBSignalEngine.IsUpperClamped(cfg, double.NaN) && CausalPistaBSignalEngine.IsUpperClamped(cfg, double.PositiveInfinity),
            $"EXPABC1V4_FACTOR_G_STOP_GEOMETRY_UPPER_CLAMP_PREDICATE_EXACT (hi requested {gh.RequestedStopFraction:R}, lo requested {gl.RequestedStopFraction:R})");
    }

    private static CausalRlsH1Bar Bar(string sym, long close, decimal c, decimal hi, decimal lo) => new(sym, close - H, close, c, hi, lo, c, 0d, 0d);

    private static List<CausalRlsH1Bar> Path(string sym, long t0, int vol, int quiet, double volStep, double quietStep, double jump)
    {
        var list = new List<CausalRlsH1Bar>();
        var px = 100m;
        var i = 0;
        for (; i < vol; i++) { px *= 1m + (decimal)(i % 2 == 0 ? volStep : -volStep); list.Add(Bar(sym, t0 + (i + 1) * H, Math.Round(px, 6), Math.Round(px + 0.01m, 6), Math.Round(px - 0.01m, 6))); }
        for (var j = 0; j < quiet; j++, i++) { px *= 1m + (decimal)(j % 2 == 0 ? quietStep : -quietStep); list.Add(Bar(sym, t0 + (i + 1) * H, Math.Round(px, 6), Math.Round(px + 0.01m, 6), Math.Round(px - 0.01m, 6))); }
        var c = Math.Round(px * (1m + (decimal)jump), 6);
        list.Add(Bar(sym, t0 + (i + 1) * H, c, c + 0.01m, Math.Round(px - 0.01m, 6)));
        return list;
    }
}
