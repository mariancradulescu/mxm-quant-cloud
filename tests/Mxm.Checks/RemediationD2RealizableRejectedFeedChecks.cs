// D2 remediation checks (synthetic, no economic qualification): realizable rejected-candidate observer.
// Witnesses: eligibility only for REJECT_NO_NET_EDGE; documented stop side (long BID low, short ASK high); gap fill at
// the open; stop-first within a bar; horizon exit at the executable close side; anti-lookahead (bars before the decision
// or closing after "now" are never used); one pending per (symbol, horizon, direction); a frozen bucket thaws ONLY when
// realizable outcomes are positive, with the calibrator configuration unchanged.
#nullable enable
using System;
using System.Linq;
using Mxm.Core.CleanSlate;

public static class RemediationD2RealizableRejectedFeedChecks
{
    private const long H = 3_600_000L;

    private static RejectedCandidateRegistration Reg(string sym, int dir, int hz, long t, decimal bid = 100m, decimal ask = 100.02m,
        decimal stopDist = 1m, decimal reserve = 0.05m, double pred = 50d) =>
        new(sym, dir, hz, t, bid, ask, stopDist, reserve, "fx:CA", "H1", CausalVolatilityRegime.Mid, pred);

    private static RealizableBidAskBar Bar(string sym, long open, decimal o, decimal h, decimal l, decimal c, decimal spr = 0.02m) =>
        new(sym, open, open + H, o, h, l, c, o + spr, h + spr, l + spr, c + spr);

