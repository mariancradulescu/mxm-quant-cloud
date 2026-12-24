// MXM Gate 1 (2026-12-24): native pre-flow equity interval [L, H] constructor + paired live/restart checks.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

static class Gate1PreFlowIntervalChecks
{
    private const string Binding = "gate1-interval-account";
    private const decimal Tol = 0.000000001m;

    public static void Run(Action<bool, string> check)
    {
        BuilderUnits(check);
        PairDemonstratedLift(check);
        PairDemonstratedRestartAfterClose(check);
        PairRefusedNoMarketEvidence(check);
        PairRefusedSwapUndemonstrated(check);
        PairDemonstratedButWorstDdAtLimit(check);
    }

    public static int RunVerbose()
    {
        int failures = 0, passes = 0;
        void C(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passes++; else failures++; }
        var scenarios = new (string, Action<Action<bool, string>>)[]
        {
            ("BuilderUnits", BuilderUnits),
            ("PairDemonstratedLift", PairDemonstratedLift),
            ("PairDemonstratedRestartAfterClose", PairDemonstratedRestartAfterClose),
            ("PairRefusedNoMarketEvidence", PairRefusedNoMarketEvidence),
            ("PairRefusedSwapUndemonstrated", PairRefusedSwapUndemonstrated),
            ("PairDemonstratedButWorstDdAtLimit", PairDemonstratedButWorstDdAtLimit),
        };
        foreach (var (name, body) in scenarios)
        {
            try { body(C); } catch (Exception ex) { C(false, name + "_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        }
        Console.WriteLine($"GATE1_PREFLOW_INTERVAL passes={passes} failures={failures}");
        return failures;
    }

    // ---------- fixtures ----------
    private static readonly HistoricalTickPoint[] EurUsdTicks =
    {
        new(1000L, 1.0939m, 1.0941m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m), new(5000L, 1.0950m, 1.0952m),
    };

    private static PreFlowMarketEvidence Market(IReadOnlyList<HistoricalTickPoint>? ticks = null, bool truncated = false, bool withConversion = true) => new(
        new Dictionary<string, PreFlowQuoteSeries>(StringComparer.Ordinal) { ["EURUSD"] = new("EURUSD", ticks ?? EurUsdTicks, truncated) },
        withConversion
            ? new Dictionary<string, PreFlowConversion>(StringComparer.Ordinal) { ["EURUSD"] = new(PreFlowConversionKind.InverseEurQuote, "EURUSD") }
            : new Dictionary<string, PreFlowConversion>(StringComparer.Ordinal),
        ClockToleranceMs: 100L);

    private static PreFlowPositionEvidence Ev(int dir = 1, decimal entry = 1.1000m, long? entryTs = 1500L, long? closeTs = 4500L,
        decimal? comm = 0.70m, decimal? swapAtClose = 0m) => new(
        "P1", "EURUSD", dir, 10000m, entry, entryTs, closeTs, false, comm,
        swapAtClose.HasValue && closeTs.HasValue ? new[] { new PreFlowSwapSnapshot(closeTs.Value, swapAtClose.Value) } : null);

    private static BrokerCashFlowTransaction Dep(decimal amount = 100m, decimal balAfter = 400m) =>
        new(10L, 2500L, BrokerCashFlowKind.Deposit, amount, balAfter);

    private static CloudBrokerOpenPositionRaw Pos(decimal entryPrice, decimal floatingEur, decimal? swap, decimal? commOneWay) => new(
        PositionId: "POS-A", Symbol: "EURUSD", Factor: "FX_USD", Family: "TREND", Direction: 1, VolumeUnits: 10000m,
        EntryTimeUtcMs: 1500L, EntryPrice: entryPrice, StopPrice: 1.0800m, AdverseSlippagePrice: 0.0001m,
        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.002m, CanCrossClose: false, EntryCostEur: 0m, CloseCostEur: 0m,
        MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m, MarginEur: 30m, FloatingNetProfitEur: floatingEur,
        BrokerSwapEur: swap, BrokerCommissionOneWayEur: commOneWay);

    private static Dictionary<string, CloudBarQuote> Bars(long ts, decimal bid = 1.0945m) => new(StringComparer.Ordinal)
    {
        ["EURUSD"] = new CloudBarQuote(
            TimestampUtcMs: ts, Symbol: "EURUSD", AssetClass: "FX", Factor: "FX_USD", Family: "TREND",
            Bid: bid, Ask: bid + 0.0002m, High: bid + 0.0012m, Low: bid - 0.0010m, EurPerUnitPerPrice: 1.0m,
            MarginPerUnitEur: 0.003m, EntryCostPerUnitEur: 0.0001m, CloseCostPerUnitEur: 0.0001m, AdverseSlippagePrice: 0.0001m,
            GapFractionQ99: 0.002m, CanCrossClose: false, MinVolumeUnits: 100m, VolumeStepUnits: 100m, MaxVolumeUnits: 100000m,
            CostBps: 2.0, ObservedMarketPrice: bid + 0.0001m, MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m),
    };

    private static CloudBrokerLedgerSnapshot Flat300(long ts) => new(
        Binding, "EUR", ts, 300m, 300m, 0m, 300m,
        Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());

    private static CleanSlateCloudStatelessAdapter StartedAt300()
    {
        var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        a.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m);
        return a;
    }

    private static bool Eq(decimal a, decimal b) => a == b || Math.Abs(a - b) <= Tol;
    private static string F(decimal v) => v == decimal.MaxValue ? "MAX" : v.ToString("G10");
    private static string Fmt(CashFlowAdjustedPeakSnapshot s) => $"U={F(s.Units)} DD={F(s.DrawdownFraction)} Floor={F(s.FloorEur)} Hard={F(s.HardLimitFloorEur)} unknown={s.EquityAuthorityUnknown}";

    private static void Parity(Action<bool, string> check, string tag, CashFlowAdjustedPeakSnapshot live, CashFlowAdjustedPeakSnapshot restart, bool liveCan, bool restartCan)
    {
        Console.WriteLine($"  {tag} live:    {Fmt(live)} canOpen={liveCan}");
        Console.WriteLine($"  {tag} restart: {Fmt(restart)} canOpen={restartCan}");
        check(Eq(live.Units, restart.Units), tag + "_Units_LiveEqualsRestart");
        check(Eq(live.DrawdownFraction, restart.DrawdownFraction), tag + "_DD_LiveEqualsRestart");
        check(Eq(live.FloorEur, restart.FloorEur), tag + "_FloorEur_LiveEqualsRestart");
        check(Eq(live.HardLimitFloorEur, restart.HardLimitFloorEur), tag + "_HardLimitFloorEur_LiveEqualsRestart");
        check(liveCan == restartCan, tag + "_Admission_LiveEqualsRestart");
    }

    // ---------- builder unit checks ----------
    private static void BuilderUnits(Action<bool, string> check)
    {
        var ok = PreCashFlowEquityIntervalBuilder.Build(Dep(), new[] { Ev() }, Market());
        // bids in [1.0940,1.0941], asks up to 1.0943 -> gross USD [-60,-59]; EUR rate [1/1.0943, 1/1.0940]
        var expLo = 300m + (-60m) / 1.0940m - 0.70m - 0.01m;
        var expHi = 300m + (-59m) / 1.0943m + 0.01m;
        Console.WriteLine($"  builder complete: demonstrated={ok.IsDemonstrated} L={ok.LowerEur:G10} H={ok.UpperEur:G10} expected L={expLo:G10} H={expHi:G10}");
        check(ok.IsDemonstrated && Eq(ok.LowerEur, expLo) && Eq(ok.UpperEur, expHi) && ok.OpenPositionsCovered == 1, "IV_Builder_CompleteEvidence_Demonstrated");

        PreCashFlowEquityInterval R(BrokerCashFlowTransaction cf, IReadOnlyList<PreFlowPositionEvidence>? pos, PreFlowMarketEvidence? m) =>
            PreCashFlowEquityIntervalBuilder.Build(cf, pos, m);
        bool Refused(PreCashFlowEquityInterval r, string code) => !r.IsDemonstrated && r.Refusals.Any(x => x.StartsWith(code, StringComparison.Ordinal));

        check(Refused(R(Dep(), new[] { Ev() }, null), "MARKET_EVIDENCE_MISSING"), "IV_Builder_NoMarket_Refused");
        check(Refused(R(Dep() with { BalanceAfterEur = null }, new[] { Ev() }, Market()), "BALANCE_AFTER_MISSING"), "IV_Builder_NoBalanceAfter_Refused");
        check(Refused(R(Dep(), new[] { Ev() }, Market(EurUsdTicks.Take(2).ToArray())), "TICK_COVERAGE_NOT_SPANNING_CASH_FLOW"), "IV_Builder_TicksNotSpanning_Refused");
        check(Refused(R(Dep(), new[] { Ev() }, Market(EurUsdTicks.Skip(2).ToArray())), "TICK_COVERAGE_NOT_SPANNING_CASH_FLOW"), "IV_Builder_NoTickBeforeFlow_Refused");
        check(Refused(R(Dep(), new[] { Ev() }, Market(truncated: true)), "TICKS_TRUNCATED"), "IV_Builder_TruncatedTicks_Refused");
        check(Refused(R(Dep(), new[] { Ev() }, Market(withConversion: false)), "FX_CONVERSION_MISSING"), "IV_Builder_NoFxConversion_Refused");
        check(Refused(R(Dep(), new[] { Ev(closeTs: 1500L + 86_400_000L) }, Market()), "SWAP_AT_CASH_FLOW_UNDEMONSTRATED"), "IV_Builder_SwapBracketOver24h_Refused");
        check(Refused(R(Dep(), new[] { Ev(swapAtClose: null) }, Market()), "SWAP_AT_CASH_FLOW_UNDEMONSTRATED"), "IV_Builder_NoSwapSnapshot_Refused");
        check(Refused(R(Dep(), new[] { Ev(comm: null) }, Market()), "COMMISSION_MISSING"), "IV_Builder_NoCommission_Refused");
        check(Refused(R(Dep(), new[] { Ev(entryTs: null) }, Market()), "ENTRY_TIME_MISSING"), "IV_Builder_NoEntryTime_Refused");
        check(Refused(R(new BrokerCashFlowTransaction(11L, 2500L, BrokerCashFlowKind.Withdrawal, 260m, 40m), new[] { Ev() }, Market()), "WITHDRAWAL_NOT_BELOW_LOWER_BOUND"),
            "IV_Builder_WithdrawalAboveLowerBound_Refused");
        // closed strictly before the flow -> not part of the exposure at the flow; interval collapses to the realized balance
        var excluded = R(Dep(), new[] { Ev(entryTs: 100L, closeTs: 900L) }, Market());
        check(excluded.IsDemonstrated && excluded.LowerEur == 300m && excluded.UpperEur == 300m && excluded.OpenPositionsCovered == 0, "IV_Builder_ExcludedExposure_BalanceOnly");
        // short uses ask: gross = (1.1 - ask) * 1e4 in [65.7, 66.0] USD (asks 1.0942..1.0943 window, base tick 2000 ask 1.0942)
        var sh = R(Dep(), new[] { Ev(dir: -1) }, Market());
        var shLo = 300m + (1.1000m - 1.0943m) * 10000m / 1.0943m - 0.70m - 0.01m;
        var shHi = 300m + (1.1000m - 1.0942m) * 10000m / 1.0940m + 0.01m;
        check(sh.IsDemonstrated && Eq(sh.LowerEur, shLo) && Eq(sh.UpperEur, shHi), "IV_Builder_ShortUsesAskSide");
        // L <= true equity <= H for a truth inside the evidence (bid 1.0940/ask 1.0942 at 2000, EUR rate 1/1.0941, comm -0.70, swap 0)
        var truth = 300m + (1.0940m - 1.1000m) * 10000m / 1.0941m - 0.70m;
        check(ok.LowerEur <= truth && truth <= ok.UpperEur, "IV_Builder_TruthInsideInterval");
    }

    // ---------- paired live / restart ----------
    private static (CleanSlateCloudStatelessAdapter live, CloudLedgerSyncResult s2, CloudBrokerLedgerSnapshot l2) LiveDeposit(
        PreFlowMarketEvidence? market, decimal entryPrice, decimal floatingBefore, decimal floatingAfter, decimal? swap, decimal? commOneWay)
    {
        var live = StartedAt300();
        var l1 = Flat300(2000L) with { EquityEur = 300m + floatingBefore, MarginEur = 30m, FreeMarginEur = 270m + floatingBefore,
            OpenPositions = [Pos(entryPrice, floatingBefore, swap, commOneWay)] };
        var s1 = live.SynchronizeLiveLedgerDelta(l1, Bars(2000L), market);
        if (s1.State != CloudStatelessOperationalState.Operational) throw new InvalidOperationException("fixture l1 halted: " + s1.HaltReason);
        var l2 = l1 with
        {
            CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 400m + floatingAfter, FreeMarginEur = 370m + floatingAfter,
            OpenPositions = [Pos(entryPrice, floatingAfter, swap, commOneWay)],
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m)],
        };
        var s2 = live.SynchronizeLiveLedgerDelta(l2, Bars(3000L), market);
        if (s2.State != CloudStatelessOperationalState.Operational) throw new InvalidOperationException("fixture l2 halted: " + s2.HaltReason);
        return (live, s2, l2);
    }

