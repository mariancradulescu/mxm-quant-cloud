// MXM Gate 1 IA3-M1 (2026-12-24): on R1 adoption live must NOT discard the broker equity peak it observed before a
// cash flow with unknown pre-flow equity; the R2 window gate must read max(live-known peak, re-derived peak).
// Fixtures V0-V4 = internal-audit witness (internal-audit-gate1-late-evidence.md). Synthetic, zero orders, zero I/O.
// Uses only public API that also exists on 0b1af23d so the same file is a discriminating test there.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

static class Gate1Ia3M1Checks
{
    private const decimal Tol = 0.000001m;
    private const decimal OwnerLimit = 0.30m;

    public static void Run(Action<bool, string> check)
    {
        foreach (var v in Variants) Scenario(v, check, null);
    }

    public static int RunVerbose()
    {
        int failures = 0, passes = 0;
        void C(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passes++; else failures++; }
        foreach (var v in Variants)
        {
            try { Scenario(v, C, Console.WriteLine); } catch (Exception ex) { C(false, v.Tag + "_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        }
        Console.WriteLine($"GATE1_IA3_M1 passes={passes} failures={failures}");
        return failures;
    }

    private sealed record Variant(string Tag, bool ObservePeak, bool SwapAtFlow, decimal PeakEq, decimal PeakBid, decimal FinalBal,
        HistoricalTickPoint[] Ticks, CloudBrokerDealRaw CloseDeal);

    private static readonly HistoricalTickPoint[] Ticks360 =
    {
        new(1000L, 1.0939m, 1.0941m), new(1700L, 1.1066m, 1.1068m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m),
        new(3000L, 1.0942m, 1.0944m), new(5000L, 1.0950m, 1.0952m)
    };
    private static readonly HistoricalTickPoint[] Ticks330 =
    {
        new(1000L, 1.0939m, 1.0941m), new(1700L, 1.1033m, 1.1035m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m),
        new(3000L, 1.0942m, 1.0944m), new(4400L, 1.0900m, 1.0902m), new(4500L, 1.0900m, 1.0902m), new(5000L, 1.0905m, 1.0907m)
    };
    private static readonly CloudBrokerDealRaw Close0945 = new(1L, 4500L, "EURUSD", -50.70m, BalanceAfterEur: 349.30m, EntryTimeUtcMs: 1500L,
        EntryPrice: 1.1000m, ClosingPrice: 1.0945m, Direction: 1, VolumeUnits: 10000m, CommissionsEur: -0.70m, SwapEur: 0m);
    private static readonly CloudBrokerDealRaw Close0900 = new(1L, 4500L, "EURUSD", -92.44m, BalanceAfterEur: 307.56m, EntryTimeUtcMs: 1500L,
        EntryPrice: 1.1000m, ClosingPrice: 1.0900m, Direction: 1, VolumeUnits: 10000m, CommissionsEur: -0.70m, SwapEur: 0m);

    private static readonly Variant[] Variants =
    {
        new("V0_noPeak_WC", false, false, 360m, 1.1066m, 349.30m, Ticks360, Close0945),
        new("V1_peak360_WC", true, false, 360m, 1.1066m, 349.30m, Ticks360, Close0945),
        new("V2_peak360_CompleteAtFlow", true, true, 360m, 1.1066m, 349.30m, Ticks360, Close0945),
        new("V3_peak330_WC_close1.0900", true, false, 330m, 1.1033m, 307.56m, Ticks330, Close0900),
        new("V4_peak330_CompleteAtFlow_close1.0900", true, true, 330m, 1.1033m, 307.56m, Ticks330, Close0900),
    };

    private static PreFlowMarketEvidence MarketAt(Variant v, long cap) => new(
        new Dictionary<string, PreFlowQuoteSeries>(StringComparer.Ordinal) { ["EURUSD"] = new("EURUSD", v.Ticks.Where(x => x.TimestampUtcMs <= cap).ToArray(), false) },
        new Dictionary<string, PreFlowConversion>(StringComparer.Ordinal) { ["EURUSD"] = new(PreFlowConversionKind.InverseEurQuote, "EURUSD") },
        ClockToleranceMs: 100L);

    private static Dictionary<string, CloudBarQuote> Bars(long ts, decimal bid = 1.0945m) => new(StringComparer.Ordinal)
    {
        ["EURUSD"] = new CloudBarQuote(TimestampUtcMs: ts, Symbol: "EURUSD", AssetClass: "FX", Factor: "FX_USD", Family: "TREND",
            Bid: bid, Ask: bid + 0.0002m, High: bid + 0.0012m, Low: bid - 0.0010m, EurPerUnitPerPrice: 1.0m,
            MarginPerUnitEur: 0.003m, EntryCostPerUnitEur: 0.0001m, CloseCostPerUnitEur: 0.0001m, AdverseSlippagePrice: 0.0001m,
            GapFractionQ99: 0.002m, CanCrossClose: false, MinVolumeUnits: 100m, VolumeStepUnits: 100m, MaxVolumeUnits: 100000m,
            CostBps: 2.0, ObservedMarketPrice: bid + 0.0001m, MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m),
    };

    private static CloudBrokerOpenPositionRaw Pos(decimal floating, decimal? swap) => new(
        PositionId: "POS-A", Symbol: "EURUSD", Factor: "FX_USD", Family: "TREND", Direction: 1, VolumeUnits: 10000m,
        EntryTimeUtcMs: 1500L, EntryPrice: 1.1000m, StopPrice: 1.0800m, AdverseSlippagePrice: 0.0001m, EurPerUnitPerPrice: 1.0m,
        GapFractionQ99: 0.002m, CanCrossClose: false, EntryCostEur: 0m, CloseCostEur: 0m, MinimumCommissionEur: 0m,
        SwapPerDayPerUnitEur: 0m, MarginEur: 30m, FloatingNetProfitEur: floating, BrokerSwapEur: swap, BrokerCommissionOneWayEur: 0.35m);

    private static CloudBrokerLedgerSnapshot Flat300(long ts) => new("ia3-m1", "EUR", ts, 300m, 300m, 0m, 300m,
        Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
    private static readonly CloudBrokerCashFlowRaw Cf = new(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m);

    private static string F(decimal v) => v == decimal.MaxValue ? "MAX" : v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
    private static string S(CashFlowAdjustedPeakSnapshot s) => $"U={F(s.Units)} DD={F(s.DrawdownFraction)} peak/u={F(s.PeakNavPerUnit)} Floor={F(s.FloorEur)} Hard={F(s.HardLimitFloorEur)} unknown={s.EquityAuthorityUnknown}";

    /// <summary>A side is "protected" w.r.t. the OWNER limit if it either keeps new risk suspended or reports DD >= true worst DD.</summary>
    private static bool AtLeastAsConservative(CashFlowAdjustedPeakSnapshot a, bool aCanOpen, CashFlowAdjustedPeakSnapshot b, bool bCanOpen) =>
        (a.EquityAuthorityUnknown && !aCanOpen) ||
        (!b.EquityAuthorityUnknown && a.DrawdownFraction >= b.DrawdownFraction - Tol && a.FloorEur >= b.FloorEur - 0.01m);

    private static void Scenario(Variant v, Action<bool, string> check, Action<string>? log)
    {
        var tag = "IA3M1_" + v.Tag;
        var live = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        live.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m);
        var obsPeakNav = v.ObservePeak ? v.PeakEq / 300m : 1m;
        if (v.ObservePeak)
        {
            var l0 = Flat300(1700L) with { EquityEur = v.PeakEq, MarginEur = 30m, FreeMarginEur = v.PeakEq - 30m, OpenPositions = [Pos(v.PeakEq - 300m, 0m)] };
            var s0 = live.SynchronizeLiveLedgerDelta(l0, Bars(1700L, v.PeakBid), MarketAt(v, 1700L));
            log?.Invoke($"{tag} t=1700 live: {S(s0.PeakSnapshot)}");
            check(Math.Abs(s0.PeakSnapshot.PeakNavPerUnit - obsPeakNav) <= Tol, tag + "_live_observes_pre_flow_peak");
        }
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, v.SwapAtFlow ? 0m : null)] };
        var s1 = live.SynchronizeLiveLedgerDelta(l1, Bars(2000L), MarketAt(v, 2000L));
        log?.Invoke($"{tag} t=2000 live: {S(s1.PeakSnapshot)}");
        var preFlowDd = 1m - (245m / 300m) / obsPeakNav;

        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var s2 = live.SynchronizeLiveLedgerDelta(l2, Bars(3000L), MarketAt(v, 3000L));
        log?.Invoke($"{tag} t=3000 flow live: {S(s2.PeakSnapshot)} canOpen={s2.CanOpenNewRisk} reason={s2.HaltReason}");
        // IA3-M1 core: the live-known pre-flow peak survives the flow sync (incl. R1 adoption of a suspended re-derivation).
        check(s2.PeakSnapshot.PeakNavPerUnit >= obsPeakNav - Tol, tag + "_flow_sync_keeps_live_pre_flow_peak");

        var l3 = l2 with { CapturedAtUtcMs = 5000L, BalanceEur = v.FinalBal, EquityEur = v.FinalBal, MarginEur = 0m, FreeMarginEur = v.FinalBal,
            OpenPositions = Array.Empty<CloudBrokerOpenPositionRaw>(), ClosedDeals = [v.CloseDeal] };
        var s3 = live.SynchronizeLiveLedgerDelta(l3, Bars(5000L), MarketAt(v, 5000L));
        var rAd = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var r3 = rAd.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L), preFlowEvidence: MarketAt(v, 5000L));
        log?.Invoke($"{tag} t=5000 live:    {S(s3.PeakSnapshot)} canOpen={s3.CanOpenNewRisk} reason={s3.HaltReason} reanchors={live.LateEvidenceReanchorCount} resusp={live.LateEvidenceResuspensionCount}");
        log?.Invoke($"{tag} t=5000 restart: {S(r3.PeakSnapshot)} canOpen={r3.CanOpenNewRisk} reason={r3.HaltReason}");

        // Truth band: pre-flow equity E in native [L, H]; U_true = 300 (E + 100) / E; true peak/unit >= observed.
        var iv = PreCashFlowEquityIntervalBuilder.Build(new BrokerCashFlowTransaction(10L, 2500L, BrokerCashFlowKind.Deposit, 100m, 400m),
            CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(l3, null), MarketAt(v, 5000L));
        var ddTrueMin = decimal.MaxValue;
        foreach (var e in new[] { iv.LowerEur, iv.UpperEur })
        {
            var u = 300m * (e + 100m) / e;
            var ddTrue = 1m - (v.FinalBal / u) / obsPeakNav;
            ddTrueMin = Math.Min(ddTrueMin, ddTrue);
            log?.Invoke($"{tag} TRUTH E_pre={F(e)} U_true={F(u)} NAV@5000={F(v.FinalBal / u)} DD_vs_observed_peak={F(ddTrue)}");
        }
        var liveLiftedBelowLimit = !s3.PeakSnapshot.EquityAuthorityUnknown && s3.PeakSnapshot.DrawdownFraction < OwnerLimit;
        // OWNER-limit safety: live never reports DD < 30% while the true DD vs its own demonstrated peak is >= 30%.
        if (ddTrueMin >= OwnerLimit)
            check(!liveLiftedBelowLimit, tag + "_live_never_lifts_below_limit_when_true_dd_at_or_above_limit");
        // Live keeps at least its observed pre-flow peak whenever its equity authority is known.
        if (!s3.PeakSnapshot.EquityAuthorityUnknown)
            check(s3.PeakSnapshot.PeakNavPerUnit >= obsPeakNav - Tol, tag + "_live_lifted_state_keeps_pre_flow_peak");
        // Live is never less conservative than a restart that lacks intrasession memory.
        check(AtLeastAsConservative(s3.PeakSnapshot, s3.CanOpenNewRisk, r3.PeakSnapshot, r3.CanOpenNewRisk), tag + "_live_at_least_as_conservative_as_restart");

        if (!v.ObservePeak)
        {
            // V0: no live peak above balance => R1/R2/R4 + IA2-M2 parity preserved exactly (anchors add nothing).
            check(s3.PeakSnapshot.EquityAuthorityUnknown == r3.PeakSnapshot.EquityAuthorityUnknown &&
                  Math.Abs(s3.PeakSnapshot.Units - r3.PeakSnapshot.Units) <= Tol &&
                  Math.Abs(s3.PeakSnapshot.DrawdownFraction - r3.PeakSnapshot.DrawdownFraction) <= Tol &&
                  Math.Abs(s3.PeakSnapshot.PeakNavPerUnit - r3.PeakSnapshot.PeakNavPerUnit) <= Tol &&
                  s3.CanOpenNewRisk == r3.CanOpenNewRisk, tag + "_no_peak_live_restart_parity_preserved");
        }
        if (v.Tag.StartsWith("V3", StringComparison.Ordinal))
        {
            check(s3.PeakSnapshot.EquityAuthorityUnknown && !s3.CanOpenNewRisk, tag + "_live_stays_suspended");
            check((s3.HaltReason ?? "").Contains(CashFlowAdjustedPeakEngine.WindowDdAtLimitPrefix, StringComparison.Ordinal), tag + "_refusal_is_window_dd_at_limit");
            check(live.LateEvidenceReanchorCount == 0, tag + "_no_reanchor_counted");
        }
        if (v.Tag.StartsWith("V2", StringComparison.Ordinal))
        {
            // Pre-flow DD already >= limit (31.94%): a cash flow must never erase a known breach.
            check(preFlowDd >= OwnerLimit && !liveLiftedBelowLimit, tag + "_known_breach_not_erased_by_flow");
        }
        if (log is not null && v.ObservePeak)
        {
            // MEASUREMENT ONLY (IA3-i6, no assertion, no policy change): existing restart route with native historical coverage
            // (HistoricalFloatingPeakReconstructor) on the same synthetic ticks. It runs AFTER ReconstructEngine's R2 gate.
            try
            {
                var hiBid = v.Ticks.Max(x => x.Bid); var loBid = v.Ticks.Min(x => x.Bid);
                var cov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal)
                {
                    ["EURUSD"] = new("EURUSD", 0L, new[] { new HistoricalM1Bar(0L, hiBid, loBid, v.Ticks[^1].Bid) }, v.Ticks, FxToEurSymbol: "EURUSD", FxInvert: true),
                };
                var hAd = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
                var h3 = hAd.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L), historicalCoverage: cov,
                    requireHistoricalPeakCoverage: true, preFlowEvidence: MarketAt(v, 5000L));
                log($"{tag} MEASURE restart+historicalCoverage: state={h3.State} {S(h3.PeakSnapshot)} canOpen={h3.CanOpenNewRisk} reason={h3.HaltReason}");
            }
            catch (Exception ex) { log($"{tag} MEASURE restart+historicalCoverage EXCEPTION {ex.GetType().Name}:{ex.Message}"); }
        }
        log?.Invoke($"{tag} SUMMARY preFlowDD={F(preFlowDd)} trueDDmin={F(ddTrueMin)} live(unknown={s3.PeakSnapshot.EquityAuthorityUnknown},DD={F(s3.PeakSnapshot.DrawdownFraction)},Floor={F(s3.PeakSnapshot.FloorEur)}) restart(unknown={r3.PeakSnapshot.EquityAuthorityUnknown},DD={F(r3.PeakSnapshot.DrawdownFraction)},Floor={F(r3.PeakSnapshot.FloorEur)})");
    }
}
