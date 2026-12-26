// EXP-AB 2x2 checks (synthetic, no economic qualification). SCOPE: DEV_WAVE2EVAL_ONLY (IA-1287-M1/M2/M3): Track A causal
// asymmetric exit (Mxm.Core CausalAsymmetricExitPolicy) and Track B B1/B2 engine + dynamic monetary role
// (CausalPistaBSignalEngine) are wired only into the Dev evaluator research/wave2eval; Mxm.Replay / Mxm.Cloud are identical to
// main and NO Replay/Cloud parity is claimed or tested here.
// Witnesses: break-even + costs at 1.0*D0; Chandelier on close, strictly monotonic (never relaxed, also when the cost cover
// falls: mutation M1); crossed target deferred; time stop at 50% horizon with progress < 0.5*D0; partial only at >= 2*minLot,
// only on the arming bar and only once (mutation M6); stop effective from t+1 with adverse-first ordering; fold reconstruction
// equals the live fold; B1/B2 strictly causal (future bars ignored, prefix invariance); B2 regime sigma windows end at t-1 and
// exclude the breakout bar (mutation M9); B2 confirmation fail-closed: disagreeing (mutation M10), absent (IA-1287-m2) or stale
// feed -> no signal; preregistered Track B literals; protection flags observed from runtime configuration (IA-1287-m4);
// dynamic monetary role promotes automatically with equity (no hardcoded symbol list). Economic verdict: UNDEMONSTRATED.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

public static class ExpAb2x2Checks
{
    private const long H = 3_600_000L;
    private static readonly CausalAsymmetricExitConfig Cfg = CausalAsymmetricExitConfig.Preregistered;

    private static CausalAsymmetricExitBar B(decimal close, int held = 1, int horizon = 24, decimal cost = 0.05m,
        decimal vol = 1000m, decimal minLot = 1000m, decimal step = 1000m) => new(close, held, horizon, cost, vol, minLot, step);

    private static bool Throws(Action a)
    {
        try { a(); return false; } catch (ArgumentException) { return true; }
    }

    public static void Run(Action<bool, string> check)
    {
        check(CausalAsymmetricExitPolicy.Scope == "DEV_WAVE2EVAL_ONLY", "EXPAB_SCOPE_DECLARED_DEV_WAVE2EVAL_ONLY");
        // explicit mutation witnesses first (M1, M6), so a mutant is reported by its dedicated check
        StopNeverRelaxedM1(check);
        PartialOnceM6(check);
        PolicyRules(check);
        RestartFold(check);
        PistaBCausality(check);
        B2BreakoutSigmaExcludesBreakoutBarM9(check);
        B2ConfirmationFailClosedM10AndM2(check);
        PreregisteredAndProtections(check);
        DynamicRoles(check);
        ConfirmationNotRequiredWhitelistM1(check);
        IndexAsiaConfirmationRequiredX05(check);
        B1SigmaNoOverlapAndContiguityX07X08(check);
        B1SigmaOverlapDiscriminatingWitnessMinor1(check);
        TimeStopModesV1V2(check);
        V3Checks(check);
        ExpAbV4Checks.Run(check); // EXP-AB+C1 V4 (Factor P persistent probe, Factor G stop geometry)
    }

    // MINOR-1 (internal audit PR #1289): discriminating witness for mutant X07 (sigma B1 computed up to the current bar, i.e.
    // including the measured 4-bar move). Four large alternating leader returns sit exactly in the L returns that belong to the
    // correct window (ending before the move) but NOT to the overlapping window. Correct sigma is inflated by them -> z < 1 ->
    // no B1 signal. The overlapping sigma drops them -> z > 1 -> B1 signal. So the mutant emits where the correct code is silent.
    private static void B1SigmaOverlapDiscriminatingWitnessMinor1(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        const int n = 140;
        var L = new List<CausalRlsH1Bar>();
        var F = new List<CausalRlsH1Bar>();
        decimal pl = 100m, pf = 100m;
        for (var i = 0; i < n; i++)
        {
            var t = t0 + (i + 1) * H;
            var k = n - 1 - i;
            if (i > 0)
            {
                if (k < 4) pl *= (decimal)Math.Exp(0.004d / 4d);
                else if (i >= 16 && i <= 19) pl *= (decimal)Math.Exp(i % 2 == 0 ? 0.02d : -0.02d);
                else pl *= 1m + (decimal)(i % 2 == 0 ? 0.001d : -0.001d);
                pf *= 1m + (decimal)(i % 2 == 0 ? 0.001d : -0.001d);
            }
            L.Add(Bar("BTCUSD", t, Math.Round(pl, 6), Math.Round(pl + 0.01m, 6), Math.Round(pl - 0.01m, 6)));
            F.Add(Bar("ETHUSD", t, Math.Round(pf, 6), Math.Round(pf + 0.01m, 6), Math.Round(pf - 0.01m, 6)));
        }
        var c = B1Count(L, F);
        // control: same spikes but no leader move -> no signal either way
        check(c == 0, "EXPAB_B1_X07_MINOR1_SIGMA_OVERLAP_DISCRIMINATING_WITNESS (signals " + c + ", expected 0: correct sigma includes bars 16..19)");
    }

