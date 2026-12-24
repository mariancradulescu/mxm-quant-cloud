// EXP-S1 checks (synthetic, no economic qualification): passive realizable attribution observer with MFE/MAE.
// Witnesses: every final reason eligible; causal bar ordering (decision bar and not-yet-closed bars ignored); stop side and
// gap fill identical to D2; horizon exit at executable close; conservative stop-bar MFE rule (favorable extreme of the stop
// bar excluded, adverse included); gross mid / executable / NET exec bps formulas; giveback; aggregates only (no per-trade
// rows); de-overlap; staged final-reason resolution including fill outcome.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

public static class ExpS1PassiveRealizableAttributionChecks
{
    private const long H = 3_600_000L;

    private static PassiveAttributionRegistration Reg(string sym, int dir, int hz, long t, string reason = "REJECT_NO_NET_EDGE",
        decimal bid = 100m, decimal ask = 100.02m, decimal stopDist = 1m, decimal reserve = 0.05m,
        double comm = 1d, double slip = 1d, double swap = 0.5d, string feas = MinimumLotFeasibility.Feasible) =>
        new(sym, dir, hz, t, bid, ask, stopDist, reserve, reason, feas, comm, slip, swap);

    private static RealizableBidAskBar Bar(string sym, long open, decimal o, decimal h, decimal l, decimal c, decimal spr = 0.02m) =>
        new(sym, open, open + H, o, h, l, c, o + spr, h + spr, l + spr, c + spr);

