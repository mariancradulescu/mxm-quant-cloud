// MXM Phase 1 Executable Parity & Adversarial Checks for Dual-Mode Cash-Flow Adjusted
// Unitized NAV HWM and Native Clean-Slate Core -> Replay Wiring (MC-23).
// Synthetic / deterministic verification ONLY — ZERO economic profitability claim.
using System;
using System.Collections.Generic;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

public static class CleanSlateDualModeReplayChecks
{
    public static void Run(Action<bool, string> check)
    {
        TestDepositNeutrality(check);
        TestWithdrawalNeutrality(check);
        TestAnyPositiveBalanceOperation(check);
        TestStopRestartStatelessReconstructionParity(check);
        TestHistoricalVsLiveZeroCashFlowParity(check);
        TestCoreEqualsReplayBitExactParity(check);
        TestMidStreamStopRestartReplayParity(check);
        TestFailClosedAdversarialGuards(check);
        TestMai27R1AdversarialRegressionWitnesses(check);
    }

    private static void TestDepositNeutrality(Action<bool, string> check)
    {
        var engine = new CashFlowAdjustedPeakEngine(
            OperationalCapitalMode.LiveOperational, 300m, "TEST_DEPOSIT_NEUTRALITY");

        // Real trading loss of -45 EUR -> Equity = 255 EUR, NAV = 0.85, PeakNAV = 1.0, DD = 15%.
        engine.ApplyRealizedDeal(new BrokerRealizedDeal(1, 1_000, "EURUSD", -45m, BalanceAfterEur: 255m));
        var beforeDeposit = engine.Snapshot();
        check(beforeDeposit.NavPerUnit == 0.85m, "MC23: pre-deposit NAV is 0.85 after -15% loss");
        check(beforeDeposit.DrawdownFraction == 0.15m, "MC23: pre-deposit DD is exactly 15%");

        // Large deposit (+500 EUR) mid-drawdown must NOT erase drawdown or fabricate profit.
        var afterDeposit = engine.ApplyCashFlow(
            new BrokerCashFlowTransaction(10, 2_000, BrokerCashFlowKind.Deposit, 500m, BalanceAfterEur: 755m));
        check(afterDeposit.IsValid, "MC23: state valid after mid-drawdown deposit");
        check(afterDeposit.CurrentEquityEur == 755m, "MC23: equity reflects 255 + 500 = 755 EUR");
        check(afterDeposit.NavPerUnit == beforeDeposit.NavPerUnit, "MC23: deposit leaves NavPerUnit strictly unchanged");
        check(afterDeposit.PeakNavPerUnit == beforeDeposit.PeakNavPerUnit, "MC23: deposit leaves PeakNavPerUnit strictly unchanged");
        check(afterDeposit.DrawdownFraction == 0.15m, "MC23: deposit does NOT erase 15% drawdown or fabricate profit");
        check(afterDeposit.CumulativeDepositsEur == 500m, "MC23: cumulative deposits tracked accurately");

        // EffectivePeak scales proportionally: 755 / 0.85 = 888.235294...; Floor = 0.72 * EffectivePeak = 639.529411...
        var expectedFloorRatio = 0.72m / 0.85m;
        var actualFloorRatio = afterDeposit.FloorEur / afterDeposit.CurrentEquityEur;
        check(Math.Abs(actualFloorRatio - expectedFloorRatio) < 0.000000000001m,
            "MC23: FloorEur scales proportionally with unitized NAV after deposit");
    }

    private static void TestWithdrawalNeutrality(Action<bool, string> check)
    {
        // Case A: Large withdrawal at peak (0% DD) must NOT create drawdown or trigger FloorGuard.
        var peakEngine = new CashFlowAdjustedPeakEngine(
            OperationalCapitalMode.LiveOperational, 300m, "TEST_WITHDRAWAL_PEAK");
        peakEngine.ApplyRealizedDeal(new BrokerRealizedDeal(1, 1_000, "EURUSD", +100m, BalanceAfterEur: 400m));
        var beforeWd = peakEngine.Snapshot();
        check(beforeWd.DrawdownFraction == 0m, "MC23: DD is 0% at peak 400 EUR");

        // Withdraw 250 EUR (62.5% of account!) at peak -> remaining equity 150 EUR.
        var afterWd = peakEngine.ApplyCashFlow(
            new BrokerCashFlowTransaction(20, 2_000, BrokerCashFlowKind.Withdrawal, 250m, BalanceAfterEur: 150m));
        check(afterWd.IsValid, "MC23: valid state after 62.5% peak withdrawal");
        check(afterWd.CurrentEquityEur == 150m, "MC23: equity is 150 EUR after withdrawal");
        check(afterWd.NavPerUnit == beforeWd.NavPerUnit, "MC23: withdrawal leaves NavPerUnit unchanged");
        check(afterWd.PeakNavPerUnit == beforeWd.PeakNavPerUnit, "MC23: withdrawal leaves PeakNavPerUnit unchanged");
        check(afterWd.DrawdownFraction == 0m, "MC23: 62.5% withdrawal does NOT create drawdown");

        // Allocator FloorGuard must NOT close a healthy open exposure solely due to withdrawal.
        var alloc = new DualModeContinuousRiskAllocator(peakEngine);
        var healthyExposure = MakeExposure("H1", "EURUSD", 1000m, 1.1000m, 1.0950m, 1.1000m);
        var toClose = alloc.FloorGuard(150m, new[] { healthyExposure });
        check(toClose.Count == 0, "MC23: FloorGuard NOT falsely triggered after large withdrawal at peak");

        // Case B: Withdrawal mid-drawdown (10% DD) preserves exact 10% DD.
        var midDdEngine = new CashFlowAdjustedPeakEngine(
            OperationalCapitalMode.LiveOperational, 500m, "TEST_WITHDRAWAL_MID_DD");
        midDdEngine.ApplyRealizedDeal(new BrokerRealizedDeal(1, 1_000, "EURUSD", -50m, BalanceAfterEur: 450m));
        check(midDdEngine.DrawdownFraction == 0.10m, "MC23: pre-withdrawal DD is 10%");
        var afterMidWd = midDdEngine.ApplyCashFlow(
            new BrokerCashFlowTransaction(21, 2_000, BrokerCashFlowKind.Withdrawal, 200m, BalanceAfterEur: 250m));
        check(afterMidWd.DrawdownFraction == 0.10m, "MC23: withdrawal mid-drawdown preserves exact 10% DD");
    }