    private static CloudStartupReconstructionResult Restart(CloudBrokerLedgerSnapshot l, PreFlowMarketEvidence? market)
    {
        var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        // V4 (b)+(c), 2026-12-24: paired restart carries native historical coverage of the pre-flow peak (same synthetic ticks);
        // restart WITHOUT coverage stays suspended (asserted in Gate1Ia3M1Checks, V0-V4).
        var r = a.ReconstructFromBrokerLedger(l, initialBalanceOverrideEur: 300m, currentBars: Bars(l.CapturedAtUtcMs),
            historicalCoverage: Gate1HistoricalCoverageFixture.FromEvidence(market), preFlowEvidence: market);
        if (r.State != CloudStatelessOperationalState.Operational) throw new InvalidOperationException("restart halted: " + r.HaltReason);
        return r;
    }

    private static void PairDemonstratedLift(Action<bool, string> check)
    {
        var (_, s2, l2) = LiveDeposit(Market(), 1.1000m, -55m, -55m, 0m, 0.35m);
        var r = Restart(l2, Market());
        check(s2.CanOpenNewRisk && !s2.PeakSnapshot.EquityAuthorityUnknown, "IV_Pair_Demonstrated_LiveLiftsSuspension");
        check(r.CanOpenNewRisk && !r.PeakSnapshot.EquityAuthorityUnknown, "IV_Pair_Demonstrated_RestartLiftsSuspension");
        Parity(check, "IV_Pair_Demonstrated", s2.PeakSnapshot, r.PeakSnapshot, s2.CanOpenNewRisk, r.CanOpenNewRisk);
        // worst case: units issued at L must be >= the units of the truth (equity 245 with the same evidence)
        var trueUnits = 300m * (245m + 100m) / 245m;
        check(s2.PeakSnapshot.Units + Tol >= trueUnits && s2.PeakSnapshot.DrawdownFraction < 0.30m, "IV_Pair_Demonstrated_UnitsWorstCase_DdBelowOwnerLimit");
    }

