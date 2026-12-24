// MXM Gate 1 IG-M1 / IG-M2 (2026-12-24) paired native checks.
// IG-M1: stateless restart must reproduce the live monetary state (Units, DD, FloorEur, HardLimitFloorEur) after a cash flow
//        whose pre-flow equity is unknown while exposure is open.
// IG-M2: protections during the suspension must never be calibrated on an optimistic provisional DD: floors >= the floors of
//        the true state, DD >= true DD, and FloorGuard closes at least what the true state would close.
// Uses only public surfaces existing on f3ca8328 so the same file compiles there (FAIL) and on the fix branch (PASS).
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

static class Gate1IgM1M2Checks
{
    private const string Binding = "gate1-igm-account";
    private const decimal Tol = 0.000000001m;

    public static void Run(Action<bool, string> check)
    {
        IgM1DepositLiveVsRestart(check);
        IgM1WithdrawalLiveVsRestart(check);
        IgM2DepositUnobservedMove(check);
        IgM2FlatControlUnchanged(check);
    }

    public static int RunVerbose()
    {
        int failures = 0, passes = 0;
        void C(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passes++; else failures++; }
        var scenarios = new (string, Action<Action<bool, string>>)[]
        {
            ("IgM1DepositLiveVsRestart", IgM1DepositLiveVsRestart),
            ("IgM1WithdrawalLiveVsRestart", IgM1WithdrawalLiveVsRestart),
            ("IgM2DepositUnobservedMove", IgM2DepositUnobservedMove),
            ("IgM2FlatControlUnchanged", IgM2FlatControlUnchanged),
        };
        foreach (var (name, body) in scenarios)
        {
            try { body(C); } catch (Exception ex) { C(false, name + "_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        }
        Console.WriteLine($"GATE1_IGM1_IGM2 passes={passes} failures={failures}");
        return failures;
    }

    private static CloudBrokerOpenPositionRaw Pos(string id, long entryMs, decimal floatingEur) => new(
        PositionId: id, Symbol: "EURUSD", Factor: "FX_USD", Family: "TREND", Direction: 1, VolumeUnits: 10000m,
        EntryTimeUtcMs: entryMs, EntryPrice: 1.1000m, StopPrice: 1.0920m, AdverseSlippagePrice: 0.0001m,
        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.002m, CanCrossClose: false, EntryCostEur: 0m, CloseCostEur: 0m,
        MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m, MarginEur: 30m, FloatingNetProfitEur: floatingEur);

    private static Dictionary<string, CloudBarQuote> Bars(long ts, decimal bid) => new(StringComparer.Ordinal)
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

    private static string Fmt(CashFlowAdjustedPeakSnapshot s) =>
        $"U={s.Units:G10} DD={s.DrawdownFraction:G10} Floor={(s.FloorEur == decimal.MaxValue ? "MAX" : s.FloorEur.ToString("G10"))} Hard={(s.HardLimitFloorEur == decimal.MaxValue ? "MAX" : s.HardLimitFloorEur.ToString("G10"))}";

    private static void ParityChecks(Action<bool, string> check, string tag, CashFlowAdjustedPeakSnapshot live, CashFlowAdjustedPeakSnapshot restart)
    {
        Console.WriteLine($"  {tag} live:    {Fmt(live)}");
        Console.WriteLine($"  {tag} restart: {Fmt(restart)}");
        check(Eq(live.Units, restart.Units), $"{tag}_Units_LiveEqualsRestart");
        check(Eq(live.DrawdownFraction, restart.DrawdownFraction), $"{tag}_DD_LiveEqualsRestart");
        check(Eq(live.FloorEur, restart.FloorEur), $"{tag}_FloorEur_LiveEqualsRestart");
        check(Eq(live.HardLimitFloorEur, restart.HardLimitFloorEur), $"{tag}_HardLimitFloorEur_LiveEqualsRestart");
    }

    private static void ConservativeChecks(Action<bool, string> check, string tag, CashFlowAdjustedPeakSnapshot s, CashFlowAdjustedPeakSnapshot truth,
        IReadOnlyList<string> closeIds, IReadOnlyList<string> truthCloseIds)
    {
        Console.WriteLine($"  {tag} state: {Fmt(s)} closeIds={closeIds.Count} | truth: {Fmt(truth)} closeIds={truthCloseIds.Count}");
        check(s.DrawdownFraction + Tol >= truth.DrawdownFraction, $"{tag}_DD_NotBelowTrueDD");
        check(s.FloorEur + Tol >= truth.FloorEur, $"{tag}_FloorEur_NotBelowTrueFloor");
        check(s.HardLimitFloorEur + Tol >= truth.HardLimitFloorEur, $"{tag}_HardLimitFloorEur_NotBelowTrueHardFloor");
        check(truthCloseIds.All(id => closeIds.Contains(id)), $"{tag}_FloorGuard_ClosesAtLeastWhatTruthCloses");
    }

    // W1 (auditor): balance 300, A observed -60, deposit 100 with Transaction.Equity null, equity after 340.
    private static void IgM1DepositLiveVsRestart(Action<bool, string> check)
    {
        var live = StartedAt300();
        var l1 = Flat300(2000L) with { EquityEur = 240m, MarginEur = 30m, FreeMarginEur = 210m, OpenPositions = [Pos("POS-A", 1500L, -60m)] };
        live.SynchronizeLiveLedgerDelta(l1, Bars(2000L, 1.0940m));
        var l2 = l1 with
        {
            CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 340m, FreeMarginEur = 310m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m)],
        };
        var s2 = live.SynchronizeLiveLedgerDelta(l2, Bars(3000L, 1.0940m));
        var restart = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var r = restart.ReconstructFromBrokerLedger(l2, initialBalanceOverrideEur: 300m, currentBars: Bars(3000L, 1.0940m));
        check(!s2.CanOpenNewRisk && !r.CanOpenNewRisk, "IGM1_Deposit_BothSuspended");
        ParityChecks(check, "IGM1_Deposit", s2.PeakSnapshot, r.PeakSnapshot);
        check(Eq(s2.FloorGuardCloseIds.Count, r.ImmediateFloorGuardCloseIds.Count), "IGM1_Deposit_FloorGuardCloseSet_LiveEqualsRestart");
    }

    // W3 (auditor): withdrawal 50 while A floats -60, Transaction.Equity null.
    private static void IgM1WithdrawalLiveVsRestart(Action<bool, string> check)
    {
        var live = StartedAt300();
        var l1 = Flat300(2000L) with { EquityEur = 240m, MarginEur = 30m, FreeMarginEur = 210m, OpenPositions = [Pos("POS-A", 1500L, -60m)] };
        live.SynchronizeLiveLedgerDelta(l1, Bars(2000L, 1.0940m));
        var l2 = l1 with
        {
            CapturedAtUtcMs = 3000L, BalanceEur = 250m, EquityEur = 190m, FreeMarginEur = 160m,
            CashFlows = [new CloudBrokerCashFlowRaw(11L, 2500L, "Withdrawal", -50m, BalanceAfterEur: 250m)],
        };
        var s2 = live.SynchronizeLiveLedgerDelta(l2, Bars(3000L, 1.0940m));
        var restart = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var r = restart.ReconstructFromBrokerLedger(l2, initialBalanceOverrideEur: 300m, currentBars: Bars(3000L, 1.0940m));
        check(!s2.CanOpenNewRisk && !r.CanOpenNewRisk, "IGM1_Withdrawal_BothSuspended");
        ParityChecks(check, "IGM1_Withdrawal", s2.PeakSnapshot, r.PeakSnapshot);
    }

    // W2/W9 (auditor): last observation A -10 (equity 290), A reaches -60 unobserved at the deposit (Equity null), deposit 100.
    // Truth = same history with broker pre-flow equity 240 known. Equity after the flow: 340 then 330 (true DD 20.0% / 22.35%).
    private static void IgM2DepositUnobservedMove(Action<bool, string> check)
    {
        CleanSlateCloudStatelessAdapter Run(decimal? pre, out CloudLedgerSyncResult sA, out CloudLedgerSyncResult sB, out CloudBrokerLedgerSnapshot lB)
        {
            var a = StartedAt300();
            var l1 = Flat300(2000L) with { EquityEur = 290m, MarginEur = 30m, FreeMarginEur = 260m, OpenPositions = [Pos("POS-A", 1500L, -10m)] };
            a.SynchronizeLiveLedgerDelta(l1, Bars(2000L, 1.0990m));
            var l2 = l1 with
            {
                CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 340m, FreeMarginEur = 310m,
                OpenPositions = [Pos("POS-A", 1500L, -60m)],
                CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m, PreCashFlowEquityEur: pre)],
            };
            sA = a.SynchronizeLiveLedgerDelta(l2, Bars(3000L, 1.0940m));
            lB = l2 with { CapturedAtUtcMs = 4000L, EquityEur = 330m, FreeMarginEur = 300m, OpenPositions = [Pos("POS-A", 1500L, -70m)] };
            sB = a.SynchronizeLiveLedgerDelta(lB, Bars(4000L, 1.0930m));
            return a;
        }
        Run(240m, out var tA, out var tB, out _);
        Run(null, out var pA, out var pB, out var lB);
        check(tA.CanOpenNewRisk && !pA.CanOpenNewRisk, "IGM2_Precondition_TruthAdmits_UnknownSuspends");
        ConservativeChecks(check, "IGM2_Live_Eq340", pA.PeakSnapshot, tA.PeakSnapshot, pA.FloorGuardCloseIds, tA.FloorGuardCloseIds);
        ConservativeChecks(check, "IGM2_Live_Eq330", pB.PeakSnapshot, tB.PeakSnapshot, pB.FloorGuardCloseIds, tB.FloorGuardCloseIds);
        var restart = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var r = restart.ReconstructFromBrokerLedger(lB, initialBalanceOverrideEur: 300m, currentBars: Bars(4000L, 1.0930m));
        ConservativeChecks(check, "IGM2_Restart_Eq330", r.PeakSnapshot, tB.PeakSnapshot, r.ImmediateFloorGuardCloseIds, tB.FloorGuardCloseIds);
    }

    // Control: flat account with Equity null -> floating 0 exact; floors and DD are the normal finite values.
    private static void IgM2FlatControlUnchanged(Action<bool, string> check)
    {
        var a = StartedAt300();
        var l2 = Flat300(3000L) with
        {
            BalanceEur = 400m, EquityEur = 400m, FreeMarginEur = 400m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m)],
        };
        var s = a.SynchronizeLiveLedgerDelta(l2);
        check(s.CanOpenNewRisk && s.PeakSnapshot.Units == 400m && s.PeakSnapshot.DrawdownFraction == 0m && Eq(s.PeakSnapshot.FloorEur, 288m) && Eq(s.PeakSnapshot.HardLimitFloorEur, 280m),
            "IGM2_FlatControl_FiniteFloorsUnchanged");
    }
}