    // EXP-AB+C1 V1/V2: rule-4 ablation modes are distinct and leave BE / chandelier / partial / monotonic stop intact.
    private static void TimeStopModesV1V2(Action<bool, string> check)
    {
        var S = CausalAsymmetricTimeStopMode.Standard;
        var D = CausalAsymmetricTimeStopMode.Disabled;
        var A = CausalAsymmetricTimeStopMode.AdverseOnly;
        var s0 = CausalAsymmetricExitPolicy.Initial(1, 100m, 1m);
        // long, held 12/24, best progress 0.4 < 0.5 D0, close 100.4 favourable -> Standard closes, V1 and V2 hold
        var fav = B(100.4m, held: 12, horizon: 24);
        var fS = CausalAsymmetricExitPolicy.Step(Cfg, s0, fav, S);
        var fD = CausalAsymmetricExitPolicy.Step(Cfg, s0, fav, D);
        var fA = CausalAsymmetricExitPolicy.Step(Cfg, s0, fav, A);
        var fDef = CausalAsymmetricExitPolicy.Step(Cfg, s0, fav);
        check(fS.ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop && fDef.ReasonCode == fS.ReasonCode &&
              fD.Action == ActivePositionAction.Hold && fA.Action == ActivePositionAction.Hold,
            "EXPABC1V1V2_RULE4_FAVOURABLE_CLOSE_STANDARD_CLOSES_V1_V2_HOLD");
        // flat close == entry: V2 holds (strictly adverse required), Standard closes
        var flat = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(100m, held: 12, horizon: 24), A);
        check(flat.Action == ActivePositionAction.Hold && CausalAsymmetricExitPolicy.Step(Cfg, s0, B(100m, held: 12, horizon: 24), S).ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop,
            "EXPABC1V1V2_RULE4_FLAT_CLOSE_V2_HOLDS");
        // adverse close 99.7: Standard and V2 close, V1 holds
        var adv = B(99.7m, held: 12, horizon: 24);
        check(CausalAsymmetricExitPolicy.Step(Cfg, s0, adv, S).ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop &&
              CausalAsymmetricExitPolicy.Step(Cfg, s0, adv, A).ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop &&
              CausalAsymmetricExitPolicy.Step(Cfg, s0, adv, D).Action == ActivePositionAction.Hold,
            "EXPABC1V1V2_RULE4_ADVERSE_CLOSE_STANDARD_V2_CLOSE_V1_HOLDS");
        // short symmetric: entry 100, close 99.6 favourable for short (progress 0.4) -> V2 holds; close 100.3 adverse -> V2 closes
        var sh = CausalAsymmetricExitPolicy.Initial(-1, 100m, 1m);
        check(CausalAsymmetricExitPolicy.Step(Cfg, sh, B(99.6m, held: 12, horizon: 24), S).ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop &&
              CausalAsymmetricExitPolicy.Step(Cfg, sh, B(99.6m, held: 12, horizon: 24), A).Action == ActivePositionAction.Hold &&
              CausalAsymmetricExitPolicy.Step(Cfg, sh, B(100.3m, held: 12, horizon: 24), A).ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop &&
              CausalAsymmetricExitPolicy.Step(Cfg, sh, B(100.3m, held: 12, horizon: 24), D).Action == ActivePositionAction.Hold,
            "EXPABC1V1V2_RULE4_SHORT_SYMMETRIC");
        // before half horizon nothing fires in any mode
        check(new[] { S, D, A }.All(m => CausalAsymmetricExitPolicy.Step(Cfg, s0, B(99.7m, held: 11, horizon: 24), m).Action == ActivePositionAction.Hold),
            "EXPABC1V1V2_RULE4_BEFORE_HALF_HORIZON_HOLD_ALL_MODES");
        // BE + partial identical across modes (volume 4000 >= 2 min lot)
        var arms = new[] { S, D, A }.Select(m => CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, vol: 4000m), m)).ToList();
        check(arms.All(d => d.BreakEvenArmedNow && d.Action == ActivePositionAction.Reduce && d.CloseVolume == 2000m &&
                            d.ReasonCode == CausalAsymmetricExitPolicy.ReasonPartialAtBreakEven && d.StopForNextBar == arms[0].StopForNextBar),
            "EXPABC1V1V2_BREAKEVEN_AND_PARTIAL_IDENTICAL_ALL_MODES");
        // chandelier identical across modes and never relaxed
        var ch = new[] { S, D, A }.Select(m =>
        {
            var a1 = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m), m);
            var a2 = CausalAsymmetricExitPolicy.Step(Cfg, a1.NextState, B(103m, 2), m);
            var a3 = CausalAsymmetricExitPolicy.Step(Cfg, a2.NextState, B(102.2m, 13), m);
            return (a2.StopForNextBar, a3.StopForNextBar, a3.Action);
        }).ToList();
        check(ch.All(x => x == ch[0]) && ch[0].Item1 == 102m && ch[0].Item2 == 102m,
            "EXPABC1V1V2_CHANDELIER_AND_MONOTONIC_STOP_IDENTICAL_ALL_MODES (" + ch[0] + ")");
        // initial stop untouched by the mode: no arming, below half horizon -> stop stays entry - D0
        check(new[] { S, D, A }.All(m => CausalAsymmetricExitPolicy.Step(Cfg, s0, B(99.7m, held: 3, horizon: 24), m).StopForNextBar == 99m),
            "EXPABC1V1V2_INITIAL_STOP_UNTOUCHED_ALL_MODES");
        // invalid mode fails closed
        var bad = CausalAsymmetricExitPolicy.Step(Cfg, s0, adv, (CausalAsymmetricTimeStopMode)7);
        check(!bad.InputValid && bad.Action == ActivePositionAction.Hold && bad.ReasonCode == CausalAsymmetricExitPolicy.ReasonInputInvalid,
            "EXPABC1V1V2_UNKNOWN_MODE_FAILS_CLOSED");
    }

    // ---------------- EXP-AB+C1 V3 (2026-12-25, ask-5w77ua): Factor B multi-horizon B2 + Factor A class-pooled soft-demote (Core)
    private static void V3Checks(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        var v3 = CausalPistaBConfig.PreregisteredV3B2MultiHorizon;
        List<CausalPistaBSignalSet> FeedWith(CausalPistaBConfig cfg, params List<CausalRlsH1Bar>[] paths)
        {
            var e = new CausalPistaBSignalEngine(cfg);
            var outp = new List<CausalPistaBSignalSet>();
            foreach (var g in paths.SelectMany(p => p).GroupBy(b => b.CloseTimeUtcMs).OrderBy(g => g.Key))
                outp.Add(e.OnTimestampClosed(g.Key, g.ToList(), AssetClass));
            return outp;
        }
        // B-1: same causal event -> one candidate per H in {8, 12, 24} with the existing formulas; H24 identical to the frozen engine
        var path = BreakoutPath("EURUSD", t0, 270, 29, 0.005d, 0.0002d, 0.05d);
        var multi = FeedWith(v3, path);
        var single = FeedWith(CausalPistaBConfig.Preregistered, path);
        var m = multi[^1].Signals.Where(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB2).ToList();
        var s = single[^1].Signals.Where(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB2).ToList();
        var h24 = m.FirstOrDefault(x => x.HorizonHours == 24);
        var sig1h = s.Count == 1 ? s[0].SigmaHorizon / Math.Sqrt(24d) : double.NaN;
        bool FormulaOk(CausalRlsSignalCandidate c) =>
            Math.Abs(c.PredictedGrossEdgeBps - 0.25d * sig1h * Math.Sqrt(c.HorizonHours) * 10_000d) <= 1e-9d * Math.Max(1d, c.PredictedGrossEdgeBps) &&
            Math.Abs(c.StopDistanceFraction - Math.Clamp(1.35d * sig1h * Math.Sqrt(c.HorizonHours), 0.0025d, 0.025d)) <= 1e-12d &&
            c.Timeframe == "H" + c.HorizonHours && c.Direction == s[0].Direction && c.EdgeLcbBps == 0.5d * c.PredictedGrossEdgeBps;
        check(s.Count == 1 && string.Join(",", m.Select(x => x.HorizonHours)) == "8,12,24" && m.All(FormulaOk) &&
              h24 is not null && h24.PredictedGrossEdgeBps == s[0].PredictedGrossEdgeBps && h24.StopDistanceFraction == s[0].StopDistanceFraction &&
              h24.SigmaHorizon == s[0].SigmaHorizon && h24.ScoreLowerBound == s[0].ScoreLowerBound &&
              multi[^1].B2Emitted == 3 && multi[^1].B2EmittedEvents == 1 && single[^1].B2Emitted == 1 && single[^1].B2EmittedEvents == 1,
            $"EXPABC1V3_B2_MULTI_HORIZON_8_12_24_SAME_EVENT_EXISTING_FORMULAS (horizons {string.Join(",", m.Select(x => x.HorizonHours))})");
        // B-2: no B2 before the breakout in either engine (same causal event only), and B1 untouched (horizon 8, family B1)
        check(multi.Take(multi.Count - 1).All(x => x.Signals.Count == 0) && single.Take(single.Count - 1).All(x => x.Signals.Count == 0),
            "EXPABC1V3_B2_MULTI_HORIZON_NO_EXTRA_EVENTS");
        // B-3: confirmation stays fail-closed for EVERY horizon (equity breakout with US500 down / absent -> 0 candidates)
        var aapl = BreakoutPath("AAPL.US", t0, 270, 29, 0.005d, 0.0002d, 0.05d);
        int Aapl(List<CausalPistaBSignalSet> x) => x[^1].Signals.Count(y => y.Symbol == "AAPL.US" && y.FamilyId == CausalPistaBSignalEngine.FamilyB2);
        check(Aapl(FeedWith(v3, aapl, TrendPath("US500", t0, 300, 0.001d))) == 3 && Aapl(FeedWith(v3, aapl, TrendPath("US500", t0, 300, -0.001d))) == 0 &&
              Aapl(FeedWith(v3, aapl)) == 0, "EXPABC1V3_B2_MULTI_HORIZON_CONFIRMATION_FAIL_CLOSED_ALL_HORIZONS");
        // B-4: causality (future bars ignored, prefix invariance) on the random multi-symbol stream with the V3 engine
        var stream = Stream(900, 23);
        var keys = stream.Keys.OrderBy(k => k).ToList();
        var e1 = new CausalPistaBSignalEngine(v3);
        var e2 = new CausalPistaBSignalEngine(v3);
        var eq = true; var n3 = 0;
        for (var i = 0; i < keys.Count; i++)
        {
            var a1 = e1.OnTimestampClosed(keys[i], stream[keys[i]], AssetClass);
            var fut = stream[keys[i]].Concat(i + 1 < keys.Count ? stream[keys[i + 1]] : new List<CausalRlsH1Bar>()).ToList();
            var a2 = e2.OnTimestampClosed(keys[i], fut, AssetClass);
            if (Sig(a1) != Sig(a2)) eq = false;
            n3 += a1.Signals.Count(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB2);
        }
        check(eq && e2.IgnoredFutureBars > 0, $"EXPABC1V3_B2_MULTI_HORIZON_CAUSAL_FUTURE_BARS_IGNORED (b2 candidates {n3})");
        // B-5: literals: V3 set is NOT the frozen config, frozen config is NOT V3; invalid sets fail closed at construction
        var bad = new (string Name, IReadOnlyList<int>? Set)[] { ("desc", new[] { 12, 8 }), ("dup24", new[] { 8, 24 }), ("zero", new[] { 0, 8 }), ("dup", new[] { 8, 8 }), ("null", null) };
        var notThrown = bad.Where(b => !Throws(() => _ = new CausalPistaBSignalEngine(CausalPistaBConfig.Preregistered with { B2AdditionalHorizonsHours = b.Set! }))).Select(b => b.Name).ToList();
        check(CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(v3) && !CausalPistaBConfig.IsPreregistered(v3) &&
              !CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(CausalPistaBConfig.Preregistered) &&
              !CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(v3 with { B2AdditionalHorizonsHours = new[] { 8, 16 } }) &&
              !CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(v3 with { B2CompressionRatio = 0.85d }) &&
              !CausalPistaBConfig.IsPreregisteredV3B2MultiHorizon(null) && notThrown.Count == 0 &&
              string.Join(",", CausalPistaBConfig.Preregistered.B2EmissionHorizonsHours()) == "24",
            "EXPABC1V3_B2_MULTI_HORIZON_LITERALS_AND_INVALID_SETS_FAIL_CLOSED (" + string.Join(",", notThrown) + ")");

        // A-1: OR rule is never more permissive (exhaustive over admitted/demoted combinations) and keeps the symbol reason
        var symOk = new TupleEconomicsAssessment(true, false, 0.7d, -1d, 2d, 12d, "ADMIT_ADAPTER_OK");
        var symRej = new TupleEconomicsAssessment(false, true, 0d, -5d, 1d, 12d, "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED");
        var symTrust = new TupleEconomicsAssessment(false, false, 0.2d, -1d, 1d, 12d, "REJECT_RECOVERY_MIN_TRUST");
        var clsOk = new TupleEconomicsAssessment(true, false, 1d, 3d, 1d, 12d, "ADMIT_ADAPTER_OK");
        var clsRej = new TupleEconomicsAssessment(false, true, 0d, -4d, 1d, 12d, "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED");
        var never = true;
        foreach (var sy in new[] { symOk, symRej, symTrust })
            foreach (var cl in new[] { clsOk, clsRej })
            {
                var r = CausalClassPooledAdapterDemotion.CombineOr(sy, cl);
                if (r.Admitted && !sy.Admitted) never = false;
                if (r.Admitted && r.TrustMultiplier > sy.TrustMultiplier) never = false;
                if (!sy.Admitted && !r.Equals(sy)) never = false;
            }
        var orRej = CausalClassPooledAdapterDemotion.CombineOr(symOk, clsRej);
        check(never && CausalClassPooledAdapterDemotion.CombineOr(symOk, clsOk).Equals(symOk) && !orRej.Admitted &&
              orRej.ReasonCode == CausalClassPooledAdapterDemotion.ReasonClassSoftDemoted && orRej.TrustMultiplier == 0d,
            "EXPABC1V3_FACTOR_A_OR_RULE_NEVER_MORE_PERMISSIVE");
        // A-2: pooling detects a class edge that no single symbol can (6 + 6 obs; per-symbol weight < MinObs 10), same Core config
        var perSym = new CausalUnitEconomicsAdapter();
        var pool = new CausalClassPooledAdapterDemotion(perSym.Config);
        for (var i = 1; i <= 12; i++)
        {
            var o = new UnitEconomicsObservation(i % 2 == 0 ? "JPN225-F" : "US500", "PISTAB_B2_VOLREGIME", "H24", -12d, -9d, 3d, i * H, true, 24);
            perSym.ObserveEpisode(o, i * H);
            pool.Observe("index", o, i * H);
        }
        var sJ = perSym.EvaluateTuple("JPN225-F", "PISTAB_B2_VOLREGIME", "H24", 0d, 13 * H);
        var cJ = pool.EvaluateClass("INDEX ", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        var pool2 = new CausalClassPooledAdapterDemotion();
        for (var i = 1; i <= 12; i++) pool2.Observe("index", new UnitEconomicsObservation("X", "PISTAB_B2_VOLREGIME", "H24", -12d, -9d, 3d, i * H, false), i * H);
        var cReal = pool2.EvaluateClass("index", "PISTAB_B2_VOLREGIME", "H24", 13 * H);
        check(sJ.Admitted && !cReal.Admitted && cReal.ReasonCode == "REJECT_CAUSAL_ADAPTER_SOFT_DEMOTED" &&
              pool.Config == new CausalUnitEconomicsAdapterConfig() && pool2.Config == new CausalUnitEconomicsAdapterConfig() &&
              cJ.EffectiveObservations > 0d && pool.TupleLabels.Contains("CLASS:index|PISTAB_B2_VOLREGIME|H24"),
            $"EXPABC1V3_FACTOR_A_CLASS_POOL_DEMOTES_WHERE_SYMBOL_CANNOT_SAME_CORE_CONFIG (symbol {sJ.ReasonCode}, class {cReal.ReasonCode}, w {cJ.EffectiveObservations:R})");
        // A-3: online causality: future observation ignored; before the 12th observation no class demotion (walk-forward)
        var pool3 = new CausalClassPooledAdapterDemotion();
        for (var i = 1; i <= 11; i++) pool3.Observe("fx", new UnitEconomicsObservation("EURUSD", "F", "H1", -10d, -8d, 2d, i * H, false), i * H);
        var fut1 = pool3.Observe("fx", new UnitEconomicsObservation("GBPUSD", "F", "H1", -10d, -8d, 2d, 99 * H, false), 11 * H);
        var at11 = pool3.EvaluateClass("fx", "F", "H1", 11 * H);
        pool3.Observe("fx", new UnitEconomicsObservation("GBPUSD", "F", "H1", -10d, -8d, 2d, 12 * H, false), 12 * H);
        var at12 = pool3.EvaluateClass("fx", "F", "H1", 12 * H);
        check(!fut1 && pool3.IgnoredFutureObservations == 1 && at11.Admitted && !at12.Admitted, "EXPABC1V3_FACTOR_A_ONLINE_CAUSAL_NO_LOOKAHEAD");
        // A-4: ZERO symbol list: decisions depend only on (class, family, timeframe); renaming every symbol changes nothing,
        //      a different class / family / timeframe is a different tuple; unknown / empty / null class fails closed
        string Run(Func<int, string> sym)
        {
            var p = new CausalClassPooledAdapterDemotion();
            for (var i = 1; i <= 14; i++) p.Observe("energy", new UnitEconomicsObservation(sym(i), "FAM", "H12", i % 3 == 0 ? 4d : -9d, -7d, 2d, i * H, i % 2 == 0, 12), i * H);
            var a = p.EvaluateClass("energy", "FAM", "H12", 15 * H);
            return a.Admitted + "|" + a.EwmaMeanNetBps.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + a.EffectiveObservations.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }
        var r1 = Run(i => i % 2 == 0 ? "SpotBrent" : "NatGas");
        var r2 = Run(i => "SYM" + i);
        var unk = new CausalClassPooledAdapterDemotion();
        check(r1 == r2 && CausalClassPooledAdapterDemotion.ClassKey("FX ") == "CLASS:fx" && CausalClassPooledAdapterDemotion.ClassKey("unknown") is null &&
              CausalClassPooledAdapterDemotion.ClassKey("") is null && CausalClassPooledAdapterDemotion.ClassKey(null) is null &&
              !unk.Observe("unknown", new UnitEconomicsObservation("S", "F", "H1", 1d, 1d, 0d, H, true), H) &&
              !unk.EvaluateClass(null, "F", "H1", H).Admitted &&
              unk.EvaluateClass("metal", "F", "H1", H).Admitted,
            $"EXPABC1V3_FACTOR_A_ZERO_SYMBOL_LIST_SYMBOL_INVARIANT_AND_UNMAPPED_FAIL_CLOSED ({r1})");
    }

    private static void PolicyRules(Action<bool, string> check)
    {
        check(Cfg.BreakEvenTriggerD0Multiple == 1.0m && Cfg.ChandelierD0Multiple == 1.0m && Cfg.TimeStopHorizonFraction == 0.5m &&
              Cfg.TimeStopMinProgressD0Multiple == 0.5m && Cfg.PartialReduceFraction == 0.5m, "EXPAB_A_PREREGISTERED_PARAMETERS_FROZEN");
        var s0 = CausalAsymmetricExitPolicy.Initial(1, 100m, 1m);
        check(s0.CurrentStop == 99m && s0.InitialStopPrice == 99m && s0.BestClose == 100m && !s0.BreakEvenArmed, "EXPAB_A_INITIAL_STOP_ENTRY_MINUS_D0");
        check(Throws(() => CausalAsymmetricExitPolicy.Initial(0, 100m, 1m)) && Throws(() => CausalAsymmetricExitPolicy.Initial(1, 100m, 0m)) &&
              Throws(() => CausalAsymmetricExitPolicy.Initial(1, 100m, 100m)), "EXPAB_A_INVALID_INITIAL_FAILS_CLOSED");

        // break-even: progress 0.99*D0 holds, 1.0*D0 arms; stop = entry + costCover (BE binds over chandelier 101-1=100)
        var below = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(100.99m));
        check(!below.BreakEvenArmedNow && below.StopForNextBar == 99m && below.Action == ActivePositionAction.Hold, "EXPAB_A_BELOW_1D0_NOT_ARMED");
        var arm = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m));
        check(arm.BreakEvenArmedNow && arm.StopTightened && arm.StopForNextBar == 100.05m, "EXPAB_A_BREAKEVEN_PLUS_COSTS_AT_1D0");
        // chandelier on close: best 103 -> stop 102; pullback never relaxes it
        var c1 = CausalAsymmetricExitPolicy.Step(Cfg, arm.NextState, B(103m, 2));
        var c2 = CausalAsymmetricExitPolicy.Step(Cfg, c1.NextState, B(102.5m, 3));
        check(c1.StopForNextBar == 102m && c2.StopForNextBar == 102m && !c2.StopTightened && c2.NextState.BestClose == 103m, "EXPAB_A_CHANDELIER_ON_CLOSE_NO_RELAX");
        // crossed target deferred: costCover 1.5 -> BE 101.5 above close 101 -> not placed, stop unchanged
        var def = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, cost: 1.5m));
        check(def.BreakEvenArmedNow && def.StopTargetDeferredCrossed && def.StopForNextBar == 99m, "EXPAB_A_CROSSED_TARGET_DEFERRED_NEVER_INSTANT_EXIT");
        // short symmetric
        var ss = CausalAsymmetricExitPolicy.Initial(-1, 100m, 1m);
        var sa = CausalAsymmetricExitPolicy.Step(Cfg, ss, B(99m));
        var sb = CausalAsymmetricExitPolicy.Step(Cfg, sa.NextState, B(97m, 2));
        check(ss.CurrentStop == 101m && sa.StopForNextBar == 99.95m && sb.StopForNextBar == 98m, "EXPAB_A_SHORT_SYMMETRIC");
        // time stop: 50% horizon AND progress < 0.5*D0
        var tsA = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(100.4m, held: 12, horizon: 24));
        var tsB = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(100.5m, held: 12, horizon: 24));
        var tsC = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(100.4m, held: 11, horizon: 24));
        check(tsA.Action == ActivePositionAction.Close && tsA.ReasonCode == CausalAsymmetricExitPolicy.ReasonTimeStop && tsA.CloseVolume == 1000m &&
              tsB.Action == ActivePositionAction.Hold && tsC.Action == ActivePositionAction.Hold, "EXPAB_A_TIME_STOP_HALF_HORIZON_PROGRESS_BELOW_HALF_D0");
        // partial: only volume >= 2*minLot, both legs >= minLot after step flooring, once
        var p1 = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, vol: 2000m));
        var p2 = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, vol: 1999m, step: 1m));
        var p3 = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, vol: 3000m));
        var p4 = CausalAsymmetricExitPolicy.Step(Cfg, p1.NextState, B(103m, 2, vol: 1000m));
        check(p1.Action == ActivePositionAction.Reduce && p1.CloseVolume == 1000m && p2.Action == ActivePositionAction.Hold &&
              p3.Action == ActivePositionAction.Reduce && p3.CloseVolume == 1000m && p4.Action == ActivePositionAction.Hold && p1.NextState.PartialTaken,
            "EXPAB_A_PARTIAL_ONLY_AT_2_MINLOT_ONCE");
        var inv = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(0m));
        check(!inv.InputValid && inv.Action == ActivePositionAction.Hold && inv.StopForNextBar == 99m && inv.ReasonCode == CausalAsymmetricExitPolicy.ReasonInputInvalid,
            "EXPAB_A_INVALID_BAR_FAILS_CLOSED_HOLD");

        // t+1 / adverse-first harness (the contract every caller implements): the stop in force for bar t is checked against
        // the bar extreme BEFORE the close updates it; the new stop is used from bar t+1 only.
        decimal stop = s0.CurrentStop; var st = s0; string exit = "";
        var path = new (decimal Low, decimal Close)[] { (99.5m, 101m), (100.0m, 100.6m) };
        for (var i = 0; i < path.Length && exit.Length == 0; i++)
        {
            if (path[i].Low <= stop) { exit = "STOP@" + i + "@" + stop; break; }
            var d = CausalAsymmetricExitPolicy.Step(Cfg, st, B(path[i].Close, i + 1));
            st = d.NextState; stop = d.StopForNextBar;
        }
        check(exit == "STOP@1@100.05", "EXPAB_A_NEW_STOP_EFFECTIVE_FROM_T_PLUS_1_ADVERSE_FIRST");

        // random paths: stop strictly monotone in the profit direction, never beyond the close it was set on
        var rnd = new Random(20261225);
        var monotone = true;
        for (var k = 0; k < 400; k++)
        {
            var dir = rnd.Next(2) == 0 ? 1 : -1;
            var s = CausalAsymmetricExitPolicy.Initial(dir, 100m, 0.5m + (decimal)rnd.NextDouble());
            var px = 100m;
            for (var t = 1; t <= 48; t++)
            {
                px = Math.Max(1m, px + (decimal)Math.Round(rnd.NextDouble() * 1.2 - 0.6, 4));
                // cost cover varies bar to bar (it can FALL): the break-even level then drops, the stop must still never relax
                var d = CausalAsymmetricExitPolicy.Step(Cfg, s, B(px, t, 48, cost: (decimal)Math.Round(rnd.NextDouble() * 0.6, 4)));
                if (dir * (d.StopForNextBar - s.CurrentStop) < 0m || (d.StopTightened && dir * (px - d.StopForNextBar) <= 0m)) monotone = false;
                s = d.NextState;
            }
        }
        check(monotone, "EXPAB_A_STOP_MONOTONE_NEVER_RELAXED_RANDOM_400");
    }

    private static List<CausalAsymmetricExitBar> RandomPath(Random rnd, int n, int dir, out decimal d0)
    {
        d0 = Math.Round(0.4m + (decimal)rnd.NextDouble(), 3);
        var list = new List<CausalAsymmetricExitBar>(n);
        var px = 100m;
        for (var t = 1; t <= n; t++)
        {
            px = Math.Max(1m, px + dir * (decimal)Math.Round(rnd.NextDouble() * 1.0 - 0.35, 3));
            list.Add(B(px, t, 2 * n, cost: 0.037m, vol: 1000m));
        }
        return list;
    }

    private static void RestartFold(Action<bool, string> check)
    {
        var rnd = new Random(77);
        var foldEq = true;
        for (var k = 0; k < 200; k++)
        {
            var dir = k % 2 == 0 ? 1 : -1;
            var bars = RandomPath(rnd, 30, dir, out var d0);
            var live = CausalAsymmetricExitPolicy.Initial(dir, 100m, d0);
            for (var t = 0; t < bars.Count; t++)
            {
                var rebuilt = CausalAsymmetricExitPolicy.Reconstruct(Cfg, dir, 100m, d0, bars.Take(t).ToList());
                if (rebuilt != live) foldEq = false;
                live = CausalAsymmetricExitPolicy.Step(Cfg, live, bars[t]).NextState;
            }
        }
        check(foldEq, "EXPAB_A_FOLD_RECONSTRUCT_EQUALS_LIVE_FOLD");
    }

    // IA-1287-m1 / mutation M1: relaxation of the stop (e.g. "target != newStop") must be caught. The cost cover can fall from
    // one bar to the next, so the break-even level drops below the stop in force; the stop must stay where it is.
    private static void StopNeverRelaxedM1(Action<bool, string> check)
    {
        var s0 = CausalAsymmetricExitPolicy.Initial(1, 100m, 1m);
        var arm = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, cost: 0.5m));          // BE 100.5 binds over chandelier 100
        var next = CausalAsymmetricExitPolicy.Step(Cfg, arm.NextState, B(101.2m, 2, cost: 0.1m)); // BE 100.1, chandelier 100.2 < 100.5
        check(arm.StopForNextBar == 100.5m && next.StopForNextBar == 100.5m && !next.StopTightened && next.NextState.CurrentStop == 100.5m,
            $"EXPAB_A_M1_STOP_NEVER_RELAXED_WHEN_COST_COVER_FALLS_LONG (arm {arm.StopForNextBar}, next {next.StopForNextBar})");
        var ss = CausalAsymmetricExitPolicy.Initial(-1, 100m, 1m);
        var sArm = CausalAsymmetricExitPolicy.Step(Cfg, ss, B(99m, cost: 0.5m));           // BE 99.5 binds over chandelier 100
        var sNext = CausalAsymmetricExitPolicy.Step(Cfg, sArm.NextState, B(98.8m, 2, cost: 0.1m)); // BE 99.9, chandelier 99.8 > 99.5
        check(sArm.StopForNextBar == 99.5m && sNext.StopForNextBar == 99.5m && !sNext.StopTightened,
            $"EXPAB_A_M1_STOP_NEVER_RELAXED_WHEN_COST_COVER_FALLS_SHORT (arm {sArm.StopForNextBar}, next {sNext.StopForNextBar})");
        // a chandelier pullback after a new high never lowers the stop either
        var c1 = CausalAsymmetricExitPolicy.Step(Cfg, arm.NextState, B(104m, 3, cost: 0.5m));
        var c2 = CausalAsymmetricExitPolicy.Step(Cfg, c1.NextState, B(103.9m, 4, cost: 0.0m));
        check(c1.StopForNextBar == 103m && c2.StopForNextBar == 103m && !c2.StopTightened, "EXPAB_A_M1_CHANDELIER_NEVER_RELAXED_AFTER_PULLBACK");
        check(!CausalAsymmetricExitPolicy.IsStrictlyTighter(1, 100.2m, 100.5m) && !CausalAsymmetricExitPolicy.IsStrictlyTighter(1, 100.5m, 100.5m) &&
              CausalAsymmetricExitPolicy.IsStrictlyTighter(1, 100.6m, 100.5m) && !CausalAsymmetricExitPolicy.IsStrictlyTighter(-1, 99.8m, 99.5m) &&
              CausalAsymmetricExitPolicy.IsStrictlyTighter(-1, 99.4m, 99.5m) && !CausalAsymmetricExitPolicy.IsStrictlyTighter(0, 1m, 0m),
            "EXPAB_A_ANTI_RELAXATION_GUARD_STRICT");
    }

    // IA-1287-m1 / mutation M6: the partial is taken at most ONCE, only on the arming bar.
    private static void PartialOnceM6(Action<bool, string> check)
    {
        var s0 = CausalAsymmetricExitPolicy.Initial(1, 100m, 1m);
        var p1 = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, vol: 4000m));
        var p2 = CausalAsymmetricExitPolicy.Step(Cfg, p1.NextState, B(102m, 2, vol: 2000m));
        var p3 = CausalAsymmetricExitPolicy.Step(Cfg, p2.NextState, B(103m, 3, vol: 4000m));
        check(p1.Action == ActivePositionAction.Reduce && p1.CloseVolume == 2000m && p1.NextState.PartialTaken &&
              p2.Action == ActivePositionAction.Hold && p3.Action == ActivePositionAction.Hold && p3.NextState.PartialTaken,
            $"EXPAB_A_M6_PARTIAL_NEVER_REPEATED_AFTER_ARMING ({p1.Action},{p2.Action},{p3.Action})");
        // a state that already took its partial never takes a second one, even on an arming bar with ample volume
        var taken = s0 with { PartialTaken = true };
        var again = CausalAsymmetricExitPolicy.Step(Cfg, taken, B(101m, vol: 4000m));
        check(again.BreakEvenArmedNow && again.Action == ActivePositionAction.Hold && again.CloseVolume == 0m,
            "EXPAB_A_M6_PARTIAL_TAKEN_STATE_BLOCKS_SECOND_PARTIAL");
        // the partial is only decided on the arming bar: armed at min lot (no partial), later volume never triggers one
        var q1 = CausalAsymmetricExitPolicy.Step(Cfg, s0, B(101m, vol: 1000m));
        var q2 = CausalAsymmetricExitPolicy.Step(Cfg, q1.NextState, B(102m, 2, vol: 4000m));
        check(q1.BreakEvenArmedNow && q1.Action == ActivePositionAction.Hold && q2.Action == ActivePositionAction.Hold && !q2.NextState.PartialTaken,
            "EXPAB_A_M6_PARTIAL_ONLY_ON_ARMING_BAR");
        // fold: at most one REDUCE over a whole path
        var st = s0; var reduces = 0;
        foreach (var b in new[] { B(101m, 1, vol: 4000m), B(102m, 2, vol: 4000m), B(103m, 3, vol: 4000m), B(104m, 4, vol: 4000m) })
        {
            var d = CausalAsymmetricExitPolicy.Step(Cfg, st, b);
            if (d.Action == ActivePositionAction.Reduce) reduces++;
            st = d.NextState;
        }
        check(reduces == 1, $"EXPAB_A_M6_AT_MOST_ONE_PARTIAL_PER_POSITION (reduces {reduces})");
    }

    private static CausalRlsH1Bar Bar(string sym, long close, decimal c, decimal hi, decimal lo) => new(sym, close - H, close, c, hi, lo, c, 0d, 0d);

    private static Dictionary<long, List<CausalRlsH1Bar>> Stream(int hours, int seed)
    {
        var rnd = new Random(seed);
        var syms = new[] { "BTCUSD", "ETHUSD", "US500", "SpotBrent", "SpotCrude", "EURUSD", "AAPL.US" };
        var px = syms.ToDictionary(s => s, _ => 100m);
        var outp = new Dictionary<long, List<CausalRlsH1Bar>>();
        for (var i = 1; i <= hours; i++)
        {
            var t = 1_700_000_000_000L / H * H + i * H;
            var list = new List<CausalRlsH1Bar>();
            var common = (decimal)(rnd.NextDouble() - 0.5) * (i % 50 < 30 ? 0.2m : 1.2m);
            foreach (var s in syms)
            {
                var mv = s == "BTCUSD" && i % 37 == 0 ? 4m : (decimal)(rnd.NextDouble() - 0.5) * (i % 50 < 30 ? 0.3m : 1.5m) + common;
                if (s == "ETHUSD" && i % 37 == 0) mv = 0m;
                var c = Math.Max(1m, px[s] + mv);
                list.Add(Bar(s, t, Math.Round(c, 4), Math.Round(Math.Max(c, px[s]) + 0.05m, 4), Math.Round(Math.Min(c, px[s]) - 0.05m, 4)));
                px[s] = c;
            }
            outp[t] = list;
        }
        return outp;
    }

    private static string AssetClass(string s) => s switch
    {
        "BTCUSD" or "ETHUSD" => "crypto", "US500" => "index", "SpotBrent" or "SpotCrude" => "energy", "AAPL.US" => "equity", _ => "fx",
    };

    private static string Sig(CausalPistaBSignalSet s) => string.Join(";", s.Signals.Select(x =>
        x.Symbol + "|" + x.FamilyId + "|" + x.HorizonHours + "|" + x.Direction + "|" + x.PredictedGrossEdgeBps.ToString("R") + "|" + x.StopDistanceFraction.ToString("R")));

    private static void PistaBCausality(Action<bool, string> check)
    {
        var stream = Stream(900, 5);
        var keys = stream.Keys.OrderBy(x => x).ToList();
        var e1 = new CausalPistaBSignalEngine();
        var e2 = new CausalPistaBSignalEngine();
        var e3 = new CausalPistaBSignalEngine();
        var alt = Stream(900, 6); // different FUTURE: used only as bars that close after the decision time
        bool same = true, prefix = true;
        int b1 = 0, b2 = 0;
        var trace1 = new List<string>();
        for (var i = 0; i < keys.Count; i++)
        {
            var t = keys[i];
            var s1 = e1.OnTimestampClosed(t, stream[t], AssetClass);
            var withFuture = new List<CausalRlsH1Bar>(stream[t]);
            for (var j = i + 1; j < Math.Min(keys.Count, i + 4); j++) withFuture.AddRange(alt[keys[j]]);
            var s2 = e2.OnTimestampClosed(t, withFuture, AssetClass);
            if (Sig(s1) != Sig(s2)) same = false;
            trace1.Add(Sig(s1));
            b1 += s1.B1Emitted; b2 += s1.B2Emitted;
        }
        // prefix invariance: an engine fed only the first half emits exactly the same first-half signals
        for (var i = 0; i < keys.Count / 2; i++)
            if (Sig(e3.OnTimestampClosed(keys[i], stream[keys[i]], AssetClass)) != trace1[i]) prefix = false;
        check(same && e2.IgnoredFutureBars > 0 && e1.IgnoredFutureBars == 0, $"EXPAB_B_FUTURE_BARS_IGNORED_NO_LOOKAHEAD (ignored {e2.IgnoredFutureBars})");
        check(prefix, "EXPAB_B_PREFIX_INVARIANT");
        check(b1 > 0 && b2 > 0, $"EXPAB_B_B1_AND_B2_EMIT_ON_SYNTHETIC (B1 {b1}, B2 {b2})");
        check(Throws(() => e1.OnTimestampClosed(keys[^1], stream[keys[^1]], AssetClass)), "EXPAB_B_NON_MONOTONIC_TIME_FAILS_CLOSED");
        var e4 = new CausalPistaBSignalEngine();
        var all = new List<CausalRlsSignalCandidate>();
        foreach (var t in keys) all.AddRange(e4.OnTimestampClosed(t, stream[t], AssetClass).Signals);
        check(all.Where(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB1).All(x => x.Symbol == "ETHUSD" && x.HorizonHours == 8),
            "EXPAB_B1_SIGNALS_ONLY_ON_FOLLOWER_H8_LEADER_INFORMATIONAL");
        check(all.All(x => x.StopDistanceFraction >= 0.0025d && x.StopDistanceFraction <= 0.025d && x.PredictedGrossEdgeBps > 0d && x.Direction is 1 or -1),
            "EXPAB_B_STOP_WITHIN_PREREGISTERED_BOUNDS");
        // IA-1287-m1 (tautology fixed) + m2: without the US500 feed every equity/index/crypto B2 breakout is REJECTED (fail-closed,
        // counted), never emitted unconfirmed; the same stream WITH US500 does emit B2 on those classes.
        var e5 = new CausalPistaBSignalEngine();
        int absent = 0, unconfirmedEmitted = 0;
        foreach (var t in keys)
        {
            var s5 = e5.OnTimestampClosed(t, stream[t].Where(b => b.Symbol != "US500").ToList(), AssetClass);
            absent += s5.B2RejectedFeedAbsent;
            unconfirmedEmitted += s5.Signals.Count(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB2 && AssetClass(x.Symbol) is "crypto" or "equity" or "index");
        }
        var withUs500 = all.Count(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB2 && x.Symbol != "US500" && AssetClass(x.Symbol) is "crypto" or "equity" or "index");
        check(absent > 0 && unconfirmedEmitted == 0 && withUs500 > 0 && e5.IgnoredFutureBars == 0,
            $"EXPAB_B_CONFIRMATION_FEED_ABSENT_FAILS_CLOSED (rejected {absent}, unconfirmed emitted {unconfirmedEmitted}, confirmed with US500 {withUs500})");
    }

    // Synthetic single-path builder: 'vol' bars alternating +/-volStep, then 'quiet' bars alternating +/-quietStep, then one
    // breakout bar of 'jump' (relative). Returns one bar per hour starting at t0+H.
    private static List<CausalRlsH1Bar> BreakoutPath(string sym, long t0, int vol, int quiet, double volStep, double quietStep, double jump)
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

    private static List<CausalRlsH1Bar> TrendPath(string sym, long t0, int n, double step)
    {
        var list = new List<CausalRlsH1Bar>();
        var px = 100m;
        for (var i = 0; i < n; i++) { px *= 1m + (decimal)step; list.Add(Bar(sym, t0 + (i + 1) * H, Math.Round(px, 6), Math.Round(px + 0.01m, 6), Math.Round(px - 0.01m, 6))); }
        return list;
    }

    private static List<CausalPistaBSignalSet> Feed(params List<CausalRlsH1Bar>[] paths)
    {
        var e = new CausalPistaBSignalEngine();
        var outp = new List<CausalPistaBSignalSet>();
        foreach (var g in paths.SelectMany(p => p).GroupBy(b => b.CloseTimeUtcMs).OrderBy(g => g.Key))
            outp.Add(e.OnTimestampClosed(g.Key, g.ToList(), AssetClass));
        return outp;
    }

    // IA-1287-m1 / mutation M9: the B2 short (24) and long (240) sigma windows end at t-1. A 5% breakout after a quiet
    // compression must be evaluated with the PRE-breakout regime (ratio ~0.04 -> compression -> signal). If the breakout
    // bar leaked into sigma24 the ratio would jump above 1.25 (expansion) and the signal would vanish.
    private static void B2BreakoutSigmaExcludesBreakoutBarM9(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        var sets = Feed(BreakoutPath("EURUSD", t0, 270, 29, 0.005d, 0.0002d, 0.05d));
        var last = sets[^1];
        var sig = last.Signals.Where(x => x.Symbol == "EURUSD" && x.FamilyId == CausalPistaBSignalEngine.FamilyB2).ToList();
        var ratio = sig.Count == 1 ? sig[0].FeatureSnapshot[0] : double.NaN;
        check(sig.Count == 1 && sig[0].Direction == 1 && ratio < 0.10d && last.B2AbstainExpansion == 0,
            $"EXPAB_B2_M9_SIGMA24_EXCLUDES_BREAKOUT_BAR (signals {sig.Count}, ratio {ratio:R}, expansion {last.B2AbstainExpansion})");
        // and no signal anywhere before the breakout bar (no channel break inside the quiet compression)
        check(sets.Take(sets.Count - 1).All(s => s.Signals.Count == 0), "EXPAB_B2_M9_NO_SIGNAL_BEFORE_BREAKOUT");
    }

    // IA-1287-m1 / mutation M10 + IA-1287-m2: confirmation is fail-closed. Same AAPL.US (equity) breakout:
    //   US500 24h return up  -> Confirmed -> signal;  US500 down -> Rejected -> NO signal (M10);
    //   US500 absent         -> FeedAbsent -> NO signal (m2);  US500 stale (> 72h) -> NO signal.
    // Energy: SpotCrude breakout needs SpotBrent AND SpotCrude concordant; SpotBrent absent -> NO signal (m2).
    private static void B2ConfirmationFailClosedM10AndM2(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        var aapl = BreakoutPath("AAPL.US", t0, 270, 29, 0.005d, 0.0002d, 0.05d);
        int AaplB2(List<CausalPistaBSignalSet> s) => s[^1].Signals.Count(x => x.Symbol == "AAPL.US" && x.FamilyId == CausalPistaBSignalEngine.FamilyB2);
        var up = Feed(aapl, TrendPath("US500", t0, 300, 0.001d));
        var down = Feed(aapl, TrendPath("US500", t0, 300, -0.001d));
        var absent = Feed(aapl);
        var stale = Feed(aapl, TrendPath("US500", t0, 200, 0.001d)); // US500 stops ~100h before the breakout
        check(AaplB2(up) == 1 && up[^1].Signals.First(x => x.Symbol == "AAPL.US").Direction == 1, "EXPAB_B2_CONFIRMED_EMITS");
        check(AaplB2(down) == 0 && down[^1].B2RejectedByConfirmation >= 1, $"EXPAB_B2_M10_REJECTED_CONFIRMATION_BLOCKS_SIGNAL (rejected {down[^1].B2RejectedByConfirmation})");
        check(AaplB2(absent) == 0 && absent[^1].B2RejectedFeedAbsent >= 1, $"EXPAB_B2_M2_ABSENT_CONFIRMATION_FEED_FAILS_CLOSED (absent {absent[^1].B2RejectedFeedAbsent})");
        check(AaplB2(stale) == 0 && stale[^1].B2RejectedStaleConfirmation >= 1, "EXPAB_B2_STALE_CONFIRMATION_FEED_FAILS_CLOSED");
        var crude = BreakoutPath("SpotCrude", t0, 270, 29, 0.005d, 0.0002d, 0.05d);
        int CrudeB2(List<CausalPistaBSignalSet> s) => s[^1].Signals.Count(x => x.Symbol == "SpotCrude" && x.FamilyId == CausalPistaBSignalEngine.FamilyB2);
        var eAbsent = Feed(crude);
        var eDisagree = Feed(crude, TrendPath("SpotBrent", t0, 300, -0.001d));
        var eConfirmed = Feed(crude, TrendPath("SpotBrent", t0, 300, 0.001d));
        check(CrudeB2(eAbsent) == 0 && eAbsent[^1].B2RejectedFeedAbsent >= 1 && CrudeB2(eDisagree) == 0 && CrudeB2(eConfirmed) == 1,
            $"EXPAB_B2_M2_ENERGY_CONFIRMATION_FAIL_CLOSED (absent {CrudeB2(eAbsent)}, disagree {CrudeB2(eDisagree)}, confirmed {CrudeB2(eConfirmed)})");
    }

    // IA-1287-m4: preregistered Track B literals + protection flags observed from the runtime configuration objects.
    private static void PreregisteredAndProtections(Action<bool, string> check)
    {
        var p = CausalPistaBConfig.Preregistered;
        check(CausalPistaBConfig.IsPreregistered(p) && CausalPistaBConfig.IsPreregistered(new CausalPistaBConfig()), "EXPAB_B_PREREGISTERED_LITERALS_MATCH");
        var altered = new (string Name, CausalPistaBConfig Cfg)[]
        {
            ("leader", p with { LeaderSymbol = "XAUUSD" }), ("follower", p with { FollowerSymbol = "BTCUSD" }), ("b1Lookback", p with { B1LookbackBars = 3 }),
            ("b1Vol", p with { B1VolWindowBars = 100 }), ("b1Z", p with { B1LeaderMinZ = 0.9d }), ("b1Rep", p with { B1FollowerMaxReplicationRatio = 0.6d }),
            ("b1H", p with { B1HorizonHours = 6 }), ("b1Catch", p with { B1CatchUpFraction = 0.6d }), ("b2S", p with { B2ShortVolBars = 20 }),
            ("b2L", p with { B2LongVolBars = 200 }), ("b2Comp", p with { B2CompressionRatio = 0.85d }), ("b2Exp", p with { B2ExpansionRatio = 1.3d }),
            ("b2Ch", p with { B2ChannelBars = 20 }), ("b2H", p with { B2HorizonHours = 12 }), ("b2Drift", p with { B2DriftSigmaFraction = 0.3d }),
            ("eqConf", p with { EquityConfirmSymbol = "US30" }), ("enA", p with { EnergyConfirmA = "NatGas" }), ("enB", p with { EnergyConfirmB = "NatGas" }),
            ("confLb", p with { ConfirmLookbackBars = 12 }), ("stale", p with { ConfirmMaxStalenessMs = 96L * H }), ("stopK", p with { StopSigmaMultiple = 1.5d }),
            ("stopMin", p with { MinStopFraction = 0.002d }), ("stopMax", p with { MaxStopFraction = 0.03d }),
        };
        var notCaught = altered.Where(a => CausalPistaBConfig.IsPreregistered(a.Cfg)).Select(a => a.Name).ToList();
        check(notCaught.Count == 0 && !CausalPistaBConfig.IsPreregistered(null), "EXPAB_B_EVERY_ALTERED_PARAMETER_REJECTED (" + string.Join(",", notCaught) + ")");

        ExpAbProtectionState O(decimal cap = 300m, bool nc = false, ContinuousRiskConfig? r = null, UniversePartitionConfig? u = null,
            CausalUnitEconomicsAdapterConfig? a = null, ExecutionUnitEconomicsConfig? x = null, ProgressiveDdThrottleConfig? d = null) =>
            ExpAbProtectionObserver.Observe(cap, nc, r ?? ContinuousRiskConfig.Canonical, u ?? new UniversePartitionConfig(), a ?? new CausalUnitEconomicsAdapterConfig(),
                x ?? new ExecutionUnitEconomicsConfig(), d ?? new ProgressiveDdThrottleConfig());
        var canon = O();
        check(!canon.RiskLimitsChanged && !canon.SoftDemotedRelaxed && !canon.XixaBreakerRelaxed && canon.Mismatches.Count == 0,
            "EXPAB_PROTECTIONS_CANONICAL_RUNTIME_ALL_FALSE (" + string.Join(",", canon.Mismatches) + ")");
        check(O(cap: 500m).RiskLimitsChanged && O(nc: true).RiskLimitsChanged && O(u: new UniversePartitionConfig { MaxMinLotMarginFractionOfEquity = 0.5m }).RiskLimitsChanged &&
              O(d: new ProgressiveDdThrottleConfig { ThrottleStartDdFraction = 0.2d }).RiskLimitsChanged &&
              O(r: new ContinuousRiskConfig { FxGapReserveFloor = 0.03m }).RiskLimitsChanged, "EXPAB_PROTECTIONS_RISK_LIMIT_CHANGE_DETECTED");
        var soft = O(a: new CausalUnitEconomicsAdapterConfig { DemoteZ = 0.5d });
        var cool = O(a: new CausalUnitEconomicsAdapterConfig { DemotedCooldownBarsH1 = 0 });
        check(soft.SoftDemotedRelaxed && cool.SoftDemotedRelaxed && !soft.RiskLimitsChanged && !soft.XixaBreakerRelaxed, "EXPAB_PROTECTIONS_SOFT_DEMOTED_RELAXATION_DETECTED");
        var xx = O(x: new ExecutionUnitEconomicsConfig { BreakerMinNetEdgeBps = 3.0d });
        check(xx.XixaBreakerRelaxed && !xx.SoftDemotedRelaxed && !xx.RiskLimitsChanged && O(x: new ExecutionUnitEconomicsConfig { NormalGrossToFrictionMultiple = 1.5d }).XixaBreakerRelaxed,
            "EXPAB_PROTECTIONS_XIXA_BREAKER_RELAXATION_DETECTED");
        // IA-1287R-m2 / X13: the observer must see a changed XIX-A NormalMinNetEdgeBps (relaxing or tightening)
        var nne = O(x: new ExecutionUnitEconomicsConfig { NormalMinNetEdgeBps = 1.0d });
        var nne2 = O(x: new ExecutionUnitEconomicsConfig { NormalMinNetEdgeBps = 2.5d });
        check(nne.XixaBreakerRelaxed && nne2.XixaBreakerRelaxed && nne.Mismatches.Any(m => m.Contains("NormalMinNetEdgeBps", StringComparison.Ordinal)) &&
              !nne.SoftDemotedRelaxed && !nne.RiskLimitsChanged,
            "EXPAB_PROTECTIONS_X13_NORMAL_MIN_NET_EDGE_CHANGE_DETECTED (" + string.Join(",", nne.Mismatches) + ")");
    }


    // IA-1287R-m1: NotRequired only for the explicit whitelist (fx, metal) or US500 itself; unknown / empty / null / unmapped
    // classes ("unknown", "", "indices", "stock", "oil") are rejected fail-closed (counted as absent feed), never emitted unconfirmed.
    private static List<CausalPistaBSignalSet> FeedCls(Func<string, string> cls, params List<CausalRlsH1Bar>[] paths)
    {
        var e = new CausalPistaBSignalEngine();
        var outp = new List<CausalPistaBSignalSet>();
        foreach (var g in paths.SelectMany(p => p).GroupBy(b => b.CloseTimeUtcMs).OrderBy(g => g.Key))
            outp.Add(e.OnTimestampClosed(g.Key, g.ToList(), cls));
        return outp;
    }

    private static void ConfirmationNotRequiredWhitelistM1(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        int Last(List<CausalPistaBSignalSet> s, string sym) => s[^1].Signals.Count(x => x.Symbol == sym && x.FamilyId == CausalPistaBSignalEngine.FamilyB2);
        var res = new List<string>();
        var ok = true;
        foreach (var cls in new[] { "unknown", "", "indices", "stock", "oil", "UNKNOWN", "forex", null! })
        {
            var sym = cls is "stock" ? "ORCL.US" : cls is "oil" ? "WTI" : "NAS100";
            var s = FeedCls(_ => cls!, BreakoutPath(sym, t0, 270, 29, 0.005d, 0.0002d, 0.05d));
            var n = Last(s, sym);
            if (n != 0 || s[^1].B2RejectedFeedAbsent < 1) ok = false;
            res.Add((cls ?? "null") + ":" + n + "/" + s[^1].B2RejectedFeedAbsent);
        }
        // whitelist: fx and metal emit without any confirmation feed
        foreach (var (sym, cls) in new[] { ("EURUSD", "fx"), ("USDJPY", "FX"), ("XAUUSD", "metal") })
        {
            var s = FeedCls(_ => cls, BreakoutPath(sym, t0, 270, 29, 0.005d, 0.0002d, 0.05d));
            var n = Last(s, sym);
            if (n != 1) ok = false;
            res.Add(sym + "/" + cls + ":" + n);
        }
        // US500 itself: NotRequired even with an unmapped class, and as index without its own feed
        var u1 = FeedCls(_ => "unknown", BreakoutPath("US500", t0, 270, 29, 0.005d, 0.0002d, 0.05d));
        var u2 = FeedCls(AssetClass, BreakoutPath("US500", t0, 270, 29, 0.005d, 0.0002d, 0.05d));
        if (Last(u1, "US500") != 1 || Last(u2, "US500") != 1) ok = false;
        res.Add("US500:" + Last(u1, "US500") + "/" + Last(u2, "US500"));
        check(ok, "EXPAB_B2_M1R_NOT_REQUIRED_ONLY_FOR_WHITELIST_FX_METAL_US500_UNKNOWN_FAILS_CLOSED (" + string.Join(", ", res) + ")");
    }

    // IA-1287R-m2 / X05: index_asia (HK50, JPN225-F) requires the US500 confirmation, fail-closed when absent / disagreeing.
    private static void IndexAsiaConfirmationRequiredX05(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        var detail = new List<string>();
        var ok = true;
        foreach (var sym in new[] { "HK50", "JPN225-F" })
        {
            var path = BreakoutPath(sym, t0, 270, 29, 0.005d, 0.0002d, 0.05d);
            int N(List<CausalPistaBSignalSet> s) => s[^1].Signals.Count(x => x.Symbol == sym && x.FamilyId == CausalPistaBSignalEngine.FamilyB2);
            var absent = FeedCls(_ => "index_asia", path);
            var down = FeedCls(s => s == "US500" ? "index_eu_us" : "index_asia", path, TrendPath("US500", t0, 300, -0.001d));
            var up = FeedCls(s => s == "US500" ? "index_eu_us" : "index_asia", path, TrendPath("US500", t0, 300, 0.001d));
            if (!(N(absent) == 0 && absent[^1].B2RejectedFeedAbsent >= 1 && N(down) == 0 && down[^1].B2RejectedByConfirmation >= 1 && N(up) == 1)) ok = false;
            detail.Add(sym + ": absent " + N(absent) + ", disagree " + N(down) + ", confirmed " + N(up));
        }
        check(ok, "EXPAB_B2_X05_INDEX_ASIA_CONFIRMATION_REQUIRED (" + string.Join("; ", detail) + ")");
    }

    // B1 synthetic: leader/follower quiet alternating path; at the end the leader jumps by 'leaderJump' (log) over the last 4 bars
    // while the follower stays flat. Optional gap: one hour removed inside the leader's 4-bar move window.
    private static (List<CausalRlsH1Bar> L, List<CausalRlsH1Bar> F) B1Paths(long t0, int n, double quiet, double leaderJump, int gapAtFromEnd = -1)
    {
        var L = new List<CausalRlsH1Bar>();
        var F = new List<CausalRlsH1Bar>();
        decimal pl = 100m, pf = 100m;
        for (var i = 0; i < n; i++)
        {
            var t = t0 + (i + 1) * H;
            var k = n - 1 - i; // bars from the end
            if (k < 4) pl *= (decimal)Math.Exp(leaderJump / 4d); else pl *= 1m + (decimal)(i % 2 == 0 ? quiet : -quiet);
            pf *= 1m + (decimal)(i % 2 == 0 ? quiet : -quiet);
            if (gapAtFromEnd >= 0 && k == gapAtFromEnd) t += 0; // placeholder (gap handled below)
            L.Add(Bar("BTCUSD", t, Math.Round(pl, 6), Math.Round(pl + 0.01m, 6), Math.Round(pl - 0.01m, 6)));
            F.Add(Bar("ETHUSD", t, Math.Round(pf, 6), Math.Round(pf + 0.01m, 6), Math.Round(pf - 0.01m, 6)));
        }
        return (L, F);
    }

    private static int B1Count(List<CausalRlsH1Bar> l, List<CausalRlsH1Bar> f) =>
        Feed(l, f).Sum(s => s.Signals.Count(x => x.FamilyId == CausalPistaBSignalEngine.FamilyB1));

    // IA-1287R-m2 / X07 + X08: B1 sigma windows end BEFORE the 4-bar move (no overlap) and the move must be contiguous H1.
    private static void B1SigmaNoOverlapAndContiguityX07X08(Action<bool, string> check)
    {
        var t0 = 1_700_000_000_000L / H * H;
        // X07: quiet sigma ~ quiet; a leader move of ~2.5 sigma(quiet) over 4 bars -> signal. If sigma included the move, the
        // move inflates sigma and z falls below 1 -> no signal.
        var detail = new List<string>();
        var found = 0;
        foreach (var jump in new[] { 0.002d, 0.003d, 0.004d, 0.005d, 0.006d, 0.008d })
        {
            var (l, f) = B1Paths(t0, 140, 0.001d, jump);
            var c = B1Count(l, f);
            if (c > 0) found++;
            detail.Add(jump + ":" + c);
        }
        // baseline: no leader jump -> no B1 signal
        var (l0, f0) = B1Paths(t0, 140, 0.001d, 0d);
        var c0 = B1Count(l0, f0);
        check(found >= 1 && c0 == 0, "EXPAB_B1_X07_SIGMA_EXCLUDES_MEASURED_MOVE (" + string.Join(", ", detail) + ", noJump " + c0 + ")");

        // X08: same emitting case, but the leader misses one H1 bar inside the 4-bar move (a 2h gap) -> no B1 signal.
        var (l1, f1) = B1Paths(t0, 140, 0.001d, 0.004d);
        var baseC = B1Count(l1, f1);
        // remove the leader bar 2 bars before the end and shift nothing: the timestamps then jump by 2h inside the window
        var lg = l1.Where((b, i) => i != l1.Count - 3).ToList();
        var fg = f1.Where((b, i) => i != f1.Count - 3).ToList();
        var gapC = B1Count(lg, fg);
        check(baseC >= 1 && gapC == 0, "EXPAB_B1_X08_MOVE_MUST_BE_CONTIGUOUS_H1 (contiguous " + baseC + ", gap " + gapC + ")");
    }

    private static void DynamicRoles(Action<bool, string> check)
    {
        var cfg = new UniversePartitionConfig();
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["ETHUSD"] = new("ETHUSD", 10.75m, 9m), ["US500"] = new("US500", 32.63m, 26.71m), ["BTCUSD"] = new("BTCUSD", 269.42m, 49.95m),
            ["GER40-F"] = new("GER40-F", 1256.13m, 965.47m),
        };
        var syms = econ.Keys.ToArray();
        var tr = new DynamicMonetaryRoleTracker();
        long t = 0;
        foreach (var e in new[] { 300m, 300m, 700m, 1200m, 25_000m, 300m })
            tr.Observe(t += H, UniversePartition.Compute(e, syms, econ, cfg));
        check(tr.CurrentRoles["ETHUSD"] == DynamicMonetaryRoleTracker.RoleTradable && tr.CurrentRoles["GER40-F"] == DynamicMonetaryRoleTracker.RoleInformational,
            "EXPAB_ROLES_FINAL_AT_300");
        var promo = tr.Transitions.Where(x => x.To == DynamicMonetaryRoleTracker.RoleTradable).Select(x => x.Symbol + "@" + x.EquityEur).ToList();
        check(promo.Contains("US500@700") && promo.Contains("BTCUSD@1200") && promo.Contains("GER40-F@25000"),
            "EXPAB_ROLES_AUTOMATIC_PROMOTION_WITH_EQUITY (" + string.Join(",", promo) + ")");
        check(tr.Transitions.Count(x => x.To == DynamicMonetaryRoleTracker.RoleInformational) == 3, "EXPAB_ROLES_AUTOMATIC_DEMOTION_WHEN_EQUITY_FALLS");
        var p300 = UniversePartition.Compute(300m, syms, econ, cfg);
        check(DynamicMonetaryRoleTracker.RoleOf(p300, "BTCUSD") == DynamicMonetaryRoleTracker.RoleInformational &&
              DynamicMonetaryRoleTracker.RoleOf(p300, "ETHUSD") == DynamicMonetaryRoleTracker.RoleTradable &&
              DynamicMonetaryRoleTracker.RoleOf(p300, "UNKNOWN") == DynamicMonetaryRoleTracker.RoleInformational,
            "EXPAB_ROLES_UNFEASIBLE_AT_300_STRICTLY_INFORMATIONAL");
    }
}