    private static void PairDemonstratedRestartAfterClose(Action<bool, string> check)
    {
        var (live, _, l2) = LiveDeposit(Market(), 1.1000m, -55m, -55m, 0m, 0.35m);
        var deal = new CloudBrokerDealRaw(1L, 4500L, "EURUSD", -50.70m, BalanceAfterEur: 349.30m, EntryTimeUtcMs: 1500L,
            EntryPrice: 1.1000m, ClosingPrice: 1.0945m, Direction: 1, VolumeUnits: 10000m, CommissionsEur: -0.70m, SwapEur: 0m);
        var l3 = l2 with { CapturedAtUtcMs = 5000L, BalanceEur = 349.30m, EquityEur = 349.30m, MarginEur = 0m, FreeMarginEur = 349.30m,
            OpenPositions = Array.Empty<CloudBrokerOpenPositionRaw>(), ClosedDeals = [deal] };
        var s3 = live.SynchronizeLiveLedgerDelta(l3, Bars(5000L), Market());
        var r = Restart(l3, Market());
        Parity(check, "IV_Pair_AfterClose", s3.PeakSnapshot, r.PeakSnapshot, s3.CanOpenNewRisk, r.CanOpenNewRisk);
    }

    private static void PairRefusedNoMarketEvidence(Action<bool, string> check)
    {
        var (_, s2, l2) = LiveDeposit(null, 1.1000m, -55m, -55m, 0m, 0.35m);
        var r = Restart(l2, null);
        check(!s2.CanOpenNewRisk && !r.CanOpenNewRisk, "IV_Pair_NoMarket_BothSuspended");
        check((s2.HaltReason ?? "").Contains("MARKET_EVIDENCE_MISSING") || (live_reason(s2) ?? "").Contains("MARKET_EVIDENCE_MISSING"), "IV_Pair_NoMarket_RefusalReasonRecorded");
        Parity(check, "IV_Pair_NoMarket", s2.PeakSnapshot, r.PeakSnapshot, s2.CanOpenNewRisk, r.CanOpenNewRisk);
        check(s2.PeakSnapshot.FloorEur == decimal.MaxValue && r.PeakSnapshot.FloorEur == decimal.MaxValue, "IV_Pair_NoMarket_ProtectionsFailClosed");
    }

