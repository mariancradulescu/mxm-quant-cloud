// MXM Gate 1 (2026-12-24) paired native checks: cash-flow with unknown pre-flow equity + false peak on realized deal.
// Uses ONLY public Cloud adapter / ledger surfaces that already exist on main 0e85f67d, so the same file compiles on main
// (where the defect checks FAIL) and on the remediation branch (where they PASS). Synthetic ledgers, zero orders, zero I/O.
#nullable enable
using System;
using System.Collections.Generic;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

static class Gate1CashFlowPeakChecks
{
    private const string Binding = "gate1-cashflow-peak-account";

    public static void Run(Action<bool, string> check)
    {
        LiveCashFlowWithOpenExposure(check);
        LiveCashFlowFlatControl(check);
        LiveCashFlowKnownPreEquityControl(check);
        LiveDealWithOtherOpenPosition(check);
        LiveDealFlatControl(check);
        StartupCashFlowWithOpenExposure(check);
        StartupCashFlowWithUnprovableFlatness(check);
        StartupCashFlowFlatControl(check);
        StartupDealWithOtherOpenPositionParity(check);
    }

    /// <summary>Runs every scenario, printing PASS/FAIL per check; returns the number of failures (exceptions count as failures).</summary>
    public static int RunVerbose()
    {
        var failures = 0;
        var passes = 0;
        void C(bool ok, string name)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (ok) passes++; else failures++;
        }
        var scenarios = new (string Name, Action<Action<bool, string>> Body)[]
        {
            ("LiveCashFlowWithOpenExposure", LiveCashFlowWithOpenExposure),
            ("LiveCashFlowFlatControl", LiveCashFlowFlatControl),
            ("LiveCashFlowKnownPreEquityControl", LiveCashFlowKnownPreEquityControl),
            ("LiveDealWithOtherOpenPosition", LiveDealWithOtherOpenPosition),
            ("LiveDealFlatControl", LiveDealFlatControl),
            ("StartupCashFlowWithOpenExposure", StartupCashFlowWithOpenExposure),
            ("StartupCashFlowWithUnprovableFlatness", StartupCashFlowWithUnprovableFlatness),
            ("StartupCashFlowFlatControl", StartupCashFlowFlatControl),
            ("StartupDealWithOtherOpenPositionParity", StartupDealWithOtherOpenPositionParity),
        };
        foreach (var (name, body) in scenarios)
        {
            try { body(C); }
            catch (Exception ex) { C(false, name + "_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        }
        Console.WriteLine($"GATE1_CASHFLOW_PEAK passes={passes} failures={failures}");
        return failures;
    }

    private static CloudBrokerOpenPositionRaw Pos(string id, string symbol, long entryMs, decimal floatingEur) => new(
        PositionId: id, Symbol: symbol, Factor: "FX_USD", Family: "TREND", Direction: 1, VolumeUnits: 10000m,
        EntryTimeUtcMs: entryMs, EntryPrice: 1.1000m, StopPrice: 1.0800m, AdverseSlippagePrice: 0.0001m,
        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.002m, CanCrossClose: false, EntryCostEur: 0m, CloseCostEur: 0m,
        MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m, MarginEur: 30m, FloatingNetProfitEur: floatingEur);

    private static CloudBarQuote Bar(long ts, string symbol, decimal bid) => new(
        TimestampUtcMs: ts, Symbol: symbol, AssetClass: "FX", Factor: "FX_USD", Family: "TREND",
        Bid: bid, Ask: bid + 0.0002m, High: bid + 0.0012m, Low: bid - 0.0010m, EurPerUnitPerPrice: 1.0m,
        MarginPerUnitEur: 0.003m, EntryCostPerUnitEur: 0.0001m, CloseCostPerUnitEur: 0.0001m, AdverseSlippagePrice: 0.0001m,
        GapFractionQ99: 0.002m, CanCrossClose: false, MinVolumeUnits: 100m, VolumeStepUnits: 100m, MaxVolumeUnits: 100000m,
        CostBps: 2.0, ObservedMarketPrice: bid + 0.0001m, MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m);

    private static Dictionary<string, CloudBarQuote> Bars(long ts, params (string Symbol, decimal Bid)[] q)
    {
        var d = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal);
        foreach (var (s, b) in q) d[s] = Bar(ts, s, b);
        return d;
    }

    private static CloudBrokerLedgerSnapshot Flat300(long ts) => new(
        Binding, "EUR", ts, 300m, 300m, 0m, 300m,
        Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());

    private static CleanSlateCloudStatelessAdapter StartedAt300()
    {
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        adapter.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m);
        return adapter;
    }