    public static void Run(Action<bool, string> check)
    {
        const long T0 = 1_700_000_000_000L;

        // eligibility: every final reason is observed (unlike D2 which only accepts REJECT_NO_NET_EDGE)
        var ob = new PassiveRealizableAttributionObserver();
        check(ob.TryRegister(Reg("EURUSD", 1, 3, T0, "REJECT_GRANULARITY_FRONTIER")), "S1_ANY_FINAL_REASON_ELIGIBLE");
        check(ob.TryRegister(Reg("EURUSD", -1, 3, T0, PassiveRealizableAttributionObserver.ReasonFilled)), "S1_FILLED_ELIGIBLE");
        check(!ob.TryRegister(Reg("EURUSD", 0, 3, T0)), "S1_INVALID_DIRECTION_REFUSED");
        check(!ob.TryRegister(Reg("EURUSD", 1, 3, T0, bid: 100m, ask: 99m)), "S1_CROSSED_QUOTE_REFUSED");
        check(!ob.TryRegister(Reg("EURUSD", 1, 3, T0, stopDist: 0m)), "S1_ZERO_STOP_REFUSED");
        check(!ob.TryRegister(Reg("EURUSD", 1, 3, T0 + H)), "S1_DUPLICATE_PENDING_REFUSED");

        // causal ordering + horizon exit long at BID close; MFE/MAE over the horizon bar
        var a = new PassiveRealizableAttributionObserver();
        a.TryRegister(Reg("XAU", 1, 1, T0));
        check(a.OnBarsClosed(T0, new[] { Bar("XAU", T0 - H, 100m, 120m, 99.5m, 110m) }).Count == 0, "S1_DECISION_BAR_NOT_USED");
        check(a.OnBarsClosed(T0 + H - 1, new[] { Bar("XAU", T0, 100m, 120m, 99.5m, 110m) }).Count == 0 && a.IgnoredBarsNotYetClosed == 1,
            "S1_UNCLOSED_BAR_IGNORED_NO_LOOKAHEAD");
        var ha = a.OnBarsClosed(T0 + H, new[] { Bar("XAU", T0, 100m, 120m, 99.5m, 110m) });
        check(ha.Count == 1 && ha[0].ExitReason == PassiveRealizableAttributionObserver.ExitHorizon && ha[0].ExitTimeUtcMs == T0 + H,
            "S1_HORIZON_EXIT_DATED_AT_BAR_CLOSE");
        // entry exec 100.02, entry mid 100.01; exit exec = bid close 110, exit mid 110.01
        var grossExp = (double)(10m / 100.01m * 10_000m);
        var execExp = (double)(9.98m / 100.01m * 10_000m);
        check(Math.Abs(ha[0].GrossMidBps - grossExp) < 1e-6 && Math.Abs(ha[0].ExecutableBps - execExp) < 1e-6, "S1_GROSS_MID_AND_EXECUTABLE_BPS");
        check(Math.Abs(ha[0].NetExecBps - (execExp - 1d - 1d - 0.5d)) < 1e-6 && ha[0].NetExecBps < ha[0].ExecutableBps, "S1_NET_EXEC_BPS_MINUS_COMM_SLIP_SWAP");
        // horizon bar included: MFE = (120 - 100.02)/100.01 ; MAE = (100.02 - 99.5)/100.01
        check(Math.Abs(ha[0].MfeBps - (double)(19.98m / 100.01m * 10_000m)) < 1e-6, "S1_MFE_LONG_BID_HIGH_HORIZON_BAR_INCLUDED");
        check(Math.Abs(ha[0].MaeBps - (double)(0.52m / 100.01m * 10_000m)) < 1e-6, "S1_MAE_LONG_BID_LOW");
        check(a.MaxOutcomeExitMs == T0 + H && a.Matured == 1 && a.PendingCount == 0, "S1_MAX_OUTCOME_EXIT_TRACKED");

        // stop bar conservative MFE: long stop = 99.02; bar high 101 would be favorable but is EXCLUDED on the stop bar
        var l = new PassiveRealizableAttributionObserver();
        l.TryRegister(Reg("EURUSD", 1, 5, T0));
        var lo = l.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 101m, 99.0m, 100.8m) });
        check(lo.Count == 1 && lo[0].ExitReason == PassiveRealizableAttributionObserver.ExitStop && Math.Abs((double)(lo[0].ExecutableBps) - (double)((98.97m - 100.02m) / 100.01m * 10_000m)) < 1e-6,
            "S1_LONG_STOP_ON_BID_LOW_FILL_MINUS_RESERVE");
        check(lo[0].MfeBps == 0d, "S1_STOP_BAR_FAVORABLE_EXTREME_EXCLUDED_FROM_MFE");
        check(Math.Abs(lo[0].MaeBps - (double)(1.02m / 100.01m * 10_000m)) < 1e-6, "S1_STOP_BAR_ADVERSE_EXTREME_INCLUDED_IN_MAE");
        // stop-exit gross mid uses max(open spread, close spread): spread open 0.02 close 0.02 -> exit mid 98.98
        check(Math.Abs(lo[0].GrossMidBps - (double)((98.98m - 100.01m) / 100.01m * 10_000m)) < 1e-6, "S1_STOP_GROSS_MID_MAX_OPEN_CLOSE_SPREAD");

        // MFE accumulated on earlier bars survives a later stop bar
        var m = new PassiveRealizableAttributionObserver();
        m.TryRegister(Reg("EURUSD", 1, 5, T0));
        check(m.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 100.5m, 99.8m, 100.3m) }).Count == 0, "S1_FIRST_BAR_NO_EXIT");
        var m2 = m.OnBarsClosed(T0 + 2 * H, new[] { Bar("EURUSD", T0 + H, 100.3m, 102m, 98.9m, 99.5m) });
        check(m2.Count == 1 && m2[0].ExitReason == PassiveRealizableAttributionObserver.ExitStop &&
              Math.Abs(m2[0].MfeBps - (double)(0.48m / 100.01m * 10_000m)) < 1e-6, "S1_MFE_FROM_PRE_STOP_BARS_KEPT_STOP_BAR_HIGH_EXCLUDED");

        // gap stop long: open below stop -> fill at open - reserve? D2: min(bid open, stop - reserve)
        var g = new PassiveRealizableAttributionObserver();
        g.TryRegister(Reg("EURUSD", 1, 5, T0));
        var go = g.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 98.5m, 99m, 98.2m, 98.7m) });
        check(go.Count == 1 && go[0].ExitReason == PassiveRealizableAttributionObserver.ExitStopGap && go[0].MfeBps == 0d, "S1_LONG_STOP_GAP_AT_OPEN_MFE_EXCLUDED");

        // short side: stop = 100 + 1 = 101 triggered on ASK high; MFE short uses AskL
        var s = new PassiveRealizableAttributionObserver();
        s.TryRegister(Reg("EURUSD", -1, 5, T0));
        check(s.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 100.3m, 99.4m, 99.6m) }).Count == 0, "S1_SHORT_FIRST_BAR_NO_EXIT");
        var so = s.OnBarsClosed(T0 + 2 * H, new[] { Bar("EURUSD", T0 + H, 100m, 101.2m, 98m, 100.5m) });
        check(so.Count == 1 && so[0].ExitReason == PassiveRealizableAttributionObserver.ExitStop &&
              Math.Abs((double)so[0].ExecutableBps - (double)((100m - 101.05m) / 100.01m * 10_000m)) < 1e-6, "S1_SHORT_STOP_ON_ASK_HIGH_FILL_PLUS_RESERVE");
        check(Math.Abs(so[0].MfeBps - (double)((100m - 99.42m) / 100.01m * 10_000m)) < 1e-6, "S1_SHORT_MFE_FROM_ASK_LOW_PRE_STOP_BAR_ONLY");

        // short horizon MFE
        var sh = new PassiveRealizableAttributionObserver();
        sh.TryRegister(Reg("EURUSD", -1, 1, T0));
        var sho = sh.OnBarsClosed(T0 + H, new[] { Bar("EURUSD", T0, 100m, 100.3m, 99.4m, 99.6m) });
        check(sho.Count == 1 && sho[0].ExitReason == PassiveRealizableAttributionObserver.ExitHorizon &&
              Math.Abs(sho[0].ExecutableBps - (double)((100m - 99.62m) / 100.01m * 10_000m)) < 1e-6 &&
              Math.Abs(sho[0].MfeBps - (double)((100m - 99.42m) / 100.01m * 10_000m)) < 1e-6, "S1_SHORT_HORIZON_EXIT_AT_ASK_CLOSE");

        // parity with D2 mechanics: same candidate, same bars -> same exit reason, gross and executable bps
        var d2 = new RealizableRejectedCandidateObserver();
        d2.TryRegister("REJECT_NO_NET_EDGE", new RejectedCandidateRegistration("PAR", 1, 3, T0, 100m, 100.02m, 1m, 0.05m, "fx:CA", "H1", CausalVolatilityRegime.Mid, 50d));
        var s1 = new PassiveRealizableAttributionObserver();
        s1.TryRegister(Reg("PAR", 1, 3, T0));
        var barsSeq = new[] { Bar("PAR", T0, 100m, 100.4m, 99.7m, 100.2m), Bar("PAR", T0 + H, 100.2m, 100.6m, 99.9m, 100.5m), Bar("PAR", T0 + 2 * H, 100.5m, 100.7m, 100.1m, 100.4m) };
        var d2o = new List<RealizableCounterfactualOutcome>();
        var s1o = new List<PassiveAttributionOutcome>();
        for (var k = 0; k < barsSeq.Length; k++)
        {
            d2o.AddRange(d2.OnBarsClosed(T0 + (k + 1) * H, new[] { barsSeq[k] }));
            s1o.AddRange(s1.OnBarsClosed(T0 + (k + 1) * H, new[] { barsSeq[k] }));
        }
        check(d2o.Count == 1 && s1o.Count == 1 && d2o[0].ExitReason == s1o[0].ExitReason && d2o[0].ExitTimeUtcMs == s1o[0].ExitTimeUtcMs &&
              d2o[0].GrossMidBps == s1o[0].GrossMidBps && d2o[0].ExecutableBps == s1o[0].ExecutableBps, "S1_SAME_REALIZABLE_PATH_AS_D2_OBSERVER");

        // staged final reason: admitted candidate resolved at fill; unresolved counted
        var st = new PassiveRealizableAttributionObserver();
        st.Stage("ETHUSD", 1, 12, T0, 100m, 100.02m, 1m, 0.05m, 1d, 1d, 0d, () => MinimumLotFeasibility.Feasible);
        st.Stage("ETHUSD", -1, 12, T0, 100m, 100.02m, 1m, 0.05m, 1d, 1d, 0d, null);
        st.Stage("ETHUSD", 1, 24, T0, 100m, 100.02m, 1m, 0.05m, 1d, 1d, 0d, () => "REJECT_MARGIN_CAP");
        st.Resolve(T0, "ETHUSD", 12, 1, PassiveRealizableAttributionObserver.ReasonFilled);
        st.Resolve(T0, "ETHUSD", 12, -1, "REJECT_GRANULARITY_FRONTIER");
        st.CommitStaged();
        check(st.Registered == 3 && st.UnresolvedStaged == 1 && st.Committed == 3, "S1_STAGED_FINAL_REASON_AND_UNRESOLVED_COUNTED");
        var matured = new List<PassiveAttributionOutcome>();
        for (var k = 0; k < 24; k++)
            matured.AddRange(st.OnBarsClosed(T0 + (k + 1) * H, new[] { Bar("ETHUSD", T0 + k * H, 100m, 100.3m, 99.9m, 100.1m) }));
        check(matured.Count == 3 && matured.Any(x => x.Candidate.FinalReason == PassiveRealizableAttributionObserver.ReasonFilled) &&
              matured.Any(x => x.Candidate.FinalReason == "UNRESOLVED_FINAL_REASON") &&
              matured.Any(x => x.Candidate.MinLotFeasibility == "REJECT_MARGIN_CAP"), "S1_FINAL_REASON_AND_FEASIBILITY_LABEL_CARRIED");
        var pub = st.PublicAggregates();
        var cells = (List<Dictionary<string, object?>>)pub["cells"]!;
        check(cells.Count == 3 && cells.All(c => c.ContainsKey("meanMfeBps") && c.ContainsKey("sumSqNetExecBps") && !c.Keys.Any(k => k.Contains("Time") || k.Contains("Price") || k.Contains("Id"))),
            "S1_PUBLIC_CELLS_AGGREGATED_NO_PER_TRADE_FIELDS");
        var overall = (Dictionary<string, object?>)pub["overall"]!;
        check((long)overall["count"]! == 3 && (long)overall["horizonExits"]! == 3 && (long)overall["minLotInfeasibleCount"]! == 2 && (long)overall["minLotFeasibleCount"]! == 1, "S1_OVERALL_AGGREGATE_COUNTS");
        var give = (double)overall["meanGivebackBps"]!;
        check(Math.Abs(give - ((double)overall["meanMfeBps"]! - (double)overall["meanExecutableBps"]!)) < 1e-9, "S1_GIVEBACK_IS_MFE_MINUS_EXECUTABLE");
        check(PassiveRealizableAttributionObserver.DecisionMonth(T0) == "2023-11", "S1_DECISION_MONTH_UTC");
    }
}