    private static void TestAnyPositiveBalanceOperation(Action<bool, string> check)
    {
        decimal[] balances = { 25m, 150m, 300m, 2500m };
        foreach (var bal in balances)
        {
            // 0 prior trades
            var fresh = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, bal, $"LIVE_{bal}");
            var alloc = new DualModeContinuousRiskAllocator(fresh);
            var cand = MakeCandidate("EURUSD", 1.1000m, 0.0020m, 1.1000m, minVol: 100m, stepVol: 100m, maxVol: 100_000m);
            var dec = alloc.Evaluate(bal, 0m, Array.Empty<CleanSlateExposure>(), cand, new CleanSlateBreakerState(false, 1.0, 10));
            check(fresh.IsValid && alloc.PeakKnown && alloc.PeakEquityEur == bal,
                $"MC23: LiveOperational fresh account valid at {bal} EUR");
            check(dec.Admitted && dec.VolumeUnits >= 100m,
                $"MC23: LiveOperational admits valid trade at {bal} EUR with 0 prior trades");

            // With prior trade history
            var withHistory = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational,
                bal,
                cashFlows: Array.Empty<BrokerCashFlowTransaction>(),
                realizedDeals: new[]
                {
                    new BrokerRealizedDeal(1, 1_000, "EURUSD", bal * 0.05m),
                    new BrokerRealizedDeal(2, 2_000, "EURUSD", -bal * 0.02m),
                },
                currentEquityEur: bal * 1.03m,
                provenance: $"LIVE_HIST_{bal}");
            check(withHistory.IsValid && withHistory.ProcessedDealCount == 2 && withHistory.PeakNavPerUnit == 1.05m,
                $"MC23: LiveOperational works with prior trade history at {bal} EUR");
        }

        // HistoricalQualification strictly rejects non-300 EUR initial balances.
        check(Throws(() => new CashFlowAdjustedPeakEngine(OperationalCapitalMode.HistoricalQualification, 150m, "HQ_BAD")),
            "MC23: HistoricalQualification rejects 150 EUR");
        check(Throws(() => new CashFlowAdjustedPeakEngine(OperationalCapitalMode.HistoricalQualification, 500m, "HQ_BAD")),
            "MC23: HistoricalQualification rejects 500 EUR");
    }

    private static void TestStopRestartStatelessReconstructionParity(Action<bool, string> check)
    {
        var cashFlows = new[]
        {
            new BrokerCashFlowTransaction(101, 2_000, BrokerCashFlowKind.Deposit, 200m),
            new BrokerCashFlowTransaction(102, 4_000, BrokerCashFlowKind.Withdrawal, 120m),
            new BrokerCashFlowTransaction(103, 6_000, BrokerCashFlowKind.Deposit, 50m),
            new BrokerCashFlowTransaction(104, 8_000, BrokerCashFlowKind.Withdrawal, 80m),
        };
        var deals = new[]
        {
            new BrokerRealizedDeal(1, 1_000, "EURUSD", +35m),
            new BrokerRealizedDeal(2, 3_000, "USDJPY", -40m),
            new BrokerRealizedDeal(3, 5_000, "EURUSD", +25m),
            new BrokerRealizedDeal(4, 7_000, "GBPUSD", -15m),
            new BrokerRealizedDeal(5, 9_000, "EURUSD", +18m),
        };

        // Online continuous stepping in chronological order
        var online = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 180m, "PARITY_ONLINE");
        online.ApplyRealizedDeal(deals[0]);
        online.ApplyCashFlow(cashFlows[0]);
        online.ApplyRealizedDeal(deals[1]);
        online.ApplyCashFlow(cashFlows[1]);
        online.ApplyRealizedDeal(deals[2]);
        online.ApplyCashFlow(cashFlows[2]);
        online.ApplyRealizedDeal(deals[3]);
        online.ApplyCashFlow(cashFlows[3]);
        online.ApplyRealizedDeal(deals[4]);
        decimal finalFloatingEquity = online.RealizedBalanceEur - 6.50m;
        online.ObserveEquity(finalFloatingEquity);

        // Stateless reconstruction after simulated stop/restart (ZERO LocalStorage)
        var reconstructed = CashFlowAdjustedPeakEngine.Reconstruct(
            OperationalCapitalMode.LiveOperational,
            180m,
            cashFlows,
            deals,
            finalFloatingEquity,
            "PARITY_RECONSTRUCTED");

        var s1 = online.Snapshot();
        var s2 = reconstructed.Snapshot();
        check(s1.Units == s2.Units, "MC23: stop/restart Units bit-exact parity");
        check(s1.NavPerUnit == s2.NavPerUnit, "MC23: stop/restart NavPerUnit bit-exact parity");
        check(s1.PeakNavPerUnit == s2.PeakNavPerUnit, "MC23: stop/restart PeakNavPerUnit bit-exact parity");
        check(s1.EffectivePeakEquityEur == s2.EffectivePeakEquityEur, "MC23: stop/restart EffectivePeakEquityEur bit-exact parity");
        check(s1.DrawdownFraction == s2.DrawdownFraction, "MC23: stop/restart DrawdownFraction bit-exact parity");
        check(s1.FloorEur == s2.FloorEur, "MC23: stop/restart FloorEur bit-exact parity");
        check(s1.RemainingRiskBudgetEur == s2.RemainingRiskBudgetEur, "MC23: stop/restart RemainingRiskBudgetEur bit-exact parity");
        check(s1.RealizedBalanceEur == s2.RealizedBalanceEur, "MC23: stop/restart RealizedBalanceEur bit-exact parity");
    }

    private static void TestHistoricalVsLiveZeroCashFlowParity(Action<bool, string> check)
    {
        // Allocator direct parity: Wave 2 ReconstructedPeakState.FreshAccount vs Dual-Mode HistoricalQualification vs LiveOperational (300 EUR, 0 cash flows).
        var wave2Alloc = new NativeContinuousRiskAllocator(ReconstructedPeakState.FreshAccount(0, 0, "WAVE2_300"));
        var hqEngine = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.HistoricalQualification, 300m, "HQ_300");
        var liveEngine = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "LIVE_300");
        var hqAlloc = new DualModeContinuousRiskAllocator(hqEngine);
        var liveAlloc = new DualModeContinuousRiskAllocator(liveEngine);

        wave2Alloc.ObserveEquity(315m);
        hqAlloc.ObserveEquity(315m);
        liveAlloc.ObserveEquity(315m);

        check(wave2Alloc.PeakEquityEur == hqAlloc.PeakEquityEur && hqAlloc.PeakEquityEur == liveAlloc.PeakEquityEur && liveAlloc.PeakEquityEur == 315m,
            "MC23: Wave2 == HistoricalQualification == LiveOperational(0 CF) PeakEquityEur bit-exact");
        check(wave2Alloc.FloorEur == hqAlloc.FloorEur && hqAlloc.FloorEur == liveAlloc.FloorEur,
            "MC23: Wave2 == HistoricalQualification == LiveOperational(0 CF) FloorEur bit-exact");

        var cand = MakeCandidate("EURUSD", 1.1000m, 0.0025m, 1.1000m, minVol: 1000m, stepVol: 1000m, maxVol: 100_000m);
        var breaker = new CleanSlateBreakerState(false, 1.0, 12);
        var dW2 = wave2Alloc.Evaluate(308m, 0m, Array.Empty<CleanSlateExposure>(), cand, breaker);
        var dHq = hqAlloc.Evaluate(308m, 0m, Array.Empty<CleanSlateExposure>(), cand, breaker);
        var dLive = liveAlloc.Evaluate(308m, 0m, Array.Empty<CleanSlateExposure>(), cand, breaker);
        check(dW2 == dHq && dHq == dLive,
            "MC23: Wave2 == HistoricalQualification == LiveOperational(0 CF) Evaluate decision bit-exact");

        // Full replay parity at 300 EUR with 0 cash flows
        var bars = BuildDeterministicBars(40);
        var cfgHq = new CleanSlateReplayConfig(OperationalCapitalMode.HistoricalQualification, 300m, "HQ_REPLAY");
        var cfgLive = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "LIVE_REPLAY");
        var resHq = CleanSlateReplayRunner.Run(cfgHq, bars, candidateOverride: PeriodicCandidateSelector);
        var resLive = CleanSlateReplayRunner.Run(cfgLive, bars, candidateOverride: PeriodicCandidateSelector);

        check(resHq.FinalEquityEur == resLive.FinalEquityEur, "MC23: HQ vs Live(300, 0 CF) FinalEquityEur bit-exact");
        check(resHq.MaxDrawdownFraction == resLive.MaxDrawdownFraction, "MC23: HQ vs Live(300, 0 CF) MaxDrawdownFraction bit-exact");
        check(resHq.Hard21EligibleClosedCycles == resLive.Hard21EligibleClosedCycles && resHq.Hard21EligibleClosedCycles > 0,
            "MC23: HQ vs Live(300, 0 CF) Hard21EligibleClosedCycles bit-exact and > 0");
        check(resHq.Decisions.Count == resLive.Decisions.Count && resHq.ClosedCycles.Count == resLive.ClosedCycles.Count,
            "MC23: HQ vs Live(300, 0 CF) decision and cycle counts match");
    }

    private static void TestCoreEqualsReplayBitExactParity(Action<bool, string> check)
    {
        // End-to-end MhTsrEngine + NativeContinuousRiskAllocator + CashFlowAdjustedPeakEngine parity (no override: real MhTsrEngine signals).
        var bars = BuildDeterministicBars(120);
        var cashFlows = new[]
        {
            new BrokerCashFlowTransaction(501, bars[30].TimestampUtcMs, BrokerCashFlowKind.Deposit, 100m),
            new BrokerCashFlowTransaction(502, bars[75].TimestampUtcMs, BrokerCashFlowKind.Withdrawal, 60m),
        };
        var cfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 250m, "CORE_REPLAY_PARITY",
            SignalMode: ExecutiveSignalMode.LegacyMhTsr); // explicit legacy MhTsrEngine opt-in (Track A PR-A2): this check targets real MhTsrEngine signals

        // Run via CleanSlateReplayRunner
        var replayRes = CleanSlateReplayRunner.Run(cfg, bars, scheduledCashFlows: cashFlows);

        // Run directly via Core session step-by-step
        var coreSession = new CleanSlateCoreSession(cfg);
        int cfIdx = 0;
        for (var i = 0; i < bars.Count; i++)
        {
            var b = bars[i];
            List<BrokerCashFlowTransaction>? stepCfs = null;
            while (cfIdx < cashFlows.Length && cashFlows[cfIdx].TimestampUtcMs <= b.TimestampUtcMs)
            {
                stepCfs ??= new List<BrokerCashFlowTransaction>();
                stepCfs.Add(cashFlows[cfIdx++]);
            }
            coreSession.StepTimestamp(b.TimestampUtcMs, new[] { b }, stepCfs);
        }
        var coreRes = coreSession.BuildResult();

        check(coreRes.DeterministicDigestSha256 == replayRes.DeterministicDigestSha256,
            "MC23: Core == Replay bit-exact DeterministicDigestSha256 with real MhTsrEngine & cash flows");
        check(coreRes.FinalPeakSnapshot.NavPerUnit == replayRes.FinalPeakSnapshot.NavPerUnit,
            "MC23: Core == Replay bit-exact NavPerUnit");
        check(coreRes.FinalPeakSnapshot.PeakNavPerUnit == replayRes.FinalPeakSnapshot.PeakNavPerUnit,
            "MC23: Core == Replay bit-exact PeakNavPerUnit");
        check(coreRes.Hard21EligibleClosedCycles == replayRes.Hard21EligibleClosedCycles,
            "MC23: Core == Replay bit-exact Hard21EligibleClosedCycles");
    }

    private static void TestMidStreamStopRestartReplayParity(Action<bool, string> check)
    {
        // Run continuous stream 0..39 vs stopping after bar 19 (flat), reconstructing from broker history, and running 20..39.
        var bars = BuildDeterministicBars(40);
        var cashFlows = new[]
        {
            new BrokerCashFlowTransaction(701, bars[7].TimestampUtcMs, BrokerCashFlowKind.Deposit, 100m),
            new BrokerCashFlowTransaction(702, bars[27].TimestampUtcMs, BrokerCashFlowKind.Withdrawal, 50m),
        };
        var cfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "MIDSTREAM_RESTART");

        // Continuous run
        var full = CleanSlateReplayRunner.Run(cfg, bars, scheduledCashFlows: cashFlows, candidateOverride: FlatAtBar19CandidateSelector);

        // Part 1: bars 0..19 (flat at bar 19)
        var part1Bars = new List<CleanSlateReplayBar>(20);
        for (var i = 0; i < 20; i++) part1Bars.Add(bars[i]);
        var part1Res = CleanSlateReplayRunner.Run(cfg, part1Bars,
            scheduledCashFlows: new[] { cashFlows[0] },
            candidateOverride: FlatAtBar19CandidateSelector);
        check(part1Res.OpenPositionsAtEnd == 0, "MC23: simulated stop point at bar 19 is flat");

        // Part 2: reconstruct fresh CleanSlateCoreSession from broker history (ZERO LocalStorage), warmup MhTsr from bars 0..19, step 20..39
        var restarted = new CleanSlateCoreSession(
            cfg,
            priorCashFlows: new[] { cashFlows[0] },
            priorDeals: part1Res.BrokerRealizedDeals,
            reconstructedCurrentEquityEur: part1Res.FinalEquityEur,
            candidateOverride: FlatAtBar19CandidateSelector);
        restarted.WarmupMhTsrFromBarHistory(part1Bars);
        // Val 1C: deals + current equity alone do not carry the INTRABAR equity peak reached while a position was open in bars 0..19
        // (full run: P = 408.86 at E = 406.97; deals-only restart: P = 406.97). Under the retired 0.40 factor cap both runs happened to
        // floor-step to the same volume; with the room-based re-entry reserve the lower peak sizes 4000 vs 3000. The cBot supplies that
        // intrabar peak from bar history (IA-CP-I2 / IA1285 delivery); the restart here is fed the same evidence, then the current equity.
        restarted.PeakEngine.ObserveEquity(part1Res.FinalPeakSnapshot.EffectivePeakEquityEur);
        restarted.PeakEngine.ObserveEquity(part1Res.FinalEquityEur);
        for (var i = 20; i < bars.Count; i++)
        {
            var b = bars[i];
            IReadOnlyList<BrokerCashFlowTransaction>? stepCfs = b.TimestampUtcMs == cashFlows[1].TimestampUtcMs
                ? new[] { cashFlows[1] }
                : null;
            restarted.StepTimestamp(b.TimestampUtcMs, new[] { b }, stepCfs);
        }
        var part2Res = restarted.BuildResult();

        check(part2Res.FinalEquityEur == full.FinalEquityEur, "MC23: mid-stream restart FinalEquityEur bit-exact parity");
        check(part2Res.FinalPeakSnapshot.NavPerUnit == full.FinalPeakSnapshot.NavPerUnit,
            "MC23: mid-stream restart NavPerUnit bit-exact parity");
        check(part2Res.FinalPeakSnapshot.PeakNavPerUnit == full.FinalPeakSnapshot.PeakNavPerUnit,
            "MC23: mid-stream restart PeakNavPerUnit bit-exact parity");
        check(part2Res.FinalPeakSnapshot.DrawdownFraction == full.FinalPeakSnapshot.DrawdownFraction,
            "MC23: mid-stream restart DrawdownFraction bit-exact parity");
        check(part2Res.FinalPeakSnapshot.FloorEur == full.FinalPeakSnapshot.FloorEur,
            "MC23: mid-stream restart FloorEur bit-exact parity");
    }

    private static void TestFailClosedAdversarialGuards(Action<bool, string> check)
    {
        // 1. Zero / negative initial balance
        check(Throws(() => new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 0m, "ZERO")),
            "MC23: fail-closed on 0 initial balance");
        check(Throws(() => new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, -50m, "NEG")),
            "MC23: fail-closed on negative initial balance");

        // 2. Non-finite double conversion
        check(Throws(() => CashFlowAdjustedPeakEngine.ValidateFiniteDoubleToDecimal(double.NaN, "x")),
            "MC23: fail-closed on NaN double");
        check(Throws(() => CashFlowAdjustedPeakEngine.ValidateFiniteDoubleToDecimal(double.PositiveInfinity, "x")),
            "MC23: fail-closed on +Inf double");
        check(Throws(() => CashFlowAdjustedPeakEngine.ValidatePositiveDoubleToDecimal(0d, "x")),
            "MC23: fail-closed on non-positive double");

        // 3. HistoricalQualification forbids cash flows
        var hq = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.HistoricalQualification, 300m, "HQ_NO_CF");
        check(Throws(() => hq.ApplyCashFlow(new BrokerCashFlowTransaction(1, 1_000, BrokerCashFlowKind.Deposit, 50m))),
            "MC23: HistoricalQualification throws on Deposit");
        check(!hq.IsValid && hq.FloorEur == decimal.MaxValue,
            "MC23: engine permanently fail-closed after rejected cash flow");

        // 4. Out-of-order transactions & deals
        var ooo = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "OOO");
        ooo.ApplyRealizedDeal(new BrokerRealizedDeal(1, 5_000, "EURUSD", 10m));
        check(Throws(() => ooo.ApplyCashFlow(new BrokerCashFlowTransaction(2, 4_000, BrokerCashFlowKind.Deposit, 50m))),
            "MC23: fail-closed on out-of-order cash-flow timestamp");
        check(!ooo.IsValid, "MC23: engine fail-closed after out-of-order event");

        // 5. Withdrawal exceeding or exhausting equity
        var wdEngine = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 100m, "WD_OVER");
        check(Throws(() => wdEngine.ApplyCashFlow(new BrokerCashFlowTransaction(1, 1_000, BrokerCashFlowKind.Withdrawal, 100m))),
            "MC23: fail-closed on withdrawal exhausting equity (100 >= 100)");
        check(!wdEngine.IsValid && wdEngine.FloorEur == decimal.MaxValue,
            "MC23: engine permanently fail-closed after excessive withdrawal");

        // 6. TryReconstructSnapshot non-throwing fail-closed
        var badSnap = CashFlowAdjustedPeakEngine.TryReconstructSnapshot(
            OperationalCapitalMode.LiveOperational, 100m,
            new[] { new BrokerCashFlowTransaction(1, 1_000, BrokerCashFlowKind.Withdrawal, 150m) },
            null, 100m, "TRY_BAD");
        check(!badSnap.IsValid && !string.IsNullOrWhiteSpace(badSnap.FailureReason) && badSnap.FloorEur == decimal.MaxValue,
            "MC23: TryReconstructSnapshot returns explicit fail-closed invalid snapshot");

        // 7. Missing ObservedMarketPrice -> REJECT_MISSING_OBSERVED_MARKET_PRICE
        var missingObsBar = MakeBar(3_600_000L, "EURUSD", 1.1000m, 1.1002m, 1.1010m, 1.0990m, observedMarketPrice: null);
        var missCfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "MISS_OBS");
        var missRes = CleanSlateReplayRunner.Run(missCfg, new[] { missingObsBar },
            candidateOverride: (b, _) => MakeCandidate(b.Symbol, b.Ask, 0.0020m, b.ObservedMarketPrice, 1000m, 1000m, 100_000m));
        check(missRes.Decisions.Count == 1 &&
              !missRes.Decisions[0].Admitted &&
              missRes.Decisions[0].Reason == NativeContinuousRiskAllocator.RejectMissingObservedMarketPrice,
            "MC23: missing ObservedMarketPrice fails closed with REJECT_MISSING_OBSERVED_MARKET_PRICE");

        // 8. DD >= 30% triggers FloorGuard and halts new admissions
        var fgEngine = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "FG_HALT");
        var fgAlloc = new DualModeContinuousRiskAllocator(fgEngine);
        // Drop equity to 209 EUR -> DD = 30.33% >= 30% (and below 216 EUR safety floor)
        var openExp = MakeExposure("FG1", "EURUSD", 1000m, 1.1000m, 1.0950m, 1.1000m);
        var closedIds = fgAlloc.FloorGuard(209m, new[] { openExp });
        check(closedIds.Count == 1 && closedIds[0] == "FG1",
            "MC23: DD >= 30% triggers FloorGuard to close open position");
        check(!fgEngine.IsWithinHardDrawdownLimit,
            "MC23: IsWithinHardDrawdownLimit is false at DD >= 30%");
        var cand = MakeCandidate("EURUSD", 1.1000m, 0.0020m, 1.1000m, 1000m, 1000m, 100_000m);
        var haltDec = fgAlloc.Evaluate(209m, 0m, Array.Empty<CleanSlateExposure>(), cand, new CleanSlateBreakerState(false, 1.0, 10));
        check(!haltDec.Admitted, "MC23: DD >= 30% halts all new admissions");

        // 9. Open position remaining at end of replay is NOT counted as HARD21 eligible closed cycle
        var shortBars = BuildDeterministicBars(3);
        var eowRes = CleanSlateReplayRunner.Run(
            new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "EOW_HARD21"),
            shortBars,
            candidateOverride: (b, _) => b.TimestampUtcMs == shortBars[0].TimestampUtcMs
                ? MakeCandidate(b.Symbol, b.Ask, 0.0050m, b.ObservedMarketPrice, 1000m, 1000m, 100_000m)
                : null);
        check(eowRes.OpenPositionsAtEnd == 1 && eowRes.Hard21EligibleClosedCycles == 0,
            "MC23: unclosed end-of-window position is never counted in Hard21EligibleClosedCycles");
    }

    private static CleanSlateCandidate? PeriodicCandidateSelector(CleanSlateReplayBar bar, MhTsrSignal? sig)
    {
        var barIdx = (int)(bar.TimestampUtcMs / 3_600_000L);
        if (barIdx % 6 != 1) return null;
        return MakeCandidate(bar.Symbol, bar.Ask, 0.0030m, bar.ObservedMarketPrice, 1000m, 1000m, 100_000m);
    }

    private static CleanSlateCandidate? FlatAtBar19CandidateSelector(CleanSlateReplayBar bar, MhTsrSignal? sig)
    {
        var barIdx = (int)(bar.TimestampUtcMs / 3_600_000L);
        if (barIdx != 2 && barIdx != 10 && barIdx != 22 && barIdx != 30) return null;
        return MakeCandidate(bar.Symbol, bar.Ask, 0.0030m, bar.ObservedMarketPrice, 1000m, 1000m, 100_000m);
    }

    private static List<CleanSlateReplayBar> BuildDeterministicBars(int count)
    {
        var list = new List<CleanSlateReplayBar>(count);
        decimal price = 1.1000m;
        for (var i = 0; i < count; i++)
        {
            // Deterministic oscillating trend with modest noise
            var delta = ((i % 7) - 3) * 0.0004m + ((i % 3 == 0) ? 0.0003m : -0.0001m);
            price = Math.Max(1.0200m, price + delta);
            var bid = price;
            var ask = price + 0.0001m;
            var high = ask + 0.0006m;
            var low = bid - 0.0006m;
            list.Add(MakeBar((i + 1L) * 3_600_000L, "EURUSD", bid, ask, high, low, observedMarketPrice: bid));
        }
        return list;
    }


    private static void TestMai27R1AdversarialRegressionWitnesses(Action<bool, string> check)
    {
        // R1-B1 (W2): FloorGuard must fail CLOSED (never fall back to unscaled exposure) on scaling overflow.
        {
            var eng = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 1.00m, "W2_OVERFLOW");
            var alloc = new DualModeContinuousRiskAllocator(eng);
            // effectivePeak = 1.00 EUR -> scale = 300; MarginEur = decimal.MaxValue / 10 overflows MarginEur * 300.
            var overflowExp = new CleanSlateExposure(
                Id: "POS-OVERFLOW",
                Symbol: "EURUSD",
                Factor: "FX_EUR",
                Family: "MH_TSR",
                Kind: CleanSlateExposureKind.Held,
                VolumeUnits: 1m,
                ReferencePrice: 1.00m,
                StopPrice: 0.98m,
                AdverseSlippagePrice: 0.001m,
                EurPerUnitPerPrice: 1.00m,
                GapFractionQ99: 0.02m,
                CanCrossClose: false,
                CloseCostEur: 0.01m,
                EntryCostEur: 0m,
                MarginEur: decimal.MaxValue / 10m,
                ObservedMarketPrice: 1.00m);
            var closed = alloc.FloorGuard(0.73m, new[] { overflowExp });
            check(closed.Count == 1 && closed[0] == "POS-OVERFLOW",
                "MC23 R1-B1 (W2): FloorGuard fails CLOSED and liquidates exposure on scaling overflow");
        }

        // R1-B2 (W1A_EXACT & W1B_PROVEN): ApplyRealizedDeal preserves remaining open floating PnL (no fake peak, no 93.9x fake MaxDD).
        {
            // W1A_EXACT: Close winner (+7.29 EUR) while second open position has -10.96 EUR floating -> true equity 296.33 EUR <= 300.00 EUR.
            var engA = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "W1A_EXACT");
            var snapA = engA.ApplyRealizedDeal(new BrokerRealizedDeal(1, 1_000, "EURUSD", +7.29m), remainingOpenFloatingPnlEur: -10.96m);
            check(snapA.CurrentEquityEur == 296.33m, "MC23 R1-B2 (W1A): CurrentEquityEur includes remaining floating PnL");
            check(snapA.EffectivePeakEquityEur == 300m && snapA.PeakNavPerUnit == 1m,
                "MC23 R1-B2 (W1A): closing winner while another position loses does NOT fabricate HWM peak");

            // W1B_PROVEN: Peak equity 397.50 EUR (300 realized + 97.50 floating on pos B), close small loser (-1.05 EUR) on pos A -> true equity 396.45 EUR, DD = 0.2642% (not 24.79%!).
            var engB = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "W1B_PROVEN");
            engB.ObserveEquity(397.50m);
            var snapB = engB.ApplyRealizedDeal(new BrokerRealizedDeal(1, 1_000, "EURUSD", -1.05m), remainingOpenFloatingPnlEur: +97.50m);
            check(snapB.CurrentEquityEur == 396.45m, "MC23 R1-B2 (W1B): CurrentEquityEur stays 396.45 EUR");
            check(snapB.DrawdownFraction < 0.003m, "MC23 R1-B2 (W1B): DrawdownFraction stays ~0.26% (no 93.9x fake MaxDD)");

            // Multi-symbol replay witness: two simultaneous positions where one closes while the other is still open.
            var multiBars = new[]
            {
                MakeBar(1_000, "EURUSD", 1.1000m, 1.1001m, 1.1010m, 1.0990m, 1.1000m),
                MakeBar(1_000, "GBPUSD", 1.2500m, 1.2501m, 1.2510m, 1.2490m, 1.2500m) with { Factor = "FX_GBP" },
                // Bar 2: EURUSD hits SL (-loss) while GBPUSD rallies strongly (+profit)
                MakeBar(2_000, "EURUSD", 1.0960m, 1.0961m, 1.0970m, 1.0950m, 1.0960m, open: 1.0965m),
                MakeBar(2_000, "GBPUSD", 1.2650m, 1.2651m, 1.2660m, 1.2640m, 1.2650m, open: 1.2650m) with { Factor = "FX_GBP" },
            };
            var multiCfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "W1B_REPLAY");
            var multiRes = CleanSlateReplayRunner.Run(multiCfg, multiBars,
                candidateOverride: (b, _) => b.TimestampUtcMs == 1_000
                    ? MakeCandidate(b.Symbol, b.Ask, 0.0020m, b.ObservedMarketPrice, 1000m, 1000m, 1000m) with { Factor = b.Factor }
                    : null);
            check(multiRes.ClosedCycles.Count == 1 && multiRes.OpenPositionsAtEnd == 1,
                "MC23 R1-B2: multi-symbol replay closes EURUSD SL while GBPUSD stays open");
            check(multiRes.FinalEquityEur > 300m && multiRes.MaxDrawdownFraction < 0.01m,
                "MC23 R1-B2: multi-symbol replay MaxDrawdownFraction not poisoned by realized-only drop");
        }

        // R1-B3 (W3): Canonical same-timestamp tie-breaking (StepTimestamp == Reconstruct bit-exact parity).
        {
            var w3Bars = new[]
            {
                MakeBar(1_000, "EURUSD", 1.1000m, 1.1001m, 1.1010m, 1.0990m, 1.1000m),
                // Bar at t=2000 triggers SL on EURUSD AND has a Deposit +300 EUR at the EXACT same t=2000.
                MakeBar(2_000, "EURUSD", 1.0950m, 1.0951m, 1.0960m, 1.0940m, 1.0950m, open: 1.0955m),
            };
            var w3Cfs = new[]
            {
                new BrokerCashFlowTransaction(901, 2_000, BrokerCashFlowKind.Deposit, 300m),
            };
            var w3Cfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "W3_TIEBREAK");
            var onlineRes = CleanSlateReplayRunner.Run(w3Cfg, w3Bars, scheduledCashFlows: w3Cfs,
                candidateOverride: (b, _) => b.TimestampUtcMs == 1_000
                    ? MakeCandidate(b.Symbol, b.Ask, 0.0020m, b.ObservedMarketPrice, 1000m, 1000m, 1000m)
                    : null);
            var reconEng = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m, w3Cfs, onlineRes.BrokerRealizedDeals,
                onlineRes.FinalEquityEur, "W3_RECON");
            var sOn = onlineRes.FinalPeakSnapshot;
            var sRe = reconEng.Snapshot();
            check(sOn.Units == sRe.Units && sOn.NavPerUnit == sRe.NavPerUnit &&
                  sOn.PeakNavPerUnit == sRe.PeakNavPerUnit && sOn.DrawdownFraction == sRe.DrawdownFraction,
                "MC23 R1-B3 (W3): StepTimestamp == Reconstruct bit-exact parity on equal-timestamp SL + Deposit");
        }

        // R1-B4 (W5): Realistic gap-through StopLoss fill (never above Bar.High for Long or below Bar.Low for Short).
        {
            var gapBars = new[]
            {
                MakeBar(1_000, "EURUSD", 100.0m, 100.0m, 100.5m, 99.5m, 100.0m, open: 100.0m, slippage: 0.10m),
                // Gap down: entire bar [88.0, 90.0] is below StopPrice=98.0!
                MakeBar(2_000, "EURUSD", 89.0m, 89.1m, 90.0m, 88.0m, 89.0m, open: 89.5m, slippage: 0.10m),
            };
            var gapCfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "W5_GAP_SL", EnforceDynamicUniverseGate: false);
            var gapRes = CleanSlateReplayRunner.Run(gapCfg, gapBars,
                candidateOverride: (b, _) => b.TimestampUtcMs == 1_000
                    ? new CleanSlateCandidate(
                        Symbol: b.Symbol, Factor: b.Factor, Family: b.Family, Direction: 1,
                        ReferencePrice: 100.0m, StopDistancePrice: 2.0m, AdverseSlippagePrice: 0.10m,
                        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.02m, CanCrossClose: false,
                        EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
                        ExpectedGrossPerUnitEur: 0.50m, ExpectedCostPerUnitEur: 0.02m,
                        SigmaCyclePerUnitEur: 0.50m, MarginPerUnitEur: 1.0m,
                        MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 1m,
                        ScoreLowerBound: 2.0d, ObservedMarketPrice: 100.0m)
                    : null);
            check(gapRes.ClosedCycles.Count == 1, "MC23 R1-B4 (W5): gap-through stop closed 1 cycle");
            check(gapRes.ClosedCycles[0].ExitPrice <= 90.0m && gapRes.ClosedCycles[0].ExitPrice == 89.40m,
                "MC23 R1-B4 (W5): gap-through Long SL fills at Open-slippage (89.40 <= 90.0 High), never impossible 97.90");
        }

        // R1-M1 (W4): Trailing cash-flow after final bar preserves open floating PnL (no NAV dilution / no false DD).
        {
            var w4Bars = new[]
            {
                MakeBar(1_000, "EURUSD", 1.1000m, 1.1001m, 1.1010m, 1.0990m, 1.1000m),
                MakeBar(2_000, "EURUSD", 1.1150m, 1.1151m, 1.1160m, 1.1140m, 1.1150m),
            };
            var trailingCf = new[]
            {
                new BrokerCashFlowTransaction(951, 3_000, BrokerCashFlowKind.Deposit, 300m),
            };
            var w4Cfg = CleanSlateReplayConfig.CreateSyntheticLegacyTestConfig(OperationalCapitalMode.LiveOperational, 300m, "W4_TRAILING_CF");
            var w4Res = CleanSlateReplayRunner.Run(w4Cfg, w4Bars, scheduledCashFlows: trailingCf,
                candidateOverride: (b, _) => b.TimestampUtcMs == 1_000
                    ? MakeCandidate(b.Symbol, b.Ask, 0.0050m, b.ObservedMarketPrice, 1000m, 1000m, 1000m)
                    : null);
            check(w4Res.OpenPositionsAtEnd == 1, "MC23 R1-M1 (W4): position remains open at trailing cash flow");
            check(w4Res.FinalPeakSnapshot.DrawdownFraction == 0m && w4Res.MaxDrawdownFraction == 0m,
                "MC23 R1-M1 (W4): trailing deposit with open profitable position causes 0% false DD / 0 NAV dilution");
        }

        // R1-M2 (W6): Tiny effectivePeak (1e-27m) fails closed cleanly without uncaught OverflowException.
        {
            var tinyEng = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 1e-27m, "W6_TINY_PEAK");
            var tinyAlloc = new DualModeContinuousRiskAllocator(tinyEng);
            var cand = MakeCandidate("EURUSD", 1.1000m, 0.0020m, 1.1000m, 1000m, 1000m, 100_000m);
            var dec = tinyAlloc.Evaluate(1e-27m, 0m, Array.Empty<CleanSlateExposure>(), cand);
            check(!dec.Admitted && dec.Reason == NativeContinuousRiskAllocator.RejectDegradedBook,
                "MC23 R1-M2 (W6): Evaluate fails closed on 1e-27m scale overflow without throwing");
            var exp = MakeExposure("TINY1", "EURUSD", 1m, 1.1000m, 1.0950m, 1.1000m);
            var fg = tinyAlloc.FloorGuard(1e-27m, new[] { exp });
            check(fg.Count == 1 && fg[0] == "TINY1",
                "MC23 R1-M2 (W6): FloorGuard fails closed and liquidates all exposures on 1e-27m scale overflow");
        }

        // R1-M3: Small account (25 EUR / 50 EUR) rejects negative-NET-edge trades under MinimumCommissionEur & Swap.
        {
            var smallEng = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 50m, "M3_SMALL_MINCOMM");
            var smallAlloc = new DualModeContinuousRiskAllocator(smallEng);
            // Candidate expected gross at 100 units = 100 * 0.0012 = 0.12 EUR; with MinimumCommissionEur = 2.00 EUR, net edge is negative!
            var smallCand = MakeCandidate("EURUSD", 1.1000m, 0.0020m, 1.1000m, 100m, 100m, 100m);
            var decRej = smallAlloc.Evaluate(50m, 0m, Array.Empty<CleanSlateExposure>(), smallCand,
                new CleanSlateBreakerState(false, 1.0, 10), minimumCommissionEur: 2.00m, estimatedSwapPerUnitEur: 0.0001m);
            check(!decRej.Admitted && decRej.Reason == DualModeContinuousRiskAllocator.RejectNoNetEdgeAfterMinCommissionAndSwap,
                "MC23 R1-M3: 50 EUR account rejects trade whose expected gross <= MinimumCommissionEur + Swap");
        }

        // R1-m3: Evaluate calls ObserveEquity consistently even when equityEur <= 0m (fail-closed).
        {
            var negEng = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "M3_NEG_EQ");
            var negAlloc = new DualModeContinuousRiskAllocator(negEng);
            var cand = MakeCandidate("EURUSD", 1.1000m, 0.0020m, 1.1000m, 1000m, 1000m, 100_000m);
            var decNeg = negAlloc.Evaluate(0m, 0m, Array.Empty<CleanSlateExposure>(), cand);
            check(!decNeg.Admitted && !negEng.IsValid && negEng.FloorEur == decimal.MaxValue,
                "MC23 R1-m3: Evaluate(equityEur <= 0m) transitions engine fail-closed consistently with FloorGuard");
        }

        // MAI-28 R2-B1 (A4 witness): Same-timestamp withdrawal at T=2000 triggers post-CF FloorGuard immediately,
        // keeping continuous DD strictly < 30% across T=2000 and T=3000 AND preserving bit-exact Online == Reconstruct parity.
        {
            static CleanSlateReplayBar MakeA4Bar(long ts, decimal bid, decimal ask, decimal high, decimal low, decimal open) =>
                new(
                    TimestampUtcMs: ts,
                    Symbol: "EURUSD",
                    AssetClass: "FX",
                    Factor: "FX_EUR",
                    Family: "MH_TSR",
                    Bid: bid,
                    Ask: ask,
                    High: high,
                    Low: low,
                    EurPerUnitPerPrice: 1.0m,
                    MinVolumeUnits: 8m,
                    VolumeStepUnits: 1m,
                    MaxVolumeUnits: 8m,
                    MarginPerUnitEur: 1.0m,
                    EntryCostPerUnitEur: 0.01m,
                    CloseCostPerUnitEur: 0.01m,
                    AdverseSlippagePrice: 0.05m,
                    GapFractionQ99: 0.00m,
                    CanCrossClose: false,
                    CostBps: 2.0d,
                    ObservedMarketPrice: bid,
                    Open: open);

            static CleanSlateCandidate? A4Candidate(CleanSlateReplayBar b, MhTsrSignal? _) =>
                b.TimestampUtcMs == 1_000
                    ? new CleanSlateCandidate(
                        Symbol: b.Symbol, Factor: b.Factor, Family: b.Family, Direction: 1,
                        ReferencePrice: 100.00m, StopDistancePrice: 2.00m, AdverseSlippagePrice: 0.05m,
                        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.00m, CanCrossClose: false,
                        EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
                        ExpectedGrossPerUnitEur: 0.50m, ExpectedCostPerUnitEur: 0.02m,
                        SigmaCyclePerUnitEur: 0.50m, MarginPerUnitEur: 1.0m,
                        MinVolumeUnits: 8m, VolumeStepUnits: 1m, MaxVolumeUnits: 8m,
                        ScoreLowerBound: 2.0d, ObservedMarketPrice: 100.00m)
                    : null;

            var a4Bar1 = MakeA4Bar(1_000, 100.00m, 100.00m, 100.50m, 99.50m, 100.00m);
            var a4Bar2 = MakeA4Bar(2_000, 100.00m, 100.00m, 100.50m, 99.50m, 100.00m);
            // Bar 3 would hit SL (98.00) with -16.40 EUR loss (41.20% DD!) if FloorGuard failed to fire at T=2000.
            var a4Bar3 = MakeA4Bar(3_000, 97.50m, 97.60m, 99.50m, 97.00m, 97.50m);
            var a4Withdrawal = new BrokerCashFlowTransaction(
                TransactionId: 9001,
                TimestampUtcMs: 2_000,
                Kind: BrokerCashFlowKind.Withdrawal,
                AmountEur: 260m,
                BalanceAfterEur: 40.00m,
                PreCashFlowEquityEur: 299.84m);

            // Step-by-step CoreSession verification at T=1000, T=2000, T=3000.
            var a4Cfg = CleanSlateReplayConfig.CreateSyntheticLegacyTestConfig(OperationalCapitalMode.LiveOperational, 300m, "MAI28_A4_WITNESS");
            var a4Session = new CleanSlateCoreSession(a4Cfg, candidateOverride: A4Candidate);
            a4Session.StepTimestamp(1_000, new[] { a4Bar1 });
            check(a4Session.OpenPositionCount == 1, "MC23 R2-B1 (A4): T=1000 opens LONG vol=8 on 300 EUR account");

            a4Session.StepTimestamp(2_000, new[] { a4Bar2 }, new[] { a4Withdrawal });
            var snapT2000 = a4Session.PeakEngine.Snapshot();
            check(a4Session.OpenPositionCount == 0 && snapT2000.DrawdownFraction < 0.30m && a4Session.MaxDrawdownFraction < 0.30m,
                "MC23 R2-B1 (A4): T=2000 same-timestamp -260 EUR withdrawal immediately fires FloorGuard (open=0, DD<30%)");

            a4Session.StepTimestamp(3_000, new[] { a4Bar3 });
            var a4Res = a4Session.BuildResult();
            check(a4Res.FloorGuardTriggeredCount == 1 && a4Res.OpenPositionsAtEnd == 0 &&
                  a4Res.FinalEquityEur == 39.84m && a4Res.MaxDrawdownFraction < 0.30m &&
                  a4Res.FinalPeakSnapshot.DrawdownFraction < 0.30m,
                "MC23 R2-B1 (A4): T=3000 adverse SL bar stays strictly withinHard30 (eq=39.84, DD=0.05% < 30%)");
            check(a4Res.ClosedCycles.Count == 1 && a4Res.ClosedCycles[0].ExitReason == CleanSlateCoreSession.ExitReasonFloorGuard &&
                  a4Res.BrokerRealizedDeals.Count == 1 && a4Res.BrokerRealizedDeals[0].AfterSameTimestampCashFlows,
                "MC23 R2-B1 (A4): post-CF FloorGuard deal recorded with AfterSameTimestampCashFlows == true");

            // Exact Online == Reconstruct parity check on A4 witness.
            var a4Recon = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational,
                300m,
                new[] { a4Withdrawal },
                a4Res.BrokerRealizedDeals,
                a4Res.FinalEquityEur,
                "MAI28_A4_RECON");
            var sOnA4 = a4Res.FinalPeakSnapshot;
            var sReA4 = a4Recon.Snapshot();
            check(sOnA4.Units == sReA4.Units &&
                  sOnA4.NavPerUnit == sReA4.NavPerUnit &&
                  sOnA4.PeakNavPerUnit == sReA4.PeakNavPerUnit &&
                  sOnA4.EffectivePeakEquityEur == sReA4.EffectivePeakEquityEur &&
                  sOnA4.DrawdownFraction == sReA4.DrawdownFraction &&
                  sOnA4.FloorEur == sReA4.FloorEur &&
                  sOnA4.RealizedBalanceEur == sReA4.RealizedBalanceEur &&
                  sOnA4.DrawdownFraction < 0.30m,
                "MC23 R2-B1 (A4): Online == Reconstruct bit-exact parity (Nav, PeakNav, DD, Floor, WithinHard30)");

            // Direct 3-event same-timestamp causal ordering in Reconstruct:
            // SL deal (-10, false) -> Withdrawal (-260, BalanceAfter=30) -> Post-CF FG deal (-2, true, BalanceAfter=28).
            var triDeals = new[]
            {
                new BrokerRealizedDeal(1, 2_000, "EURUSD", -10m, BalanceAfterEur: 290m, AfterSameTimestampCashFlows: false),
                new BrokerRealizedDeal(2, 2_000, "GBPUSD", -2m, BalanceAfterEur: 28m, AfterSameTimestampCashFlows: true),
            };
            var triCfs = new[]
            {
                new BrokerCashFlowTransaction(9002, 2_000, BrokerCashFlowKind.Withdrawal, 260m, BalanceAfterEur: 30m),
            };
            var triRecon = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m, triCfs, triDeals, 28m, "TRI_SAME_TS");
            check(triRecon.IsValid && triRecon.RealizedBalanceEur == 28m && triRecon.DrawdownFraction < 0.30m,
                "MC23 R2-B1: Reconstruct preserves exact causal deal(false) < cf < deal(true) order and BalanceAfterEur continuity");

            // Fail-closed: deal(false) appearing AFTER deal(true) at equal timestamp throws.
            check(Throws(() => CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m, triCfs,
                new[] { triDeals[1], triDeals[0] }, 28m, "TRI_OOO")),
                "MC23 R2-B1: Reconstruct fails closed if pre-CF deal appears after post-CF deal at equal timestamp");
        }

        // MAI-28 R2-m1: Separate BarsHeld++ loop before StopLoss loop ensures consistent swap accrual across open positions.
        {
            var m1Bars = new[]
            {
                MakeBar(1_000, "EURUSD", 1.1000m, 1.1000m, 1.1010m, 1.0990m, 1.1000m, swapPerDayPerUnitEur: 0.0024m),
                MakeBar(1_000, "GBPUSD", 1.2500m, 1.2500m, 1.2510m, 1.2490m, 1.2500m, swapPerDayPerUnitEur: 0.0024m) with { Factor = "FX_GBP" },
                // At T=2000, GBPUSD (index 1) hits SL while EURUSD (index 0) stays open at flat price.
                // EURUSD must already have BarsHeld == 1 (swap = 1000 * 0.0024 * 1/24 = 0.10 EUR) when GBPUSD closes!
                MakeBar(2_000, "EURUSD", 1.1000m, 1.1000m, 1.1005m, 1.0995m, 1.1000m, open: 1.1000m, swapPerDayPerUnitEur: 0.0024m),
                MakeBar(2_000, "GBPUSD", 1.2460m, 1.2460m, 1.2470m, 1.2450m, 1.2460m, open: 1.2465m, swapPerDayPerUnitEur: 0.0024m) with { Factor = "FX_GBP" },
            };
            var m1Cfg = CleanSlateReplayConfig.CreateSyntheticLegacyTestConfig(OperationalCapitalMode.LiveOperational, 300m, "MAI28_M1_BARSHELD");
            var m1Res = CleanSlateReplayRunner.Run(m1Cfg, m1Bars,
                candidateOverride: (b, _) => b.TimestampUtcMs == 1_000
                    ? MakeCandidate(b.Symbol, b.Ask, 0.0020m, b.ObservedMarketPrice, 1000m, 1000m, 1000m) with { Factor = b.Factor }
                    : null);
            // GBPUSD closed with 1 bar held (swap = 0.10 EUR, comm = 0.10 EUR); EURUSD still open with 1 bar held (swap = 0.10 EUR, comm = 0.10 EUR).
            var expectedGbpNet = (1.2464m - 1.2500m) * 1000m * 0.90m - (0.10m + 0.10m);
            var expectedEurFloat = -(0.10m + 0.10m);
            var expectedFinalEq = 300m + expectedGbpNet + expectedEurFloat;
            check(m1Res.ClosedCycles.Count == 1 && m1Res.OpenPositionsAtEnd == 1 && m1Res.FinalEquityEur == expectedFinalEq,
                "MC23 R2-m1: BarsHeld incremented before StopLoss loop gives exact consistent swap accrual on remaining open positions");
        }

        // MAI-28 R2-m2: Extreme AdverseSlippagePrice clamps StopLoss fillExit strictly > 0 (0.00000001m).
        {
            var m2Bars = new[]
            {
                MakeBar(1_000, "EURUSD", 1.00m, 1.00m, 1.05m, 0.95m, 1.00m, open: 1.00m, slippage: 5.00m),
                MakeBar(2_000, "EURUSD", 0.50m, 0.51m, 0.60m, 0.40m, 0.50m, open: 0.55m, slippage: 5.00m),
            };
            var m2Cfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "MAI28_M2_SLIP_CLAMP", EnforceDynamicUniverseGate: false);
            var m2Res = CleanSlateReplayRunner.Run(m2Cfg, m2Bars,
                candidateOverride: (b, _) => b.TimestampUtcMs == 1_000
                    ? new CleanSlateCandidate(
                        Symbol: b.Symbol, Factor: b.Factor, Family: b.Family, Direction: 1,
                        ReferencePrice: 1.00m, StopDistancePrice: 0.10m, AdverseSlippagePrice: 5.00m,
                        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.00m, CanCrossClose: false,
                        EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
                        ExpectedGrossPerUnitEur: 0.50m, ExpectedCostPerUnitEur: 0.02m,
                        SigmaCyclePerUnitEur: 0.50m, MarginPerUnitEur: 0.10m,
                        MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 1m,
                        ScoreLowerBound: 2.0d, ObservedMarketPrice: 1.00m)
                    : null);
            check(m2Res.ClosedCycles.Count == 1 && m2Res.ClosedCycles[0].ExitPrice == 0.00000001m,
                "MC23 R2-m2: Extreme AdverseSlippagePrice clamps Long SL exit price strictly > 0 (0.00000001m)");
        }

        // MAI-29 R3-B1 Witness 1: PhantomPeakWitness (300 EUR, 2 positions -12.60 EUR each, -250 EUR withdrawal at T=2000,
        // Step 4c FloorGuard closes both simultaneously -> Online == Reconstruct bit-exact, PeakNav == 1.0, DD == 8.40% < 30%).
        {
            static CleanSlateReplayBar MakeR3Bar(
                long ts, string sym, string factor, decimal bid, decimal ask, decimal high, decimal low,
                decimal entryCostPerUnit = 0.01m, decimal closeCostPerUnit = 0.01m, decimal minCommEur = 0m) =>
                new(
                    TimestampUtcMs: ts, Symbol: sym, AssetClass: "INDEX", Factor: factor, Family: "MH_TSR",
                    Bid: bid, Ask: ask, High: high, Low: low,
                    EurPerUnitPerPrice: 1.0m, MinVolumeUnits: 1m, VolumeStepUnits: 1m, MaxVolumeUnits: 100m,
                    MarginPerUnitEur: 1.0m, EntryCostPerUnitEur: entryCostPerUnit, CloseCostPerUnitEur: closeCostPerUnit,
                    AdverseSlippagePrice: 0.05m, GapFractionQ99: 0.00m, CanCrossClose: false,
                    CostBps: 2.0d, ObservedMarketPrice: bid, Open: bid, MinimumCommissionEur: minCommEur);

            CleanSlateCandidate? PhantomCandidate(CleanSlateReplayBar b, MhTsrSignal? _) =>
                b.TimestampUtcMs == 1_000
                    ? new CleanSlateCandidate(
                        Symbol: b.Symbol, Factor: b.Factor, Family: "MH_TSR", Direction: 1,
                        ReferencePrice: 100.00m, StopDistancePrice: 3.00m, AdverseSlippagePrice: 0.05m,
                        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.00m, CanCrossClose: false,
                        EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
                        ExpectedGrossPerUnitEur: 1.00m, ExpectedCostPerUnitEur: 0.02m,
                        SigmaCyclePerUnitEur: 0.50m, MarginPerUnitEur: 1.0m,
                        MinVolumeUnits: 5m, VolumeStepUnits: 1m, MaxVolumeUnits: 5m,
                        ScoreLowerBound: 2.0d, ObservedMarketPrice: 100.00m)
                    : null;

            var pwWithdrawal = new BrokerCashFlowTransaction(
                TransactionId: 9101, TimestampUtcMs: 2_000, Kind: BrokerCashFlowKind.Withdrawal,
                AmountEur: 250m, BalanceAfterEur: 50.00m, PreCashFlowEquityEur: 274.80m);

            var pwSession = new CleanSlateCoreSession(
                new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 300m, "MAI29_PHANTOM_PEAK", EnforceDynamicUniverseGate: false),
                candidateOverride: PhantomCandidate);
            pwSession.StepTimestamp(1_000, new[]
            {
                // Val 1C: factors INDEX_F1/INDEX_F2 (index 2.5% gap floor, was the unknown 3%) so that two 5-unit positions still fit
                // above F + R (3 x 27.85 <= 84); the -12.60 EUR loss per position and the FloorGuard path are unchanged.
                MakeR3Bar(1_000, "SYM_A", "INDEX_F1", 100.00m, 100.00m, 100.50m, 99.50m),
                MakeR3Bar(1_000, "SYM_B", "INDEX_F2", 100.00m, 100.00m, 100.50m, 99.50m),
            });
            pwSession.StepTimestamp(2_000, new[]
            {
                MakeR3Bar(2_000, "SYM_A", "INDEX_F1", 97.50m, 97.50m, 99.00m, 97.20m),
                MakeR3Bar(2_000, "SYM_B", "INDEX_F2", 97.50m, 97.50m, 99.00m, 97.20m),
            }, new[] { pwWithdrawal });

            var pwRes = pwSession.BuildResult();
            var pwOn = pwRes.FinalPeakSnapshot;
            var pwRecon = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m,
                new[] { pwWithdrawal }, pwRes.BrokerRealizedDeals, pwRes.FinalEquityEur, "MAI29_PHANTOM_RECON").Snapshot();

            check(pwRes.ClosedCycles.Count == 2 && pwRes.OpenPositionsAtEnd == 0 &&
                  pwRes.BrokerRealizedDeals.Count == 2 &&
                  pwRes.BrokerRealizedDeals[0].AfterSameTimestampCashFlows &&
                  pwRes.BrokerRealizedDeals[1].AfterSameTimestampCashFlows,
                "MC23 R3-B1 (PhantomPeakWitness): Step 4c FloorGuard closes both positions simultaneously with AfterSameTimestampCashFlows == true");
            check(pwOn.CurrentEquityEur == 24.80m && pwOn.PeakNavPerUnit == 1.0m &&
                  pwOn.DrawdownFraction == 0.084m && pwOn.DrawdownFraction < 0.30m &&
                  pwOn.FloorEur < pwOn.CurrentEquityEur,
                "MC23 R3-B1 (PhantomPeakWitness): Online has PeakNav == 1.0, DD == 8.40% < 30%, Floor < Equity");
            check(pwRecon.Units == pwOn.Units &&
                  pwRecon.NavPerUnit == pwOn.NavPerUnit &&
                  pwRecon.PeakNavPerUnit == 1.0m &&
                  pwRecon.PeakNavPerUnit == pwOn.PeakNavPerUnit &&
                  pwRecon.EffectivePeakEquityEur == pwOn.EffectivePeakEquityEur &&
                  pwRecon.DrawdownFraction == pwOn.DrawdownFraction &&
                  pwRecon.DrawdownFraction < 0.30m &&
                  pwRecon.FloorEur == pwOn.FloorEur &&
                  pwRecon.RealizedBalanceEur == pwOn.RealizedBalanceEur &&
                  pwRecon.CurrentEquityEur == pwOn.CurrentEquityEur,
                "MC23 R3-B1 (PhantomPeakWitness): Reconstruct matches Online bit-exact (zero phantom peak, DD == 8.40% < 30%, Floor == 19.4934)");

            // Sequential BalanceAfterEur continuity inside simultaneous batch is validated per deal (valid passes, mismatch fails closed).
            var pwDealsWithBal = new[]
            {
                pwRes.BrokerRealizedDeals[0] with { BalanceAfterEur = 37.40m },
                pwRes.BrokerRealizedDeals[1] with { BalanceAfterEur = 24.80m },
            };
            var pwReconBal = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m,
                new[] { pwWithdrawal }, pwDealsWithBal, 24.80m, "MAI29_PHANTOM_BAL").Snapshot();
            check(pwReconBal.IsValid && pwReconBal.PeakNavPerUnit == 1.0m && pwReconBal.DrawdownFraction == 0.084m,
                "MC23 R3-B1: Reconstruct validates sequential BalanceAfterEur continuity inside simultaneous batch");

            var pwDealsBadBal = new[]
            {
                pwRes.BrokerRealizedDeals[0] with { BalanceAfterEur = 39.00m },
                pwRes.BrokerRealizedDeals[1] with { BalanceAfterEur = 24.80m },
            };
            check(Throws(() => CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m,
                new[] { pwWithdrawal }, pwDealsBadBal, 24.80m, "MAI29_PHANTOM_BADBAL")),
                "MC23 R3-B1: Reconstruct fails closed on BalanceAfterEur mismatch on individual deal inside simultaneous batch");

            // MAI-29 R3-B1 Witness 2: C5D_PartialFG_HighMinComm (minComm = 4.00 EUR per side, flat price, -250 EUR withdrawal).
            // Val 1C (R3 v3 §6B): the pre-Val 1C state (two 5-unit min lots, stop 3.00, unknown 3% gap floor, 4.00 + 4.00 min commission,
            // partially FloorGuard-closed by 16 EUR of costs) is UNREACHABLE through admission: a FloorGuard trip on flat prices needs
            // sum WCL > E_after_costs - F = 68, while admitting the second lot needs WCL_1 + WCL_2 <= 84 - R with R = WCL_min (= WCL_2).
            // The second min lot is now refused by the re-entry reserve (min-commission post-check). The witness keeps its subject -
            // Online == Reconstruct bit-exact with per-side minimum commission and a same-timestamp withdrawal - on the reachable
            // one-position book; the withdrawal carries the broker balance/equity observed after the flat bar.
            CleanSlateCandidate? C5dCandidate(CleanSlateReplayBar b, MhTsrSignal? _) =>
                b.TimestampUtcMs == 1_000
                    ? new CleanSlateCandidate(
                        Symbol: b.Symbol, Factor: b.Factor, Family: "MH_TSR", Direction: 1,
                        ReferencePrice: 100.00m, StopDistancePrice: 3.00m, AdverseSlippagePrice: 0.05m,
                        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.00m, CanCrossClose: false,
                        EntryCostPerUnitEur: 0.01m, CloseCostPerUnitEur: 0.01m,
                        ExpectedGrossPerUnitEur: 2.00m, ExpectedCostPerUnitEur: 0.02m,
                        SigmaCyclePerUnitEur: 0.50m, MarginPerUnitEur: 1.0m,
                        MinVolumeUnits: 5m, VolumeStepUnits: 1m, MaxVolumeUnits: 5m,
                        ScoreLowerBound: 2.0d, ObservedMarketPrice: 100.00m)
                    : null;

            var c5dSession = new CleanSlateCoreSession(
                CleanSlateReplayConfig.CreateSyntheticLegacyTestConfig(OperationalCapitalMode.LiveOperational, 300m, "MAI29_C5D_MINCOMM"),
                candidateOverride: C5dCandidate);
            c5dSession.StepTimestamp(1_000, new[]
            {
                MakeR3Bar(1_000, "SYM_A", "F1", 100.00m, 100.00m, 100.50m, 99.50m, minCommEur: 4.00m),
                MakeR3Bar(1_000, "SYM_B", "F2", 100.00m, 100.00m, 100.50m, 99.50m, minCommEur: 4.00m),
            });
            var c5dDec = c5dSession.BuildResult().Decisions;
            check(c5dDec.Count == 2 && c5dDec[0].Admitted && !c5dDec[1].Admitted &&
                  (c5dDec[1].Reason == NativeContinuousRiskAllocator.RejectReentryReserve ||
                   c5dDec[1].Reason == DualModeContinuousRiskAllocator.RejectMinCommissionBreachesReentryReserve),
                $"MC23 R3-B1 (C5D, Val 1C): the second 5-unit min lot with 2 x 4.00 min commission is refused by the re-entry reserve ({string.Join(",", c5dDec.Select(d => d.Symbol + ":" + d.Reason))})");
            c5dSession.StepTimestamp(2_000, new[]
            {
                MakeR3Bar(2_000, "SYM_A", "F1", 100.00m, 100.00m, 100.50m, 99.50m, minCommEur: 4.00m),
                MakeR3Bar(2_000, "SYM_B", "F2", 100.00m, 100.00m, 100.50m, 99.50m, minCommEur: 4.00m),
            });
            var c5dBal = c5dSession.PeakEngine.RealizedBalanceEur;
            var c5dEq = c5dSession.PeakEngine.CurrentEquityEur;
            var c5dWd = new BrokerCashFlowTransaction(
                TransactionId: 9102, TimestampUtcMs: 3_000, Kind: BrokerCashFlowKind.Withdrawal,
                AmountEur: 250m, BalanceAfterEur: c5dBal - 250m, PreCashFlowEquityEur: c5dEq);
            c5dSession.StepTimestamp(3_000, new[]
            {
                MakeR3Bar(3_000, "SYM_A", "F1", 100.00m, 100.00m, 100.50m, 99.50m, minCommEur: 4.00m),
                MakeR3Bar(3_000, "SYM_B", "F2", 100.00m, 100.00m, 100.50m, 99.50m, minCommEur: 4.00m),
            }, new[] { c5dWd });

            var c5dRes = c5dSession.BuildResult();
            var c5dOn = c5dRes.FinalPeakSnapshot;
            var c5dRe = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m,
                new[] { c5dWd }, c5dRes.BrokerRealizedDeals, c5dRes.FinalEquityEur, "MAI29_C5D_RECON").Snapshot();
            check(c5dRes.ClosedCycles.Count == 1 && c5dRes.OpenPositionsAtEnd == 0 &&
                  c5dOn.PeakNavPerUnit == 1.0m && c5dRe.PeakNavPerUnit == 1.0m &&
                  c5dOn.DrawdownFraction == c5dRe.DrawdownFraction &&
                  c5dOn.FloorEur == c5dRe.FloorEur &&
                  c5dOn.Units == c5dRe.Units &&
                  Math.Abs(c5dRe.DrawdownFraction - (8m / 300m)) < 0.0000001m,
                $"MC23 R3-B1 (C5D_FG_HighMinComm, Val 1C one-position book): Online == Reconstruct bit-exact (PeakNav == 1.0, DD == 2.6667% = 8/300 per-side minimum, zero inflation; dd={c5dRe.DrawdownFraction}, cycles={c5dRes.ClosedCycles.Count})");

            // MAI-29 R3-B1 Witness 3: C5B_MultiSymbol_MissingBar_Step4c (minComm = 0, linear comm 0.12 EUR x 2,
            // SYM_B missing bar at T=2000, -270 EUR withdrawal, Step 4c closes both using _lastBarBySymbol for SYM_B).
            CleanSlateCandidate? C5bCandidate(CleanSlateReplayBar b, MhTsrSignal? _) =>
                b.TimestampUtcMs == 1_000
                    ? new CleanSlateCandidate(
                        Symbol: b.Symbol, Factor: b.Factor, Family: "MH_TSR", Direction: 1,
                        ReferencePrice: 100.00m, StopDistancePrice: 3.00m, AdverseSlippagePrice: 0.05m,
                        EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.00m, CanCrossClose: false,
                        EntryCostPerUnitEur: 0.012m, CloseCostPerUnitEur: 0.012m,
                        ExpectedGrossPerUnitEur: 1.00m, ExpectedCostPerUnitEur: 0.024m,
                        SigmaCyclePerUnitEur: 0.50m, MarginPerUnitEur: 1.0m,
                        MinVolumeUnits: 5m, VolumeStepUnits: 1m, MaxVolumeUnits: 5m,
                        ScoreLowerBound: 2.0d, ObservedMarketPrice: 100.00m)
                    : null;

            var c5bWd = new BrokerCashFlowTransaction(
                TransactionId: 9103, TimestampUtcMs: 2_000, Kind: BrokerCashFlowKind.Withdrawal,
                AmountEur: 270m, BalanceAfterEur: 30.00m, PreCashFlowEquityEur: 299.76m);
            var c5bSession = new CleanSlateCoreSession(
                CleanSlateReplayConfig.CreateSyntheticLegacyTestConfig(OperationalCapitalMode.LiveOperational, 300m, "MAI29_C5B_MISSING_BAR"),
                candidateOverride: C5bCandidate);
            c5bSession.StepTimestamp(1_000, new[]
            {
                MakeR3Bar(1_000, "SYM_A", "INDEX_F1", 100.00m, 100.00m, 100.50m, 99.50m, entryCostPerUnit: 0.012m, closeCostPerUnit: 0.012m),
                MakeR3Bar(1_000, "SYM_B", "INDEX_F2", 100.00m, 100.00m, 100.50m, 99.50m, entryCostPerUnit: 0.012m, closeCostPerUnit: 0.012m),
            });
            // Only SYM_A has a bar at T=2000; SYM_B is missing at T=2000.
            c5bSession.StepTimestamp(2_000, new[]
            {
                MakeR3Bar(2_000, "SYM_A", "INDEX_F1", 100.00m, 100.00m, 100.50m, 99.50m, entryCostPerUnit: 0.012m, closeCostPerUnit: 0.012m),
            }, new[] { c5bWd });

            var c5bRes = c5bSession.BuildResult();
            var c5bOn = c5bRes.FinalPeakSnapshot;
            var c5bRe = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m,
                new[] { c5bWd }, c5bRes.BrokerRealizedDeals, c5bRes.FinalEquityEur, "MAI29_C5B_RECON").Snapshot();
            check(c5bRes.ClosedCycles.Count == 2 && c5bRes.OpenPositionsAtEnd == 0 &&
                  c5bOn.PeakNavPerUnit == 1.0m && c5bRe.PeakNavPerUnit == 1.0m &&
                  c5bOn.DrawdownFraction == c5bRe.DrawdownFraction &&
                  c5bOn.FloorEur == c5bRe.FloorEur &&
                  c5bOn.Units == c5bRe.Units &&
                  Math.Abs(c5bRe.DrawdownFraction - (0.24m / 300m)) < 0.0000001m,
                "MC23 R3-B1 (C5B_MultiSymbol_MissingBar_Step4c): Online == Reconstruct bit-exact (PeakNav == 1.0, DD == 0.0800%, zero 5.02x inflation)");

            // MAI-29 R3-B1 generality: simultaneous pre-CF batch (win +15 then loss -20 at same T=2000, AfterCF=false)
            // must settle atomically without fabricating a 315 EUR phantom peak.
            var preCfBatch = new[]
            {
                new BrokerRealizedDeal(701, 2_000, "SYM_A", +15m, BalanceAfterEur: 315m, AfterSameTimestampCashFlows: false),
                new BrokerRealizedDeal(702, 2_000, "SYM_B", -20m, BalanceAfterEur: 295m, AfterSameTimestampCashFlows: false),
            };
            var preCfRecon = CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m, null, preCfBatch, 295m, "MAI29_PRECF_BATCH").Snapshot();
            check(preCfRecon.IsValid && preCfRecon.PeakNavPerUnit == 1.0m && preCfRecon.RealizedBalanceEur == 295m &&
                  preCfRecon.EffectivePeakEquityEur == 300m,
                "MC23 R3-B1: Simultaneous pre-CF batch settles atomically without fabricating intermediate phantom peak");
        }

        // MAI-29 R3-m1: Equal-timestamp phase inversion (false after true) emits explicit phase-inversion message (never "2000 < 2000").
        {
            var m1Cfs = new[] { new BrokerCashFlowTransaction(9201, 2_000, BrokerCashFlowKind.Withdrawal, 50m, BalanceAfterEur: 250m) };
            var m1Deals = new[]
            {
                new BrokerRealizedDeal(801, 2_000, "EURUSD", -2m, AfterSameTimestampCashFlows: true),
                new BrokerRealizedDeal(802, 2_000, "GBPUSD", -3m, AfterSameTimestampCashFlows: false),
            };
            string? phaseErr = null;
            try
            {
                CashFlowAdjustedPeakEngine.Reconstruct(
                    OperationalCapitalMode.LiveOperational, 300m, m1Cfs, m1Deals, 245m, "MAI29_R3M1");
            }
            catch (ArgumentException ex)
            {
                phaseErr = ex.Message;
            }
            check(phaseErr is not null &&
                  phaseErr.Contains("AfterSameTimestampCashFlows", StringComparison.Ordinal) &&
                  !phaseErr.Contains("2000 < 2000", StringComparison.Ordinal),
                "MC23 R3-m1: Equal-timestamp phase inversion throws ArgumentException with clear phase message (never '2000 < 2000')");
        }

        // MAI-29 R3-m2 (C4B): Orphan AfterSameTimestampCashFlows == true deal with no matching cash flow at that timestamp fails closed.
        {
            var orphanDeal = new[]
            {
                new BrokerRealizedDeal(803, 2_000, "EURUSD", -2m, AfterSameTimestampCashFlows: true),
            };
            var otherTsCf = new[]
            {
                new BrokerCashFlowTransaction(9202, 1_500, BrokerCashFlowKind.Deposit, 50m, BalanceAfterEur: 350m),
            };
            check(Throws(() => CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m, null, orphanDeal, 298m, "MAI29_R3M2_NOCF")),
                "MC23 R3-m2 (C4B): Reconstruct fails closed on orphan AfterSameTimestampCashFlows == true deal with no cash flows");
            check(Throws(() => CashFlowAdjustedPeakEngine.Reconstruct(
                OperationalCapitalMode.LiveOperational, 300m, otherTsCf, orphanDeal, 348m, "MAI29_R3M2_DIFFTS")),
                "MC23 R3-m2 (C4B): Reconstruct fails closed on orphan AfterSameTimestampCashFlows == true deal when cash flow is at different timestamp");
            var orphanSnap = CashFlowAdjustedPeakEngine.TryReconstructSnapshot(
                OperationalCapitalMode.LiveOperational, 300m, otherTsCf, orphanDeal, 348m, "MAI29_R3M2_TRY");
            check(!orphanSnap.IsValid,
                "MC23 R3-m2 (C4B): TryReconstructSnapshot returns invalid snapshot on orphan post-CF deal");
        }
    }

    private static CleanSlateReplayBar MakeBar(
        long tsMs, string symbol, decimal bid, decimal ask, decimal high, decimal low, decimal? observedMarketPrice,
        decimal? open = null, decimal slippage = 0.0001m, decimal minimumCommissionEur = 0m, decimal swapPerDayPerUnitEur = 0m) =>
        new(
            TimestampUtcMs: tsMs,
            Symbol: symbol,
            AssetClass: "FX",
            Factor: "FX_EUR",
            Family: "MH_TSR",
            Bid: bid,
            Ask: ask,
            High: high,
            Low: low,
            EurPerUnitPerPrice: 0.90m,
            MinVolumeUnits: 1000m,
            VolumeStepUnits: 1000m,
            MaxVolumeUnits: 100_000m,
            MarginPerUnitEur: 0.03m,
            EntryCostPerUnitEur: 0.00005m,
            CloseCostPerUnitEur: 0.00005m,
            AdverseSlippagePrice: slippage,
            GapFractionQ99: 0.020m,
            CanCrossClose: false,
            CostBps: 1.5d,
            ObservedMarketPrice: observedMarketPrice,
            Open: open,
            MinimumCommissionEur: minimumCommissionEur,
            SwapPerDayPerUnitEur: swapPerDayPerUnitEur);

    private static CleanSlateCandidate MakeCandidate(
        string symbol, decimal refPrice, decimal stopDist, decimal? obsPrice,
        decimal minVol, decimal stepVol, decimal maxVol) =>
        new(
            Symbol: symbol,
            Factor: "FX_EUR",
            Family: "MH_TSR",
            Direction: 1,
            ReferencePrice: refPrice,
            StopDistancePrice: stopDist,
            AdverseSlippagePrice: 0.0001m,
            EurPerUnitPerPrice: 0.90m,
            GapFractionQ99: 0.020m,
            CanCrossClose: false,
            EntryCostPerUnitEur: 0.00005m,
            CloseCostPerUnitEur: 0.00005m,
            ExpectedGrossPerUnitEur: 0.0012m,
            ExpectedCostPerUnitEur: 0.0001m,
            SigmaCyclePerUnitEur: 0.0020m,
            MarginPerUnitEur: 0.03m,
            MinVolumeUnits: minVol,
            VolumeStepUnits: stepVol,
            MaxVolumeUnits: maxVol,
            ScoreLowerBound: 1.8d,
            ObservedMarketPrice: obsPrice);

    private static CleanSlateExposure MakeExposure(
        string id, string symbol, decimal vol, decimal refPrice, decimal stopPrice, decimal? obsPrice) =>
        new(
            Id: id,
            Symbol: symbol,
            Factor: "FX_EUR",
            Family: "MH_TSR",
            Kind: CleanSlateExposureKind.Held,
            VolumeUnits: vol,
            ReferencePrice: refPrice,
            StopPrice: stopPrice,
            AdverseSlippagePrice: 0.0001m,
            EurPerUnitPerPrice: 0.90m,
            GapFractionQ99: 0.020m,
            CanCrossClose: false,
            CloseCostEur: vol * 0.00005m,
            EntryCostEur: 0m,
            MarginEur: vol * 0.03m,
            ObservedMarketPrice: obsPrice);

    private static bool Throws(Action action)
    {
        try { action(); return false; }
        catch (Exception) { return true; }
    }
}