    // Defect 1 (live): deposit while a position floats -60 EUR and Transaction.Equity is null.
    private static void LiveCashFlowWithOpenExposure(Action<bool, string> check)
    {
        var adapter = StartedAt300();
        var l1 = Flat300(2000L) with { EquityEur = 240m, MarginEur = 30m, FreeMarginEur = 210m, OpenPositions = [Pos("POS-A", "EURUSD", 1500L, -60m)] };
        var s1 = adapter.SynchronizeLiveLedgerDelta(l1, Bars(2000L, ("EURUSD", 1.0940m)));
        check(s1.CanOpenNewRisk && Math.Abs(s1.PeakSnapshot.DrawdownFraction - 0.20m) < 0.000001m, "G1_CF_Live_PreconditionDd20");
        var l2 = l1 with
        {
            CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 340m, FreeMarginEur = 310m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m)],
        };
        var s2 = adapter.SynchronizeLiveLedgerDelta(l2, Bars(3000L, ("EURUSD", 1.0940m)));
        check(s2.NewCashFlowsApplied == 1, "G1_CF_Live_DepositApplied");
        check(!s2.CanOpenNewRisk && !adapter.CanOpenNewRisk, "G1_CF_Live_OpenExposureUnknownPreEquity_SuspendsNewRisk");
        check(s2.State == CloudStatelessOperationalState.Operational && adapter.PeakEngine is { IsValid: true },
            "G1_CF_Live_ProtectionsStayOperational");
        check(s2.PeakSnapshot.DrawdownFraction >= 0.20m - 0.000001m, "G1_CF_Live_DdNotUnderstatedByInventedZeroFloating");
        check(s2.PeakSnapshot.CumulativeDepositsEur == 100m && s2.PeakSnapshot.CumulativeRealizedPnlEur == 0m,
            "G1_CF_Live_DepositIsNotProfit");
        // Suspension is sticky for the session: a later clean sync must not silently re-enable new risk.
        var l3 = l2 with { CapturedAtUtcMs = 4000L };
        var s3 = adapter.SynchronizeLiveLedgerDelta(l3, Bars(4000L, ("EURUSD", 1.0940m)));
        check(!s3.CanOpenNewRisk, "G1_CF_Live_SuspensionSticky");
    }

    // Control: flat account, Transaction.Equity null -> floating 0 is exact; behaviour unchanged.
    private static void LiveCashFlowFlatControl(Action<bool, string> check)
    {
        var adapter = StartedAt300();
        var l2 = Flat300(3000L) with
        {
            BalanceEur = 400m, EquityEur = 400m, FreeMarginEur = 400m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m)],
        };
        var s2 = adapter.SynchronizeLiveLedgerDelta(l2);
        check(s2.CanOpenNewRisk && s2.PeakSnapshot.DrawdownFraction == 0m && s2.PeakSnapshot.NavPerUnit == 1m,
            "G1_CF_LiveFlat_ZeroFloatingExact_NewRiskAllowed");
    }

    // Control: open exposure but broker pre-flow equity known -> exact, no suspension.
    private static void LiveCashFlowKnownPreEquityControl(Action<bool, string> check)
    {
        var adapter = StartedAt300();
        var l1 = Flat300(2000L) with { EquityEur = 240m, MarginEur = 30m, FreeMarginEur = 210m, OpenPositions = [Pos("POS-A", "EURUSD", 1500L, -60m)] };
        adapter.SynchronizeLiveLedgerDelta(l1, Bars(2000L, ("EURUSD", 1.0940m)));
        var l2 = l1 with
        {
            CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 340m, FreeMarginEur = 310m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m, PreCashFlowEquityEur: 240m)],
        };
        var s2 = adapter.SynchronizeLiveLedgerDelta(l2, Bars(3000L, ("EURUSD", 1.0940m)));
        check(s2.CanOpenNewRisk && Math.Abs(s2.PeakSnapshot.DrawdownFraction - 0.20m) < 0.000001m && s2.PeakSnapshot.Units == 425m,
            "G1_CF_LiveKnownPreEquity_ExactNoSuspension");
    }

    // Defect 2 (live): B closes +20 while A still floats -40; true equity stays 280 (peak must stay 300).
    private static void LiveDealWithOtherOpenPosition(Action<bool, string> check)
    {
        var adapter = StartedAt300();
        var l1 = Flat300(2000L) with
        {
            EquityEur = 280m, MarginEur = 60m, FreeMarginEur = 220m,
            OpenPositions = [Pos("POS-A", "EURUSD", 1500L, -40m), Pos("POS-B", "GBPUSD", 1600L, 20m)],
        };
        adapter.SynchronizeLiveLedgerDelta(l1, Bars(2000L, ("EURUSD", 1.0960m), ("GBPUSD", 1.1020m)));
        var l2 = l1 with
        {
            CapturedAtUtcMs = 3000L, BalanceEur = 320m, EquityEur = 280m, MarginEur = 30m, FreeMarginEur = 250m,
            ClosedDeals = [new CloudBrokerDealRaw(1L, 2500L, "GBPUSD", 20m, BalanceAfterEur: 320m, EntryTimeUtcMs: 1600L,
                EntryPrice: 1.1000m, ClosingPrice: 1.1020m, Direction: 1, VolumeUnits: 10000m)],
            OpenPositions = [Pos("POS-A", "EURUSD", 1500L, -40m)],
        };
        var s2 = adapter.SynchronizeLiveLedgerDelta(l2, Bars(3000L, ("EURUSD", 1.0960m)));
        check(s2.NewDealsApplied == 1 && s2.PeakSnapshot.RealizedBalanceEur == 320m, "G1_Deal_Live_DealApplied");
        check(s2.PeakSnapshot.PeakNavPerUnit == 1m, "G1_Deal_Live_OtherOpen_PeakNeutral");
        check(Math.Abs(s2.PeakSnapshot.DrawdownFraction - (1m - 280m / 300m)) < 0.000001m, "G1_Deal_Live_OtherOpen_TrueDd");
        check(s2.CanOpenNewRisk, "G1_Deal_Live_NoSpuriousSuspension");
    }

    // Control: last open position closes -> floating 0 exact, realized peak legitimately rises.
    private static void LiveDealFlatControl(Action<bool, string> check)
    {
        var adapter = StartedAt300();
        var l1 = Flat300(2000L) with { EquityEur = 320m, MarginEur = 30m, FreeMarginEur = 290m, OpenPositions = [Pos("POS-B", "GBPUSD", 1600L, 20m)] };
        adapter.SynchronizeLiveLedgerDelta(l1, Bars(2000L, ("GBPUSD", 1.1020m)));
        var l2 = l1 with
        {
            CapturedAtUtcMs = 3000L, BalanceEur = 320m, EquityEur = 320m, MarginEur = 0m, FreeMarginEur = 320m,
            ClosedDeals = [new CloudBrokerDealRaw(1L, 2500L, "GBPUSD", 20m, BalanceAfterEur: 320m, EntryTimeUtcMs: 1600L,
                EntryPrice: 1.1000m, ClosingPrice: 1.1020m, Direction: 1, VolumeUnits: 10000m)],
            OpenPositions = Array.Empty<CloudBrokerOpenPositionRaw>(),
        };
        var s2 = adapter.SynchronizeLiveLedgerDelta(l2);
        check(s2.PeakSnapshot.EffectivePeakEquityEur == 320m && s2.PeakSnapshot.DrawdownFraction == 0m && s2.CanOpenNewRisk,
            "G1_Deal_LiveFlat_RealizedPeakRises");
    }

    // Defect 1 (stateless restart): the same history must also suspend new risk after restart (AUTO-01 parity).
    private static void StartupCashFlowWithOpenExposure(Action<bool, string> check)
    {
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var ledger = Flat300(3000L) with
        {
            BalanceEur = 400m, EquityEur = 340m, MarginEur = 30m, FreeMarginEur = 310m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m)],
            OpenPositions = [Pos("POS-A", "EURUSD", 1500L, -60m)],
        };
        var r = adapter.ReconstructFromBrokerLedger(ledger, initialBalanceOverrideEur: 300m, currentBars: Bars(3000L, ("EURUSD", 1.0940m)));
        check(r.State == CloudStatelessOperationalState.Operational && !r.CanOpenNewRisk && !adapter.CanOpenNewRisk,
            "G1_CF_Startup_OpenExposureUnknownPreEquity_SuspendsNewRisk");
    }

    // Defect 1 (restart): a deal without EntryTimeUtcMs closing AFTER the cash flow -> flatness not provable -> unknown exposure.
    private static void StartupCashFlowWithUnprovableFlatness(Action<bool, string> check)
    {
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var ledger = Flat300(3000L) with
        {
            BalanceEur = 390m, EquityEur = 390m, FreeMarginEur = 390m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m)],
            ClosedDeals = [new CloudBrokerDealRaw(1L, 2800L, "EURUSD", -10m, BalanceAfterEur: 390m)],
        };
        var r = adapter.ReconstructFromBrokerLedger(ledger, initialBalanceOverrideEur: 300m);
        check(r.State == CloudStatelessOperationalState.Operational && !r.CanOpenNewRisk,
            "G1_CF_Startup_UnprovableFlatness_FailsClosedOnNewRisk");
    }

    // Control (restart): the only deal (without entry time) closed BEFORE the cash flow -> flat proven -> exact 0.
    private static void StartupCashFlowFlatControl(Action<bool, string> check)
    {
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var ledger = Flat300(3000L) with
        {
            BalanceEur = 390m, EquityEur = 390m, FreeMarginEur = 390m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 390m)],
            ClosedDeals = [new CloudBrokerDealRaw(1L, 2000L, "EURUSD", -10m, BalanceAfterEur: 290m)],
        };
        var r = adapter.ReconstructFromBrokerLedger(ledger, initialBalanceOverrideEur: 300m);
        check(r.State == CloudStatelessOperationalState.Operational && r.CanOpenNewRisk,
            "G1_CF_StartupFlat_ZeroFloatingExact_NewRiskAllowed");
    }

    // Defect 2 (restart): same history as LiveDealWithOtherOpenPosition -> identical peak/DD after restart.
    private static void StartupDealWithOtherOpenPositionParity(Action<bool, string> check)
    {
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var ledger = Flat300(3000L) with
        {
            BalanceEur = 320m, EquityEur = 280m, MarginEur = 30m, FreeMarginEur = 250m,
            ClosedDeals = [new CloudBrokerDealRaw(1L, 2500L, "GBPUSD", 20m, BalanceAfterEur: 320m, EntryTimeUtcMs: 1600L,
                EntryPrice: 1.1000m, ClosingPrice: 1.1020m, Direction: 1, VolumeUnits: 10000m)],
            OpenPositions = [Pos("POS-A", "EURUSD", 1500L, -40m)],
        };
        var r = adapter.ReconstructFromBrokerLedger(ledger, initialBalanceOverrideEur: 300m, currentBars: Bars(3000L, ("EURUSD", 1.0960m)));
        check(r.PeakSnapshot.PeakNavPerUnit == 1m &&
              Math.Abs(r.PeakSnapshot.DrawdownFraction - (1m - 280m / 300m)) < 0.000001m,
            "G1_Deal_Startup_OtherOpen_PeakNeutral_ParityWithLive");
    }
}
