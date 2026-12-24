// MXM Gate 1 late-evidence remedy (2026-12-24): paired native live/restart checks for R1 (live retry), R2 (window worst-case
// DD gate on a native equity lower bound) and R4 (reanchor at evidence time). Synthetic ledgers, zero orders, zero I/O.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

static class Gate1LateEvidenceRemedyChecks
{
    private const decimal Tol = 0.000000001m;

    public static void Run(Action<bool, string> check)
    {
        S1SwapEvidenceAtClose(check);
        S2TickCoverageLater(check);
        S3WindowTroughAtOrAboveLimit(check);
        ControlEvidenceCompleteAtFlow(check);
        WindowLowerBoundMissing(check);
        Ia2M1FloorGuardFailClosedInBand(check);
        Ia2M2WdLaterRestartRefusesSwap(check);
    }

    public static int RunVerbose()
    {
        int failures = 0, passes = 0;
        void C(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passes++; else failures++; }
        var scenarios = new (string, Action<Action<bool, string>>)[]
        {
            ("S1SwapEvidenceAtClose", S1SwapEvidenceAtClose),
            ("S2TickCoverageLater", S2TickCoverageLater),
            ("S3WindowTroughAtOrAboveLimit", S3WindowTroughAtOrAboveLimit),
            ("ControlEvidenceCompleteAtFlow", ControlEvidenceCompleteAtFlow),
            ("WindowLowerBoundMissing", WindowLowerBoundMissing),
            ("Ia2M1FloorGuardFailClosedInBand", Ia2M1FloorGuardFailClosedInBand),
            ("Ia2M2WdLaterRestartRefusesSwap", Ia2M2WdLaterRestartRefusesSwap),
        };
        foreach (var (name, body) in scenarios)
        {
            try { body(C); } catch (Exception ex) { C(false, name + "_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        }
        Console.WriteLine($"GATE1_LATE_EVIDENCE_REMEDY passes={passes} failures={failures}");
        return failures;
    }

    // ---------- fixtures ----------
    private static readonly HistoricalTickPoint[] BaseTicks =
        { new(1000L, 1.0939m, 1.0941m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m), new(5000L, 1.0950m, 1.0952m) };
    private static readonly HistoricalTickPoint[] TroughTicks =
        { new(1000L, 1.0939m, 1.0941m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m), new(4000L, 1.0850m, 1.0852m), new(4400L, 1.0944m, 1.0946m), new(5000L, 1.0950m, 1.0952m) };

    /// <summary>Realistic evidence: only ticks at or before the ledger capture, history declared complete up to the capture (A5).</summary>
    private static PreFlowMarketEvidence MarketAt(long captureTs, IReadOnlyList<HistoricalTickPoint>? ticks = null, long? coverageEnd = null)
    {
        var t = (ticks ?? BaseTicks).Where(x => x.TimestampUtcMs <= (coverageEnd ?? captureTs)).ToArray();
        return new(
            new Dictionary<string, PreFlowQuoteSeries>(StringComparer.Ordinal) { ["EURUSD"] = new("EURUSD", t, false, coverageEnd ?? captureTs) },
            new Dictionary<string, PreFlowConversion>(StringComparer.Ordinal) { ["EURUSD"] = new(PreFlowConversionKind.InverseEurQuote, "EURUSD") },
            ClockToleranceMs: 100L);
    }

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

    private static CloudBrokerLedgerSnapshot Flat300(long ts) => new("gate1-late-remedy-account", "EUR", ts, 300m, 300m, 0m, 300m,
        Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());

    private static readonly CloudBrokerCashFlowRaw Cf = new(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m);
    private static readonly CloudBrokerDealRaw CloseDeal = new(1L, 4500L, "EURUSD", -50.70m, BalanceAfterEur: 349.30m, EntryTimeUtcMs: 1500L,
        EntryPrice: 1.1000m, ClosingPrice: 1.0945m, Direction: 1, VolumeUnits: 10000m, CommissionsEur: -0.70m, SwapEur: 0m);

    private static CleanSlateCloudStatelessAdapter Start()
    {
        var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        a.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m);
        return a;
    }

    private static CloudLedgerSyncResult Sync(CleanSlateCloudStatelessAdapter a, CloudBrokerLedgerSnapshot l, PreFlowMarketEvidence? m)
    {
        var s = a.SynchronizeLiveLedgerDelta(l, Bars(l.CapturedAtUtcMs), m);
        if (s.State != CloudStatelessOperationalState.Operational) throw new InvalidOperationException("live halted: " + s.HaltReason);
        return s;
    }

    private static CloudStartupReconstructionResult Restart(CloudBrokerLedgerSnapshot l, PreFlowMarketEvidence? m)
    {
        var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        // V4 (b)+(c), 2026-12-24: paired restart carries native historical coverage of the pre-flow peak (same synthetic ticks);
        // restart WITHOUT coverage stays suspended (asserted in Gate1Ia3M1Checks, V0-V4).
        var r = a.ReconstructFromBrokerLedger(l, initialBalanceOverrideEur: 300m, currentBars: Bars(l.CapturedAtUtcMs),
            historicalCoverage: Gate1HistoricalCoverageFixture.FromEvidence(m), preFlowEvidence: m);
        if (r.State != CloudStatelessOperationalState.Operational) throw new InvalidOperationException("restart halted: " + r.HaltReason);
        return r;
    }

    private static bool Eq(decimal a, decimal b) => a == b || Math.Abs(a - b) <= Tol;
    private static string F(decimal v) => v == decimal.MaxValue ? "MAX" : v.ToString("G10");
    private static string Fmt(CashFlowAdjustedPeakSnapshot s) =>
        $"U={F(s.Units)} DD={F(s.DrawdownFraction)} peak/u={F(s.PeakNavPerUnit)} Floor={F(s.FloorEur)} Hard={F(s.HardLimitFloorEur)} unknown={s.EquityAuthorityUnknown}";

    /// <summary>Full live/restart identity of every monetary field that drives admission and protections.</summary>
    private static void Parity(Action<bool, string> check, string tag, CloudLedgerSyncResult live, CloudStartupReconstructionResult restart)
    {
        var l = live.PeakSnapshot; var r = restart.PeakSnapshot;
        Console.WriteLine($"  {tag} live:    {Fmt(l)} canOpen={live.CanOpenNewRisk} closeIds={live.FloorGuardCloseIds.Count} reason={live.HaltReason}");
        Console.WriteLine($"  {tag} restart: {Fmt(r)} canOpen={restart.CanOpenNewRisk} closeIds={restart.ImmediateFloorGuardCloseIds.Count}");
        check(Eq(l.Units, r.Units), tag + "_Parity_Units");
        check(Eq(l.DrawdownFraction, r.DrawdownFraction), tag + "_Parity_DD");
        check(Eq(l.PeakNavPerUnit, r.PeakNavPerUnit), tag + "_Parity_PeakNavPerUnit");
        check(Eq(l.FloorEur, r.FloorEur), tag + "_Parity_FloorEur");
        check(Eq(l.HardLimitFloorEur, r.HardLimitFloorEur), tag + "_Parity_HardLimitFloorEur");
        check(l.EquityAuthorityUnknown == r.EquityAuthorityUnknown, tag + "_Parity_EquityAuthorityUnknown");
        check(live.CanOpenNewRisk == restart.CanOpenNewRisk, tag + "_Parity_CanOpenNewRisk");
        check(live.FloorGuardCloseIds.Count == restart.ImmediateFloorGuardCloseIds.Count, tag + "_Parity_ProtectiveCloseCandidate");
        check(string.Equals(live.HaltReason ?? "", restart.HaltReason ?? "", StringComparison.Ordinal), tag + "_Parity_SuspensionReason");
    }

    private static void SuspendedWithProtection(Action<bool, string> check, string tag, CloudLedgerSyncResult s, bool exposureOpen)
    {
        check(!s.CanOpenNewRisk && s.PeakSnapshot.EquityAuthorityUnknown, tag + "_Suspended");
        check(s.PeakSnapshot.FloorEur == decimal.MaxValue && s.PeakSnapshot.HardLimitFloorEur == decimal.MaxValue && s.PeakSnapshot.DrawdownFraction == 1m,
            tag + "_ProtectionsFailClosed");
        if (exposureOpen) check(s.FloorGuardCloseIds.Count > 0, tag + "_ProtectiveCloseCandidateKept");
    }

    // ---------- S1: swap snapshot missing at the flow, deal SwapEur appears only at the close (4500) ----------
    private static void S1SwapEvidenceAtClose(Action<bool, string> check)
    {
        var live = Start();
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, null)] };
        Sync(live, l1, MarketAt(2000L));
        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var s2 = Sync(live, l2, MarketAt(3000L));
        var r2 = Restart(l2, MarketAt(3000L));
        SuspendedWithProtection(check, "LR_S1_AtFlow", s2, exposureOpen: true);
        Parity(check, "LR_S1_AtFlow", s2, r2);
        var l3 = l2 with { CapturedAtUtcMs = 5000L, BalanceEur = 349.30m, EquityEur = 349.30m, MarginEur = 0m, FreeMarginEur = 349.30m,
            OpenPositions = Array.Empty<CloudBrokerOpenPositionRaw>(), ClosedDeals = [CloseDeal] };
        var s3 = Sync(live, l3, MarketAt(5000L));
        var r3 = Restart(l3, MarketAt(5000L));
        check(s3.CanOpenNewRisk && !s3.PeakSnapshot.EquityAuthorityUnknown, "LR_S1_R1_LiveRetryLiftsAfterEvidence");
        check(live.LateEvidenceReanchorCount == 1, "LR_S1_R4_ReanchorAppliedOnceAtFirstSyncAfterEvidence");
        check(r3.CanOpenNewRisk, "LR_S1_RestartLifts");
        check(s3.PeakSnapshot.DrawdownFraction < 0.30m, "LR_S1_DdBelowOwnerLimit");
        Parity(check, "LR_S1_AfterEvidence", s3, r3);
    }

    // ---------- S2: tick coverage spanning the flow not yet available at the live sync (2550) ----------
    private static void S2TickCoverageLater(Action<bool, string> check)
    {
        var live = Start();
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, 0m)] };
        Sync(live, l1, MarketAt(2000L));
        var l2 = l1 with { CapturedAtUtcMs = 2550L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var s2 = Sync(live, l2, MarketAt(2550L));
        var r2 = Restart(l2, MarketAt(2550L));
        SuspendedWithProtection(check, "LR_S2_AtFlow", s2, exposureOpen: true);
        check((s2.HaltReason ?? "").Contains("TICK_COVERAGE_NOT_SPANNING"), "LR_S2_AtFlow_RefusalTickCoverage");
        Parity(check, "LR_S2_AtFlow", s2, r2);
        var l3 = l2 with { CapturedAtUtcMs = 5000L, EquityEur = 349m, FreeMarginEur = 319m, OpenPositions = [Pos(-51m, 0m)] };
        var s3 = Sync(live, l3, MarketAt(5000L));
        var r3 = Restart(l3, MarketAt(5000L));
        check(s3.CanOpenNewRisk && r3.CanOpenNewRisk, "LR_S2_R1_BothLiftAfterCoverage");
        check(live.LateEvidenceReanchorCount == 1, "LR_S2_R4_ReanchorAppliedOnce");
        Parity(check, "LR_S2_AfterEvidence", s3, r3);
    }

    // ---------- S3: same as S1 but the native ticks show a trough at 4000 (bid 1.0850) inside [t_flow, t_e] ----------
    private static void S3WindowTroughAtOrAboveLimit(Action<bool, string> check)
    {
        var live = Start();
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, null)] };
        Sync(live, l1, MarketAt(2000L, TroughTicks));
        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        Sync(live, l2, MarketAt(3000L, TroughTicks));
        var l2b = l2 with { CapturedAtUtcMs = 4000L, EquityEur = 250m, FreeMarginEur = 220m, OpenPositions = [Pos(-150m, null)] };
        var s2b = Sync(live, l2b, MarketAt(4000L, TroughTicks));
        SuspendedWithProtection(check, "LR_S3_InTrough", s2b, exposureOpen: true);
        var l3 = l2 with { CapturedAtUtcMs = 5000L, BalanceEur = 349.30m, EquityEur = 349.30m, MarginEur = 0m, FreeMarginEur = 349.30m,
            OpenPositions = Array.Empty<CloudBrokerOpenPositionRaw>(), ClosedDeals = [CloseDeal] };
        var s3 = Sync(live, l3, MarketAt(5000L, TroughTicks));
        var r3 = Restart(l3, MarketAt(5000L, TroughTicks));
        // the interval itself is demonstrated (evidence complete), but the native window worst-case DD is >= 30%
        var iv = PreCashFlowEquityIntervalBuilder.Build(new BrokerCashFlowTransaction(10L, 2500L, BrokerCashFlowKind.Deposit, 100m, 400m),
            CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(l3, null), MarketAt(5000L, TroughTicks),
            CleanSlateBrokerLedgerBridge.BuildPreFlowBalanceEvents(l3));
        var probe = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "lr-s3-probe", 1000L);
        var ddWin = probe.WindowWorstCaseDrawdownFraction(new BrokerCashFlowTransaction(10L, 2500L, BrokerCashFlowKind.Deposit, 100m, 400m), iv);
        Console.WriteLine($"  LR_S3 interval demonstrated={iv.IsDemonstrated} L={iv.LowerEur:G10} H={iv.UpperEur:G10} t_e={iv.EvidenceTimeUtcMs} Elo={iv.WindowEquityLowerEur:G10} Ehi={iv.WindowEquityUpperEur:G10} ddWin={ddWin:G10}");
        check(iv.IsDemonstrated && iv.IsWindowDemonstrated && ddWin is >= 0.30m, "LR_S3_IntervalDemonstrated_WindowDdAtOrAboveLimit");
        SuspendedWithProtection(check, "LR_S3_Live", s3, exposureOpen: false);
        check(!r3.CanOpenNewRisk && r3.PeakSnapshot.EquityAuthorityUnknown, "LR_S3_RestartStaysSuspended");
        check((s3.HaltReason ?? "").Contains(CashFlowAdjustedPeakEngine.WindowDdAtLimitPrefix), "LR_S3_ReasonWindowDdAtLimit");
        check(live.LateEvidenceReanchorCount == 0, "LR_S3_NoReanchor");
        Parity(check, "LR_S3_AfterEvidence", s3, r3);
    }

    // ---------- control: evidence complete at the flow (swap snapshot + coverage at 3000) ----------
    private static void ControlEvidenceCompleteAtFlow(Action<bool, string> check)
    {
        var live = Start();
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, 0m)] };
        Sync(live, l1, MarketAt(2000L));
        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var s2 = Sync(live, l2, MarketAt(3000L));
        var r2 = Restart(l2, MarketAt(3000L));
        check(s2.CanOpenNewRisk && r2.CanOpenNewRisk, "LR_Control_BothLiftAtFlow");
        check(live.LateEvidenceReanchorCount == 0, "LR_Control_NoRetryNeeded");
        Parity(check, "LR_Control", s2, r2);
    }

    // ---------- missing native lower bound on the window: [L, H] demonstrated, window tick coverage stops before t_e ----------
    private static void WindowLowerBoundMissing(Action<bool, string> check)
    {
        var live = Start();
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, 0m)] };
        Sync(live, l1, MarketAt(2000L));
        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var gap = MarketAt(3000L, coverageEnd: 2600L); // coverage spans t_flow + tol but not t_e = 3000
        var s2 = Sync(live, l2, gap);
        var r2 = Restart(l2, gap);
        var iv = PreCashFlowEquityIntervalBuilder.Build(new BrokerCashFlowTransaction(10L, 2500L, BrokerCashFlowKind.Deposit, 100m, 400m),
            CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(l2, null), gap, CleanSlateBrokerLedgerBridge.BuildPreFlowBalanceEvents(l2));
        Console.WriteLine($"  LR_MissingBound interval demonstrated={iv.IsDemonstrated} window={iv.IsWindowDemonstrated} refusals={iv.WindowRefusalSummary}");
        check(iv.IsDemonstrated && !iv.IsWindowDemonstrated, "LR_MissingBound_IntervalDemonstrated_WindowBoundMissing");
        SuspendedWithProtection(check, "LR_MissingBound_Live", s2, exposureOpen: true);
        check(!r2.CanOpenNewRisk && r2.PeakSnapshot.EquityAuthorityUnknown, "LR_MissingBound_RestartSuspended");
        check((s2.HaltReason ?? "").Contains(CashFlowAdjustedPeakEngine.WindowRefusedPrefix), "LR_MissingBound_ReasonWindowRefused");
        Parity(check, "LR_MissingBound", s2, r2);
        // and the balance events themselves missing -> also suspended (direct builder call without events)
        var ivNoEvents = PreCashFlowEquityIntervalBuilder.Build(new BrokerCashFlowTransaction(10L, 2500L, BrokerCashFlowKind.Deposit, 100m, 400m),
            CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(l2, null), MarketAt(3000L));
        check(ivNoEvents.IsDemonstrated && !ivNoEvents.IsWindowDemonstrated && ivNoEvents.WindowRefusalSummary.Contains("WINDOW_BALANCE_EVENTS_MISSING"),
            "LR_MissingBound_NoBalanceEvents_WindowRefused");
    }
    // ---------- IA2-M1: FloorGuard must be fail-closed while EquityAuthorityUnknown (discriminating band, valid WCL) ----------
    private static CleanSlateExposure ValidHeld() => new(
        "POS-WCL", "EURUSD", "FX_USD", "TREND", CleanSlateExposureKind.Held, 1000m, 1.0945m, 1.0905m, 0.0005m,
        0.9137m, 0m, false, 0m, 0m, 30m, ObservedMarketPrice: 1.0945m);

    private static void Ia2M1FloorGuardFailClosedInBand(Action<bool, string> check)
    {
        var cfg = CleanSlateCloudConfig.CreateLiveOperational().RiskConfig;
        var book = new[] { ValidHeld() };
        // Scenario (auditor W-B geometry): balance 300, last observed equity 290, unobserved move to 240, deposit 100 with
        // Transaction.Equity null -> provisional balance-basis units 400 (peak 400 EUR) vs truth units 425 (peak 425 EUR).
        CashFlowAdjustedPeakEngine Suspended()
        {
            var e = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "ia2-m1", 1000L);
            e.ObserveEquity(290m);
            e.ApplyCashFlowWithUnknownPreEquity(new BrokerCashFlowTransaction(10L, 2500L, BrokerCashFlowKind.Deposit, 100m, 400m),
                CashFlowExposureWitness.UnknownPreEquityReason(10L));
            return e;
        }
        var probe = Suspended();
        check(probe.EquityAuthorityUnknown && Eq(probe.Units, 400m), "IA2M1_Fixture_SuspendedProvisionalUnits400");
        decimal? bandEquity = null;
        for (var eq = 300m; eq <= 420m; eq += 0.5m)
        {
            var truth = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(425m, "truth"), cfg).FloorGuard(eq, book);
            var provisional = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "provisional"), cfg).FloorGuard(eq, book);
            if (truth.Count > 0 && provisional.Count == 0) { bandEquity = eq; break; }
        }
        Console.WriteLine($"  IA2M1 band equity (truth closes, provisional-unit calibration does not) = {bandEquity?.ToString() ?? "NONE"}");
        check(bandEquity.HasValue, "IA2M1_DiscriminatingBandExists_ValidWcl");
        if (!bandEquity.HasValue) return;
        var engine = Suspended();
        var closeIds = new DualModeContinuousRiskAllocator(engine, cfg).FloorGuard(bandEquity.Value, book);
        check(closeIds.Contains("POS-WCL"), "IA2M1_DualModeFloorGuard_ClosesInBandWhileUnknown");
        // control: demonstrated authority (no suspension) keeps the normal calibrated path (does not close above the floor)
        var known = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "ia2-m1-control", 1000L);
        known.ObserveEquity(300m);
        var ctlIds = new DualModeContinuousRiskAllocator(known, cfg).FloorGuard(300m, Array.Empty<CleanSlateExposure>());
        check(!known.EquityAuthorityUnknown && ctlIds.Count == 0, "IA2M1_Control_KnownAuthorityEmptyBookNoClose");
    }

    // ---------- IA2-M2 WD: live demonstrates at the flow; >= 24 h later the swap bracket is no longer derivable ----------
    private static void Ia2M2WdLaterRestartRefusesSwap(Action<bool, string> check)
    {
        var late = 1500L + 86_400_000L + 1000L;
        var ticks = BaseTicks.Concat(new[] { new HistoricalTickPoint(late - 500L, 1.0944m, 1.0946m) }).OrderBy(x => x.TimestampUtcMs).ToArray();
        var live = Start();
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, 0m)] };
        Sync(live, l1, MarketAt(2000L, ticks));
        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var s2 = Sync(live, l2, MarketAt(3000L, ticks));
        var r2 = Restart(l2, MarketAt(3000L, ticks));
        check(s2.CanOpenNewRisk && r2.CanOpenNewRisk, "IA2M2_WD_AtFlow_BothDemonstrated");
        Parity(check, "IA2M2_WD_AtFlow", s2, r2);
        var l4 = l2 with { CapturedAtUtcMs = late, EquityEur = 344.5m, FreeMarginEur = 314.5m, OpenPositions = [Pos(-55.5m, -0.50m)] };
        var s4 = Sync(live, l4, MarketAt(late, ticks));
        var r4 = Restart(l4, MarketAt(late, ticks));
        SuspendedWithProtection(check, "IA2M2_WD_Late_Live", s4, exposureOpen: true);
        check(!r4.CanOpenNewRisk && r4.PeakSnapshot.EquityAuthorityUnknown, "IA2M2_WD_Late_RestartSuspended");
        check((s4.HaltReason ?? "").Contains("SWAP_AT_CASH_FLOW_UNDEMONSTRATED"), "IA2M2_WD_Late_ReasonSwapUndemonstrated");
        check(live.LateEvidenceResuspensionCount == 1, "IA2M2_WD_LiveResuspendedOnce");
        Parity(check, "IA2M2_WD_Late", s4, r4);
    }
}