    public static void Run(Action<bool, string> check)
    {
        const long T0 = 1_700_000_000_000L;
        // eligibility
        var ob = new RealizableRejectedCandidateObserver();
        check(!ob.TryRegister("REJECT_GRANULARITY_FRONTIER", Reg("EURUSD", 1, 3, T0)), "D2_ONLY_NO_NET_EDGE_ELIGIBLE");
        check(!ob.TryRegister(null, Reg("EURUSD", 1, 3, T0)), "D2_NULL_REASON_INELIGIBLE");
        check(!ob.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 0, 3, T0)), "D2_INVALID_DIRECTION_REFUSED");
        check(!ob.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 3, T0, bid: 100m, ask: 99m)), "D2_CROSSED_QUOTE_REFUSED");
        check(!ob.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 3, T0, stopDist: 0m)), "D2_ZERO_STOP_REFUSED");
        check(ob.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 3, T0)), "D2_ELIGIBLE_REGISTERED");
        check(!ob.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 3, T0 + H)), "D2_DUPLICATE_PENDING_REFUSED");
        check(ob.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", -1, 3, T0 + H)), "D2_OPPOSITE_DIRECTION_SEPARATE");

        // anti-lookahead: the decision bar itself (opened before the decision) and not-yet-closed bars are ignored
        var a = new RealizableRejectedCandidateObserver();
        a.TryRegister("REJECT_NO_NET_EDGE", Reg("XAU", 1, 1, T0));
        check(a.OnBarsClosed(T0, new[] { Bar("XAU", T0 - H, 100m, 120m, 99.5m, 110m) }).Count == 0, "D2_DECISION_BAR_NOT_USED");
        check(a.OnBarsClosed(T0 + H - 1, new[] { Bar("XAU", T0, 100m, 120m, 99.5m, 110m) }).Count == 0 && a.IgnoredBarsNotYetClosed == 1,
            "D2_UNCLOSED_BAR_IGNORED_NO_LOOKAHEAD");
        var ha = a.OnBarsClosed(T0 + H, new[] { Bar("XAU", T0, 100m, 120m, 99.5m, 110m) });
        check(ha.Count == 1 && ha[0].ExitReason == RealizableRejectedCandidateObserver.ExitHorizon && ha[0].ExitTimeUtcMs == T0 + H &&
              ha[0].ExitExecPrice == 110m && ha[0].EntryExecPrice == 100.02m, "D2_HORIZON_EXIT_LONG_AT_BID_CLOSE_DATED_AT_BAR_CLOSE");
        // gross mid: entry mid 100.01, exit mid 110.01 -> +999.9 bps ; executable: (110-100.02)/100.01
        check(Math.Abs(ha[0].GrossMidBps - (double)(10m / 100.01m * 10_000m)) < 1e-6 &&
              Math.Abs(ha[0].ExecutableBps - (double)(9.98m / 100.01m * 10_000m)) < 1e-6 && ha[0].ExecutableBps < ha[0].GrossMidBps,
            "D2_GROSS_MID_AND_EXECUTABLE_BPS");
        check(ha[0].ToCalibrationObservation().CloseTimeUtcMs == T0 + H && ha[0].ToCalibrationObservation().PredictedGrossEdgeBps == 50d,
            "D2_CALIBRATION_OBSERVATION_DATED_AT_OUTCOME");

        // stop side long: stop = 100.02 - 1 = 99.02, triggered on BID low; fill = stop - reserve
        var l = new RealizableRejectedCandidateObserver();
        l.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 5, T0));
        var lo = l.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 101m, 99.0m, 100.8m) });
        check(lo.Count == 1 && lo[0].ExitReason == RealizableRejectedCandidateObserver.ExitStop && lo[0].ExitExecPrice == 98.97m,
            "D2_LONG_STOP_ON_BID_LOW_STOP_FIRST_FILL_MINUS_RESERVE");
        // long: ASK low touches stop but BID low does not -> no stop (documented side)
        var l2 = new RealizableRejectedCandidateObserver();
        l2.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 5, T0));
        check(l2.OnBarsClosed(T0 + H, new[] { new RealizableBidAskBar("EURUSD", T0, T0 + H, 100m, 101m, 99.03m, 100m, 100.02m, 101.02m, 99.02m, 100.02m) }).Count == 0,
            "D2_LONG_STOP_NOT_ON_ASK_SIDE");
        // long gap through stop: fill at BID open if worse than stop - reserve
        var g = new RealizableRejectedCandidateObserver();
        g.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 5, T0));
        var go = g.OnBarsClosed(T0 + 3 * H, new[] { Bar("EURUSD", T0 + 2 * H, 97m, 98m, 96m, 97.5m) });
        check(go.Count == 1 && go[0].ExitReason == RealizableRejectedCandidateObserver.ExitStopGap && go[0].ExitExecPrice == 97m && go[0].GrossMidBps < -290d,
            "D2_LONG_GAP_FILL_AT_BID_OPEN");
        // short: stop = 100 + 1 = 101 triggered on ASK high
        var sh = new RealizableRejectedCandidateObserver();
        sh.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", -1, 5, T0));
        var so = sh.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 100.99m, 99m, 99.5m) }); // ASK high = 101.01
        check(so.Count == 1 && so[0].ExitExecPrice == 101.05m && so[0].GrossMidBps < 0d, "D2_SHORT_STOP_ON_ASK_HIGH_PLUS_RESERVE");
        var sh2 = new RealizableRejectedCandidateObserver();
        sh2.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", -1, 2, T0));
        check(sh2.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 100.9m, 99m, 99.5m) }).Count == 0 && sh2.PendingCount == 1, "D2_SHORT_HOLDS_BEFORE_HORIZON");
        var so2 = sh2.OnBarsClosed(T0 + 2 * H, new[] { Bar("EURUSD", T0 + H, 99.5m, 99.8m, 98m, 98.5m) });
        check(so2.Count == 1 && so2[0].ExitExecPrice == 98.52m && so2[0].GrossMidBps > 0d && sh2.PendingCount == 0, "D2_SHORT_HORIZON_EXIT_AT_ASK_CLOSE");
        // same bar replay never advances twice
        var rp = new RealizableRejectedCandidateObserver();
        rp.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 2, T0));
        rp.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 100.5m, 99.5m, 100.1m) });
        check(rp.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 100.5m, 99.5m, 100.1m) }).Count == 0 && rp.PendingCount == 1, "D2_SAME_BAR_NOT_COUNTED_TWICE");

        // frozen bucket mechanism: calibrator at zero edge stays frozen without observations, thaws only on positive
        // realizable outcomes, stays frozen on negative ones; config unchanged.
        var cfg = new CausalEdgeCalibratorConfig();
        var calFrozen = new CausalOnlineEdgeCalibrator(cfg);
        long t = T0;
        for (var i = 0; i < 40; i++) { t += 24 * H; var pred = 40d + (i % 5) * 10d; calFrozen.ObserveIfMatured(new EdgeCalibrationObservation("fx:CA", "H1", CausalVolatilityRegime.Mid, pred, -0.6d * pred, t), t); }
        check(calFrozen.CalibrateGrossEdgeBps("fx:CA", "H1", CausalVolatilityRegime.Mid, 60d).CalibratedGrossEdgeBps == 0d, "D2_BUCKET_FROZEN_AT_ZERO");
        RealizableRejectedCandidateObserver Feed(CausalOnlineEdgeCalibrator cal, bool favorable, ref long tt)
        {
            var o = new RealizableRejectedCandidateObserver();
            for (var i = 0; i < 120; i++)
            {
                var pred = 40d + (i % 5) * 10d;
                o.TryRegister("REJECT_NO_NET_EDGE", Reg("EURUSD", 1, 1, tt, pred: pred));
                var mv = favorable ? (decimal)(pred * 0.8d) / 100m : -(decimal)(pred * 0.5d) / 100m; // bps of ~100 price
                var c = 100m + mv;
                var outs = o.OnBarsClosed(tt + H, new[] { Bar("EURUSD", tt, 100m, Math.Max(100m, c), Math.Min(100m, c) , c) });
                foreach (var x in outs) cal.ObserveIfMatured(x.ToCalibrationObservation(), tt + H);
                tt += 24 * H;
            }
            return o;
        }
        var calUp = new CausalOnlineEdgeCalibrator(cfg); var calDown = new CausalOnlineEdgeCalibrator(cfg);
        long t1 = T0; long t2 = T0;
        for (var i = 0; i < 40; i++) { t1 += 24 * H; var pred = 40d + (i % 5) * 10d; calUp.ObserveIfMatured(new EdgeCalibrationObservation("fx:CA", "H1", CausalVolatilityRegime.Mid, pred, -0.6d * pred, t1), t1); }
        for (var i = 0; i < 40; i++) { t2 += 24 * H; var pred = 40d + (i % 5) * 10d; calDown.ObserveIfMatured(new EdgeCalibrationObservation("fx:CA", "H1", CausalVolatilityRegime.Mid, pred, -0.6d * pred, t2), t2); }
        var oUp = Feed(calUp, true, ref t1); var oDown = Feed(calDown, false, ref t2);
        var eUp = calUp.CalibrateGrossEdgeBps("fx:CA", "H1", CausalVolatilityRegime.Mid, 60d);
        var eDown = calDown.CalibrateGrossEdgeBps("fx:CA", "H1", CausalVolatilityRegime.Mid, 60d);
        check(oUp.Matured == 120 && oDown.Matured == 120, "D2_FEED_ALL_MATURED");
        check(eUp.CalibratedGrossEdgeBps > 0d, "D2_POSITIVE_REALIZABLE_OUTCOMES_THAW_BUCKET");
        check(eDown.CalibratedGrossEdgeBps == 0d, "D2_NEGATIVE_REALIZABLE_OUTCOMES_KEEP_BUCKET_FROZEN");
        check(cfg == new CausalEdgeCalibratorConfig(), "D2_CALIBRATOR_CONFIG_UNCHANGED");
        // IA-1283-m3 (supersedes the m1 min assertion): stop exits use the EXECUTED-cycle convention
        // max(open spread, close spread) of the triggering bar, for CF_STOP and CF_STOP_GAP alike.
        // Auditor witness W2: same path, same stop, open spread 0.02, close spread 0.02 vs 0.50.
        (double Gross, string Reason) StopGross(int dir, decimal openSpread, decimal closeSpread, bool gapOpen = false)
        {
            var o = new RealizableRejectedCandidateObserver();
            o.TryRegister("REJECT_NO_NET_EDGE", Reg("X", dir, 6, T0));
            var bar = dir > 0
                ? (gapOpen
                    ? new RealizableBidAskBar("X", T0, T0 + H, 98m, 98.5m, 97.5m, 98.2m, 98m + openSpread, 98.52m, 97.52m, 98.2m + closeSpread)
                    : new RealizableBidAskBar("X", T0, T0 + H, 100m, 100.1m, 98.5m, 99.9m, 100m + openSpread, 100.12m, 98.52m, 99.9m + closeSpread))
                : new RealizableBidAskBar("X", T0, T0 + H, 100m - openSpread + 0.02m, 101.5m, 99.8m, 100.1m - closeSpread, 100.02m, 101.52m, 99.82m, 100.1m);
            var r = o.OnBarsClosed(T0 + H, new[] { bar });
            return r.Count == 1 && r[0].ExitReason != RealizableRejectedCandidateObserver.ExitHorizon ? (r[0].GrossMidBps, r[0].ExitReason) : (double.NaN, "");
        }
        // executed-cycle formula (Wave2Eval Close): exitMid = fill + dir * max(openSpr, closeSpr) / 2 ; gross = dir * (exitMid - entryMid) / entryMid
        static double Executed(int dir, decimal fill, decimal openSpr, decimal closeSpr) =>
            (double)(dir * ((dir > 0 ? fill + Math.Max(openSpr, closeSpr) / 2m : fill - Math.Max(openSpr, closeSpr) / 2m) - 100.01m) / 100.01m * 10_000m);
        var w2Narrow = StopGross(1, 0.02m, 0.02m); var w2Wide = StopGross(1, 0.02m, 0.50m);
        check(w2Narrow.Reason == RealizableRejectedCandidateObserver.ExitStop && Math.Abs(w2Narrow.Gross - Executed(1, 98.97m, 0.02m, 0.02m)) < 1e-9,
            "D2_IA1283_M3_W2_LONG_STOP_MATCHES_EXECUTED_CONVENTION_NARROW");
        check(Math.Abs(w2Wide.Gross - Executed(1, 98.97m, 0.02m, 0.50m)) < 1e-9 && Math.Abs(w2Wide.Gross - (double)((99.22m - 100.01m) / 100.01m * 10_000m)) < 1e-9,
            "D2_IA1283_M3_W2_LONG_STOP_MATCHES_EXECUTED_CONVENTION_WIDE_CLOSE");
        // declared consequence: the shared executed convention is optimistic in the close spread (m1 bias reintroduced, now shared)
        check(w2Wide.Gross > w2Narrow.Gross, "D2_IA1283_M3_DECLARED_SHARED_OPTIMISTIC_STOP_SPREAD_CONVENTION");
        var wOpen = StopGross(1, 0.50m, 0.02m);
        check(Math.Abs(wOpen.Gross - Executed(1, 98.97m, 0.50m, 0.02m)) < 1e-9, "D2_IA1283_M3_LONG_STOP_WIDE_OPEN_USES_MAX");
        var wShort = StopGross(-1, 0.02m, 0.50m);
        check(Math.Abs(wShort.Gross - Executed(-1, 101.05m, 0.02m, 0.50m)) < 1e-9, "D2_IA1283_M3_SHORT_STOP_MATCHES_EXECUTED_CONVENTION");
        // STOP_GAP: executed path uses the same max(open, close) as STOP (no distinction); D2 matches.
        var wGap = StopGross(1, 0.50m, 0.02m, gapOpen: true);
        check(wGap.Reason == RealizableRejectedCandidateObserver.ExitStopGap && Math.Abs(wGap.Gross - Executed(1, 98m, 0.50m, 0.02m)) < 1e-9,
            "D2_IA1283_M3_STOP_GAP_MATCHES_EXECUTED_CONVENTION");

        // IA-1283-m2: native read-only minimum-lot feasibility, parity with Evaluate's granularity caps.
        CleanSlateCandidate Cand(decimal stop, decimal marginPerUnit, decimal gross, decimal cost = 0.001m) =>
            new("EURUSD", "FX:EUR", "CA", 1, 1.1m, stop, 0.001m, 0.9m, 0.02m, true, 0.0005m, 0.0005m, gross, cost, 0.002m,
                marginPerUnit, 1000m, 1000m, 100000m, 1.0d, 1.1m);
        var book = Array.Empty<CleanSlateExposure>();
        var cases = new (string Name, decimal Stop, decimal Margin, string Expected)[]
        {
            ("FEASIBLE", 0.01m, 0.0333m, MinimumLotFeasibility.Feasible),
            ("MARGIN", 0.01m, 0.20m, "REJECT_MARGIN_CAP"),
            ("FACTOR_RETIRED", 0.02m, 0.0333m, MinimumLotFeasibility.Feasible), // Val 1C: 0.40 factor cap retired; this min lot (was REJECT_FACTOR_CAP) is feasible
            ("WCL", 0.08m, 0.0333m, "REJECT_GRANULARITY_WCL"),
        };
        foreach (var cs in cases)
        {
            var alloc = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "synthetic:d2-feasibility"));
            var peakBefore = alloc.PeakEquityEur;
            var feasPos = MinimumLotFeasibility.Check(alloc, 300m, 0m, book, Cand(cs.Stop, cs.Margin, 1.0m));
            var feasNeg = MinimumLotFeasibility.Check(alloc, 300m, 0m, book, Cand(cs.Stop, cs.Margin, 0.0005m)); // edge <= 0
            MinimumLotFeasibility.Check(alloc, 350m, 0m, book, Cand(cs.Stop, cs.Margin, 0.0005m)); // equity above peak: must not move the peak
            check(feasPos == cs.Expected, "D2_IA1283_M2_FEASIBILITY_" + cs.Name + "_EXPECTED:" + feasPos);
            check(feasNeg == feasPos, "D2_IA1283_M2_FEASIBILITY_INDEPENDENT_OF_EDGE_" + cs.Name);
            check(alloc.PeakEquityEur == peakBefore, "D2_IA1283_M2_FEASIBILITY_READ_ONLY_PEAK_" + cs.Name);
            var evPos = alloc.Evaluate(300m, 0m, book, Cand(cs.Stop, cs.Margin, 1.0m));
            var evNeg = alloc.Evaluate(300m, 0m, book, Cand(cs.Stop, cs.Margin, 0.0005m));
            check(evNeg.Reason == "REJECT_NO_NET_EDGE", "D2_IA1283_M2_NEGATIVE_EDGE_IS_NO_NET_EDGE_" + cs.Name);
            check(cs.Expected == MinimumLotFeasibility.Feasible ? evPos.Admitted : evPos.Reason == cs.Expected,
                "D2_IA1283_M2_PARITY_WITH_EVALUATE_" + cs.Name + ":" + evPos.Reason);
        }
        check(ContinuousRiskConfig.Canonical == new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "s")).Config,
            "D2_IA1283_M2_RISK_CONFIG_CANONICAL_UNCHANGED");

        // the shadow policy (A1-bis) remains disabled; the observer does not touch it
        check(!new ShadowCalibratorFeedPolicy().FeedMidToMidShadowIntoEdgeCalibrator, "D2_MID_TO_MID_SHADOW_FEED_STILL_DISABLED");
    }
}