    private static string? live_reason(CloudLedgerSyncResult s) => s.PeakSnapshot.FailureReason;

    private static void PairRefusedSwapUndemonstrated(Action<bool, string> check)
    {
        // open position without broker Position.Swap snapshot -> swap at the flow instant is not demonstrated
        var (_, s2, l2) = LiveDeposit(Market(), 1.1000m, -55m, -55m, null, 0.35m);
        var r = Restart(l2, Market());
        check(!s2.CanOpenNewRisk && !r.CanOpenNewRisk, "IV_Pair_NoSwap_BothSuspended");
        Parity(check, "IV_Pair_NoSwap", s2.PeakSnapshot, r.PeakSnapshot, s2.CanOpenNewRisk, r.CanOpenNewRisk);
    }

    private static void PairDemonstratedButWorstDdAtLimit(Action<bool, string> check)
    {
        // entry 1.1100 -> gross about -146 EUR at the flow: L ~ 153, worst-case DD at the flow ~ 49% >= 30% -> stays suspended
        var (_, s2, l2) = LiveDeposit(Market(), 1.1100m, -146m, -146m, 0m, 0.35m);
        var r = Restart(l2, Market());
        check(!s2.CanOpenNewRisk && !r.CanOpenNewRisk && s2.PeakSnapshot.EquityAuthorityUnknown, "IV_Pair_WorstDdAtLimit_BothStaySuspended");
        Parity(check, "IV_Pair_WorstDdAtLimit", s2.PeakSnapshot, r.PeakSnapshot, s2.CanOpenNewRisk, r.CanOpenNewRisk);
    }
}
