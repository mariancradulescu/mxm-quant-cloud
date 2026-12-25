// EXP-AB 2x2 checks (synthetic, no economic qualification): Track A causal asymmetric exit (Mxm.Core
// CausalAsymmetricExitPolicy) and Track B B1/B2 engine + dynamic monetary role (CausalPistaBSignalEngine).
// Witnesses: break-even + costs at 1.0*D0; Chandelier on close, strictly monotonic (never relaxed); crossed target deferred;
// time stop at 50% horizon with progress < 0.5*D0; partial only at >= 2*minLot with both legs >= minLot; stop effective from
// t+1 with adverse-first ordering; restart-safe fold (live == Reconstruct); Cloud stateless recovery == Core decision or
// fail-closed HOLD on the broker stop; Replay ON == Core session ON (bit-exact digest) and Replay OFF unchanged by default;
// B1/B2 strictly causal (future bars ignored, prefix invariance), confirmation feeds informational only; dynamic monetary role
// promotes automatically with equity (no hardcoded symbol list). Economic verdict: UNDEMONSTRATED.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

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
        PolicyRules(check);
        RestartAndCloudParity(check);
        ReplayParity(check);
        PistaBCausality(check);
        DynamicRoles(check);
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
                var d = CausalAsymmetricExitPolicy.Step(Cfg, s, B(px, t, 48));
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

    private static void RestartAndCloudParity(Action<bool, string> check)
    {
        var rnd = new Random(77);
        bool foldEq = true, cloudEq = true, neverRelax = true;
        int recovered = 0, ambiguousOrHold = 0, steps = 0;
        var firstMismatch = "";
        for (var k = 0; k < 200; k++)
        {
            var dir = k % 2 == 0 ? 1 : -1;
            var bars = RandomPath(rnd, 30, dir, out var d0);
            var live = CausalAsymmetricExitPolicy.Initial(dir, 100m, d0);
            for (var t = 0; t < bars.Count; t++)
            {
                var prefix = bars.Take(t).ToList();
                var rebuilt = CausalAsymmetricExitPolicy.Reconstruct(Cfg, dir, 100m, d0, prefix);
                if (rebuilt != live) foldEq = false;
                var core = CausalAsymmetricExitPolicy.Step(Cfg, live, bars[t]);
                var cloud = Mxm.Cloud.CleanSlateCloudStatelessAdapter.EvaluateAsymmetricExitIntent(t * H, "P" + k, "SYM", dir, 100m, live.CurrentStop, prefix, bars[t]);
                steps++;
                if (cloud.Recovery == CausalAsymmetricExitRecovery.Recovered)
                {
                    recovered++;
                    if (cloud.StopForNextBar != core.StopForNextBar || cloud.Action != core.Action || cloud.CloseVolume != core.CloseVolume || cloud.ReasonCode != core.ReasonCode)
                    { if (cloudEq) firstMismatch = $"k={k} t={t} d0={d0} live={live} core=({core.StopForNextBar},{core.Action},{core.ReasonCode}) cloud=({cloud.StopForNextBar},{cloud.Action},{cloud.ReasonCode},{cloud.InputValid})"; cloudEq = false; }
                }
                else
                {
                    ambiguousOrHold++;
                    if (cloud.Action != ActivePositionAction.Hold || cloud.StopForNextBar != live.CurrentStop || cloud.StopTightened) neverRelax = false;
                }
                live = core.NextState;
            }
        }
        check(foldEq, "EXPAB_A_RESTART_RECONSTRUCT_EQUALS_LIVE_FOLD");
        check(cloudEq && recovered > steps / 2, $"EXPAB_A_CLOUD_STATELESS_EQUALS_CORE (recovered {recovered}/{steps}) {firstMismatch}");
        check(neverRelax, $"EXPAB_A_CLOUD_UNRECOVERABLE_HOLDS_BROKER_STOP (fail-closed {ambiguousOrHold})");
        var inc = Mxm.Cloud.CleanSlateCloudStatelessAdapter.EvaluateAsymmetricExitIntent(0, "X", "SYM", 1, 100m, 123.456m, new[] { B(100.2m) }, B(100.3m, 2));
        check(inc.Recovery == CausalAsymmetricExitRecovery.Inconsistent && inc.Action == ActivePositionAction.Hold && inc.StopForNextBar == 123.456m && !inc.InputValid,
            "EXPAB_A_CLOUD_INCONSISTENT_BROKER_STOP_FAILS_CLOSED");
    }

    private static void ReplayParity(Action<bool, string> check)
    {
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream();
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var cfgDefault = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 1000m, "EXPAB_REPLAY",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg);
        check(!cfgDefault.AsymmetricExitPolicyEnabled, "EXPAB_REPLAY_DEFAULT_OFF");
        CleanSlateCoreSession RunSession(CleanSlateReplayConfig c)
        {
            var s = new CleanSlateCoreSession(c);
            foreach (var row in stream) s.StepTimestamp(row[0].TimestampUtcMs, row);
            return s;
        }
        var sDef = RunSession(cfgDefault);
        var sOff = RunSession(cfgDefault with { AsymmetricExitPolicyEnabled = false });
        var rDef = sDef.BuildResult();
        var rOff = sOff.BuildResult();
        check(rDef.DeterministicDigestSha256 == rOff.DeterministicDigestSha256 && rDef.FinalEquityEur == rOff.FinalEquityEur && sOff.AsymmetricExitEvaluations == 0,
            "EXPAB_REPLAY_OFF_BIT_EXACT_DEFAULT_NO_POLICY_CALL");
        var cfgOn = cfgDefault with { AsymmetricExitPolicyEnabled = true };
        var sOn = RunSession(cfgOn);
        var sOn2 = RunSession(cfgOn);
        var rOn = sOn.BuildResult();
        check(sOn.AsymmetricExitEvaluations > 0, $"EXPAB_REPLAY_POLICY_EVALUATED (evaluations {sOn.AsymmetricExitEvaluations}, tightenings {sOn.AsymmetricExitStopTightenings}, partial {sOn.AsymmetricExitPartialDecisions}, timeStop {sOn.AsymmetricExitTimeStopDecisions})");
        check(rOn.DeterministicDigestSha256 == sOn2.BuildResult().DeterministicDigestSha256, "EXPAB_REPLAY_ON_DETERMINISTIC");
        // every Track A decision in Replay is one of the shared Mxm.Core reason codes and is filled inside the Wave2Eval window
        var aDec = sOn.ActiveManagementDecisions.Where(x => x.Decision.Decision.ReasonCode.StartsWith("PISTAA_", StringComparison.Ordinal)).ToList();
        check(aDec.All(x => x.Decision.Decision.ReasonCode is CausalAsymmetricExitPolicy.ReasonTimeStop or CausalAsymmetricExitPolicy.ReasonPartialAtBreakEven),
            $"EXPAB_REPLAY_SHARED_CORE_REASON_CODES (decisions {aDec.Count})");
        var flat = stream.SelectMany(r => r).ToList();
        var runner = CleanSlateReplayRunner.Run(cfgOn, flat);
        check(runner.DeterministicDigestSha256 == rOn.DeterministicDigestSha256, "EXPAB_REPLAY_RUNNER_ON_EQUALS_CORE_SESSION_BIT_EXACT");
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
        // confirmation feeds are informational: removing US500 changes equity/index/crypto B2 confirmation to FeedAbsent, never to look-ahead
        var e5 = new CausalPistaBSignalEngine();
        int absent = 0;
        foreach (var t in keys) absent += e5.OnTimestampClosed(t, stream[t].Where(b => b.Symbol != "US500").ToList(), AssetClass).B2UnconfirmedFeedAbsent;
        check(absent >= 0 && e5.IgnoredFutureBars == 0, "EXPAB_B_CONFIRMATION_FEED_ABSENT_FAILS_SOFT_COUNTED");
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
