// MXM Phase 2: Executable Core == Replay == Cloud Stateless Parity & Adversarial Security Checks.
// Verifies:
//  1. Empty accounts at any positive balance (25, 50, 120, 300, 1000, 5000, 10000 EUR).
//  2. Real broker ledger with initial funding deposit in Transactions + deals + withdrawals.
//  3. Bit-exact Core == Replay == Cloud parity across multi-bar, multi-symbol, deposit/withdrawal,
//     stop/restart, and FloorGuard scenarios (25, 50, 300, 1500 EUR).
//  4. Live deposit/withdrawal delta detection without misclassifying withdrawals as DD or deposits as profit.
//  5. Multi-position simultaneous FloorGuard liquidation parity (PhantomPeakWitness: zero phantom HWM peak).
//  6. Fail-closed halt + full open-position FloorGuard protection on corrupted/inconsistent broker history.
//  7. AccessRights.None + ZERO executable LocalStorage across all src/Mxm.Cloud/*.cs files.
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

static class CleanSlateCloudParityChecks
{
    private const string Binding = "cloud-parity-test-account";

    public static void Run(Action<bool, string> check)
    {
        CheckEmptyAccountsAnyPositiveBalance(check);
        CheckInitialFundingDepositInTransactions(check);
        CheckCoreReplayCloudBitExactParityMultiBalance(check);
        CheckStopRestartStatelessParityWithWarmup(check);
        CheckLiveDepositAndWithdrawalDeltaProtection(check);
        CheckMultiPositionSimultaneousFloorGuardPhantomPeakParity(check);
        CheckFailClosedCorruptedBrokerHistory(check);
        CheckR1AdversarialRemediations(check);
        CheckAccessRightsNoneAndZeroExecutableLocalStorage(check);
    }

    private static void CheckEmptyAccountsAnyPositiveBalance(Action<bool, string> check)
    {
        decimal[] balances = [25m, 50m, 120m, 300m, 1000m, 5000m, 10000m];
        foreach (var bal in balances)
        {
            var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var ledger = new CloudBrokerLedgerSnapshot(
                AccountBinding: Binding,
                Currency: "EUR",
                CapturedAtUtcMs: 1_700_000_000_000L,
                BalanceEur: bal,
                EquityEur: bal,
                MarginEur: 0m,
                FreeMarginEur: bal,
                CashFlows: Array.Empty<CloudBrokerCashFlowRaw>(),
                ClosedDeals: Array.Empty<CloudBrokerDealRaw>(),
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());

            var res = adapter.ReconstructFromBrokerLedger(ledger);
            check(res.State == CloudStatelessOperationalState.Operational, $"CloudEmpty_{bal}_Operational");
            check(res.CanOpenNewRisk, $"CloudEmpty_{bal}_CanOpenNewRisk");
            check(res.PeakSnapshot.IsValid, $"CloudEmpty_{bal}_Valid");
            check(res.InferredInitialBalanceEur == bal, $"CloudEmpty_{bal}_InferredInit");
            check(res.PeakSnapshot.NavPerUnit == 1.0m, $"CloudEmpty_{bal}_Nav1");
            check(res.PeakSnapshot.PeakNavPerUnit == 1.0m, $"CloudEmpty_{bal}_PeakNav1");
            check(res.PeakSnapshot.DrawdownFraction == 0m, $"CloudEmpty_{bal}_Dd0");
            check(res.PeakSnapshot.FloorEur == bal * 0.72m, $"CloudEmpty_{bal}_Floor72Pct");
            check(res.PeakSnapshot.RemainingRiskBudgetEur == bal * 0.28m, $"CloudEmpty_{bal}_Budget28Pct");
            check(res.ImmediateFloorGuardCloseIds.Count == 0, $"CloudEmpty_{bal}_NoFg");
        }
    }

    private static void CheckInitialFundingDepositInTransactions(Action<bool, string> check)
    {
        // Real broker account: Tx #1 is the initial 300 EUR funding deposit, Deal #1 makes +30 EUR,
        // Tx #2 withdraws -100 EUR. Balance = 230 EUR. Deposit must NOT be profit; withdrawal must NOT be DD.
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var ledger = new CloudBrokerLedgerSnapshot(
            AccountBinding: Binding,
            Currency: "EUR",
            CapturedAtUtcMs: 4000L,
            BalanceEur: 230m,
            EquityEur: 230m,
            MarginEur: 0m,
            FreeMarginEur: 230m,
            CashFlows:
            [
                new CloudBrokerCashFlowRaw(1L, 1000L, "Deposit", 300m, BalanceAfterEur: 300m),
                new CloudBrokerCashFlowRaw(2L, 3000L, "Withdraw", 100m, BalanceAfterEur: 230m),
            ],
            ClosedDeals:
            [
                new CloudBrokerDealRaw(10L, 2000L, "EURUSD", 30m, BalanceAfterEur: 330m),
            ],
            OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());

        var res = adapter.ReconstructFromBrokerLedger(ledger);
        check(res.State == CloudStatelessOperationalState.Operational, "CloudInitFunding_Operational");
        check(res.InferredInitialBalanceEur == 300m, "CloudInitFunding_Inferred300");
        check(res.PeakSnapshot.NavPerUnit == 1.1m, "CloudInitFunding_Nav110");
        check(res.PeakSnapshot.PeakNavPerUnit == 1.1m, "CloudInitFunding_PeakNav110");
        check(res.PeakSnapshot.DrawdownFraction == 0m, "CloudInitFunding_Dd0AfterWithdraw");
        check(res.PeakSnapshot.RealizedBalanceEur == 230m, "CloudInitFunding_Balance230");
    }

    private static void CheckCoreReplayCloudBitExactParityMultiBalance(Action<bool, string> check)
    {
        // Verify bit-exact Core == Replay == Cloud parity across 25, 50, 300, 1500 EUR accounts
        // with multi-symbol simultaneous admissions, deposits, withdrawals, and FloorGuard.
        decimal[] startingBalances = [25m, 50m, 300m, 1500m];
        foreach (var startBal in startingBalances)
        {
            var replayCfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, startBal, $"PARITY_{startBal}", RequireMatureSignal: false);
            var cloudCfg = CleanSlateCloudConfig.CreateLiveOperational($"PARITY_{startBal}", requireMatureSignal: false);

            Func<CleanSlateReplayBar, MhTsrSignal?, CleanSlateCandidate?> replayCandFactory = (bar, _) =>
                MakeDeterministicCandidate(bar.Symbol, bar.Factor, bar.Family, bar.Ask, bar.EurPerUnitPerPrice,
                    bar.MarginPerUnitEur, bar.EntryCostPerUnitEur, bar.CloseCostPerUnitEur, bar.AdverseSlippagePrice,
                    bar.GapFractionQ99, bar.CanCrossClose, bar.MinVolumeUnits, bar.VolumeStepUnits, bar.MaxVolumeUnits,
                    bar.ObservedMarketPrice);

            Func<CloudBarQuote, MhTsrSignal?, CleanSlateCandidate?> cloudCandFactory = (bar, _) =>
                MakeDeterministicCandidate(bar.Symbol, bar.Factor, bar.Family, bar.Ask, bar.EurPerUnitPerPrice,
                    bar.MarginPerUnitEur, bar.EntryCostPerUnitEur, bar.CloseCostPerUnitEur, bar.AdverseSlippagePrice,
                    bar.GapFractionQ99, bar.CanCrossClose, bar.MinVolumeUnits, bar.VolumeStepUnits, bar.MaxVolumeUnits,
                    bar.ObservedMarketPrice);

            var replay = new CleanSlateCoreSession(replayCfg, candidateOverride: replayCandFactory);
            var cloud = new CleanSlateCloudStatelessAdapter(cloudCfg);

            var initLedger = new CloudBrokerLedgerSnapshot(
                AccountBinding: Binding,
                Currency: "EUR",
                CapturedAtUtcMs: 0L,
                BalanceEur: startBal,
                EquityEur: startBal,
                MarginEur: 0m,
                FreeMarginEur: startBal,
                CashFlows: Array.Empty<CloudBrokerCashFlowRaw>(),
                ClosedDeals: Array.Empty<CloudBrokerDealRaw>(),
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());
            var startRes = cloud.ReconstructFromBrokerLedger(initLedger, initialBalanceOverrideEur: startBal);
            check(startRes.State == CloudStatelessOperationalState.Operational, $"Parity_{startBal}_CloudStartOk");

            // Step 1 (T=3600000): 2 symbols simultaneously (EURUSD + GBPUSD), no open positions yet
            const long t1 = 3_600_000L;
            var rBarEur1 = MakeReplayBar(t1, "EURUSD", "FX_USD", 1.1000m, 1.1002m);
            var rBarGbp1 = MakeReplayBar(t1, "GBPUSD", "FX_GBP", 1.2500m, 1.2502m);
            var cBarEur1 = ToCloudBar(rBarEur1);
            var cBarGbp1 = ToCloudBar(rBarGbp1);

            replay.StepTimestamp(t1, [rBarEur1, rBarGbp1]);
            var cloudEval1 = cloud.EvaluateClosedBarTimestamp(
                t1,
                [cBarEur1, cBarGbp1],
                initLedger with { CapturedAtUtcMs = t1 },
                breaker: CleanSlateFamilyCircuitBreaker.Evaluate(t1, Array.Empty<(long, double)>()),
                candidateOverride: cloudCandFactory);

            var replayRes1 = replay.BuildResult();
            check(cloudEval1.Decisions.Count == replayRes1.Decisions.Count, $"Parity_{startBal}_T1_DecisionCount");
            for (var i = 0; i < cloudEval1.Decisions.Count; i++)
            {
                var cd = cloudEval1.Decisions[i];
                var rd = replayRes1.Decisions[i];
                check(cd.Symbol == rd.Symbol, $"Parity_{startBal}_T1_Sym_{i}");
                check(cd.Admitted == rd.Admitted, $"Parity_{startBal}_T1_Admitted_{i}");
                check(cd.Reason == rd.Reason, $"Parity_{startBal}_T1_Reason_{i}");
                check(cd.VolumeUnits == rd.VolumeUnits, $"Parity_{startBal}_T1_VolumeBitExact_{i}");
                check(cd.FloorEur == rd.FloorEur, $"Parity_{startBal}_T1_FloorBitExact_{i}");
                check(cd.EffectivePeakEquityEur == rd.EffectivePeakEquityEur, $"Parity_{startBal}_T1_PeakBitExact_{i}");
                check(cd.NavPerUnit == rd.NavPerUnit, $"Parity_{startBal}_T1_NavBitExact_{i}");
                check(cd.PeakNavPerUnit == rd.PeakNavPerUnit, $"Parity_{startBal}_T1_PeakNavBitExact_{i}");
                check(cd.DrawdownFraction == rd.DrawdownFraction, $"Parity_{startBal}_T1_DdBitExact_{i}");
            }

            // Step 2 (T=7200000): Deposit +50% of startBal while flat (simulated after clean close) -> verify bit-exact NAV/Peak/Floor
            var depAmt = startBal * 0.5m;
            var replayWithDep = new CleanSlateCoreSession(replayCfg);
            var cfDep = new BrokerCashFlowTransaction(101L, 5_000_000L, BrokerCashFlowKind.Deposit, depAmt, BalanceAfterEur: startBal + depAmt);
            var rBar2 = MakeReplayBar(7_200_000L, "EURUSD", "FX_USD", 1.1010m, 1.1012m);
            replayWithDep.StepTimestamp(7_200_000L, [rBar2], [cfDep]);
            var snapReplayDep = replayWithDep.PeakEngine.Snapshot();

            var cloudDep = new CleanSlateCloudStatelessAdapter(cloudCfg);
            cloudDep.ReconstructFromBrokerLedger(initLedger, initialBalanceOverrideEur: startBal);
            var ledgerAfterDep = initLedger with
            {
                CapturedAtUtcMs = 7_200_000L,
                BalanceEur = startBal + depAmt,
                EquityEur = startBal + depAmt,
                FreeMarginEur = startBal + depAmt,
                CashFlows = [new CloudBrokerCashFlowRaw(101L, 5_000_000L, "Deposit", depAmt, BalanceAfterEur: startBal + depAmt)],
            };
            var syncDep = cloudDep.SynchronizeLiveLedgerDelta(ledgerAfterDep);
            check(syncDep.NewCashFlowsApplied == 1, $"Parity_{startBal}_DepApplied");
            check(syncDep.PeakSnapshot.NavPerUnit == snapReplayDep.NavPerUnit, $"Parity_{startBal}_DepNavBitExact");
            check(syncDep.PeakSnapshot.PeakNavPerUnit == snapReplayDep.PeakNavPerUnit, $"Parity_{startBal}_DepPeakNavBitExact");
            check(syncDep.PeakSnapshot.FloorEur == snapReplayDep.FloorEur, $"Parity_{startBal}_DepFloorBitExact");
            check(syncDep.PeakSnapshot.DrawdownFraction == snapReplayDep.DrawdownFraction, $"Parity_{startBal}_DepDdBitExact");
        }
    }

    private static void CheckStopRestartStatelessParityWithWarmup(Action<bool, string> check)
    {
        // Run online Cloud adapter across 12 bars + deal + deposit + withdrawal, then destroy it completely
        // and construct a brand-new adapter from broker ledger + bar history (ZERO LocalStorage).
        // Both must match bit-exact on PeakSnapshot AND on the next bar's MhTsr + Allocator decision!
        const decimal startBal = 300m;
        var cfg = CleanSlateCloudConfig.CreateLiveOperational("STOP_RESTART_PARITY", requireMatureSignal: false);

        var warmupBars = new List<CloudBarQuote>();
        for (var i = 1; i <= 10; i++)
        {
            var ts = i * 3_600_000L;
            var bid = 1.1000m + i * 0.0004m;
            warmupBars.Add(ToCloudBar(MakeReplayBar(ts, "EURUSD", "FX_USD", bid, bid + 0.0002m)));
        }

        // Online adapter
        var online = new CleanSlateCloudStatelessAdapter(cfg);
        var ledger0 = new CloudBrokerLedgerSnapshot(
            Binding, "EUR", 0L, startBal, startBal, 0m, startBal,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
        online.ReconstructFromBrokerLedger(ledger0, initialBalanceOverrideEur: startBal);
        online.WarmupMhTsrFromBars(warmupBars);

        // Apply deal (+24 EUR), deposit (+100 EUR), withdrawal (-80 EUR) live -> balance = 344 EUR
        var ledgerLive = ledger0 with
        {
            CapturedAtUtcMs = 10 * 3_600_000L,
            BalanceEur = 344m,
            EquityEur = 344m,
            FreeMarginEur = 344m,
            ClosedDeals = [new CloudBrokerDealRaw(1L, 10_000_000L, "EURUSD", 24m, BalanceAfterEur: 324m)],
            CashFlows =
            [
                new CloudBrokerCashFlowRaw(10L, 20_000_000L, "Deposit", 100m, BalanceAfterEur: 424m),
                new CloudBrokerCashFlowRaw(11L, 30_000_000L, "Withdraw", -80m, BalanceAfterEur: 344m),
            ],
        };
        var onlineSync = online.SynchronizeLiveLedgerDelta(ledgerLive);
        check(onlineSync.State == CloudStatelessOperationalState.Operational, "StopRestart_OnlineOk");

        // Brand-new stateless restarted adapter (ZERO LocalStorage)
        var restarted = new CleanSlateCloudStatelessAdapter(cfg);
        var restartStart = restarted.ReconstructFromBrokerLedger(ledgerLive, initialBalanceOverrideEur: startBal);
        restarted.WarmupMhTsrFromBars(warmupBars);
        check(restartStart.State == CloudStatelessOperationalState.Operational, "StopRestart_RestartOk");

        // Bit-exact snapshot parity
        check(restartStart.PeakSnapshot.NavPerUnit == onlineSync.PeakSnapshot.NavPerUnit, "StopRestart_NavBitExact");
        check(restartStart.PeakSnapshot.PeakNavPerUnit == onlineSync.PeakSnapshot.PeakNavPerUnit, "StopRestart_PeakNavBitExact");
        check(restartStart.PeakSnapshot.EffectivePeakEquityEur == onlineSync.PeakSnapshot.EffectivePeakEquityEur, "StopRestart_EffPeakBitExact");
        check(restartStart.PeakSnapshot.FloorEur == onlineSync.PeakSnapshot.FloorEur, "StopRestart_FloorBitExact");
        check(restartStart.PeakSnapshot.DrawdownFraction == onlineSync.PeakSnapshot.DrawdownFraction, "StopRestart_DdBitExact");

        // Next closed bar (T=11h) evaluated on both online and restarted adapters must be bit-exact
        const long t11 = 11 * 3_600_000L;
        var bar11 = ToCloudBar(MakeReplayBar(t11, "EURUSD", "FX_USD", 1.1045m, 1.1047m));
        Func<CloudBarQuote, MhTsrSignal?, CleanSlateCandidate?> candFn = (b, _) =>
            MakeDeterministicCandidate(b.Symbol, b.Factor, b.Family, b.Ask, b.EurPerUnitPerPrice,
                b.MarginPerUnitEur, b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.AdverseSlippagePrice,
                b.GapFractionQ99, b.CanCrossClose, b.MinVolumeUnits, b.VolumeStepUnits, b.MaxVolumeUnits,
                b.ObservedMarketPrice);

        var evalOnline = online.EvaluateClosedBarTimestamp(t11, [bar11], ledgerLive with { CapturedAtUtcMs = t11 }, candidateOverride: candFn);
        var evalRestart = restarted.EvaluateClosedBarTimestamp(t11, [bar11], ledgerLive with { CapturedAtUtcMs = t11 }, candidateOverride: candFn);

        check(evalOnline.Decisions.Count == 1 && evalRestart.Decisions.Count == 1, "StopRestart_Both1Decision");
        check(evalOnline.Decisions[0].Admitted == evalRestart.Decisions[0].Admitted, "StopRestart_AdmittedBitExact");
        check(evalOnline.Decisions[0].VolumeUnits == evalRestart.Decisions[0].VolumeUnits, "StopRestart_VolumeBitExact");
        check(evalOnline.Decisions[0].StopPrice == evalRestart.Decisions[0].StopPrice, "StopRestart_StopPriceBitExact");
        check(evalOnline.Decisions[0].FloorEur == evalRestart.Decisions[0].FloorEur, "StopRestart_FloorDecisionBitExact");
    }

    private static void CheckLiveDepositAndWithdrawalDeltaProtection(Action<bool, string> check)
    {
        // 1. Account in 10% drawdown (300 -> 270 via -30 deal), then live deposit +500 EUR arrives.
        //    Deposit must NOT erase drawdown (DD must remain exact 0.10m, NAV must remain 0.90m).
        var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var ledger0 = new CloudBrokerLedgerSnapshot(
            Binding, "EUR", 1000L, 300m, 300m, 0m, 300m,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
        adapter.ReconstructFromBrokerLedger(ledger0, initialBalanceOverrideEur: 300m);

        var ledgerAfterLoss = ledger0 with
        {
            CapturedAtUtcMs = 2000L,
            BalanceEur = 270m,
            EquityEur = 270m,
            FreeMarginEur = 270m,
            ClosedDeals = [new CloudBrokerDealRaw(1L, 2000L, "EURUSD", -30m, BalanceAfterEur: 270m)],
        };
        var syncLoss = adapter.SynchronizeLiveLedgerDelta(ledgerAfterLoss);
        check(syncLoss.PeakSnapshot.DrawdownFraction == 0.10m, "LiveDelta_LossDd10Pct");

        var ledgerAfterDeposit = ledgerAfterLoss with
        {
            CapturedAtUtcMs = 3000L,
            BalanceEur = 770m,
            EquityEur = 770m,
            FreeMarginEur = 770m,
            CashFlows = [new CloudBrokerCashFlowRaw(10L, 3000L, "Deposit", 500m, BalanceAfterEur: 770m)],
        };
        var syncDep = adapter.SynchronizeLiveLedgerDelta(ledgerAfterDeposit);
        check(syncDep.NewCashFlowsApplied == 1, "LiveDelta_DepositApplied");
        check(syncDep.PeakSnapshot.NavPerUnit == 0.90m, "LiveDelta_DepositDoesNotInflateNav");
        check(syncDep.PeakSnapshot.DrawdownFraction == 0.10m, "LiveDelta_DepositDoesNotEraseDd");

        // 2. Live withdrawal while holding an open position that becomes oversized relative to remaining equity
        //    -> Withdrawal does NOT inflate DD, AND FloorGuard immediately flags the open position for close!
        var pos = new CloudBrokerOpenPositionRaw(
            PositionId: "POS-OVERSIZED",
            Symbol: "EURUSD",
            Factor: "FX_USD",
            Family: "TREND",
            Direction: 1,
            VolumeUnits: 10000m,
            EntryTimeUtcMs: 3500L,
            EntryPrice: 1.1000m,
            StopPrice: 1.0900m, // 100 EUR worst-case stop risk!
            AdverseSlippagePrice: 0.0002m,
            EurPerUnitPerPrice: 1.0m,
            GapFractionQ99: 0.005m,
            CanCrossClose: false,
            EntryCostEur: 0.5m,
            CloseCostEur: 0.5m,
            MinimumCommissionEur: 0m,
            SwapPerDayPerUnitEur: 0m,
            MarginEur: 30m,
            FloatingNetProfitEur: 0m);

        var ledgerAfterBigWithdraw = ledgerAfterDeposit with
        {
            CapturedAtUtcMs = 4000L,
            BalanceEur = 70m,
            EquityEur = 70m,
            MarginEur = 30m,
            FreeMarginEur = 40m,
            CashFlows =
            [
                new CloudBrokerCashFlowRaw(10L, 3000L, "Deposit", 500m, BalanceAfterEur: 770m),
                new CloudBrokerCashFlowRaw(11L, 4000L, "Withdraw", 700m, BalanceAfterEur: 70m, PreCashFlowEquityEur: 770m),
            ],
            OpenPositions = [pos],
        };
        var liveBarsW = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal)
        {
            ["EURUSD"] = ToCloudBar(MakeReplayBar(4000L, "EURUSD", "FX_USD", 1.1000m, 1.1002m)),
        };
        var syncW = adapter.SynchronizeLiveLedgerDelta(ledgerAfterBigWithdraw, currentBars: liveBarsW);
        check(syncW.NewCashFlowsApplied == 1, "LiveDelta_WithdrawApplied");
        check(syncW.PeakSnapshot.DrawdownFraction == 0.10m, "LiveDelta_WithdrawDoesNotInflateDd");
        check(syncW.FloorGuardCloseIds.Count == 1 && syncW.FloorGuardCloseIds[0] == "POS-OVERSIZED", "LiveDelta_PostWithdrawFloorGuardImmediate");
    }

    private static void CheckMultiPositionSimultaneousFloorGuardPhantomPeakParity(Action<bool, string> check)
    {
        // MAI-29 R3-B1 PhantomPeakWitness: 300 EUR, 2 positions (-12.60 EUR each), withdrawal -250 EUR at T=2000,
        // FloorGuard closes both simultaneously at T=2000 (AfterSameTimestampCashFlows = true).
        // Both Cloud Reconstruct AND Cloud Live Delta must produce PeakNav = 1.0m, DD = 8.40% (< 30%), ZERO phantom peak!
        var ledger = new CloudBrokerLedgerSnapshot(
            AccountBinding: Binding,
            Currency: "EUR",
            CapturedAtUtcMs: 2000L,
            BalanceEur: 24.80m,
            EquityEur: 24.80m,
            MarginEur: 0m,
            FreeMarginEur: 24.80m,
            CashFlows:
            [
                new CloudBrokerCashFlowRaw(1L, 2000L, "Withdraw", -250m, BalanceAfterEur: 50m, PreCashFlowEquityEur: 274.80m),
            ],
            ClosedDeals:
            [
                new CloudBrokerDealRaw(10L, 2000L, "EURUSD", -12.60m, BalanceAfterEur: 37.40m, AfterSameTimestampCashFlows: true),
                new CloudBrokerDealRaw(11L, 2000L, "GBPUSD", -12.60m, BalanceAfterEur: 24.80m, AfterSameTimestampCashFlows: true),
            ],
            OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());

        // 1. Stateless startup reconstruction
        var cloudRecon = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var reconRes = cloudRecon.ReconstructFromBrokerLedger(ledger, initialBalanceOverrideEur: 300m);
        check(reconRes.State == CloudStatelessOperationalState.Operational, "PhantomPeak_ReconOperational");
        check(reconRes.PeakSnapshot.PeakNavPerUnit == 1.0m, "PhantomPeak_ReconPeakNavExact1");
        check(Math.Abs(reconRes.PeakSnapshot.DrawdownFraction - 0.084m) < 0.000001m, "PhantomPeak_ReconDdExact840Pct");
        check(reconRes.PeakSnapshot.DrawdownFraction < 0.30m, "PhantomPeak_ReconStrictlyBelowHard30");

        // 2. Live delta arrival of simultaneous 2-deal batch must ALSO be bit-exact (no phantom peak!)
        var cloudLive = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var startLedger = ledger with
        {
            CapturedAtUtcMs = 1000L,
            BalanceEur = 300m,
            EquityEur = 300m,
            FreeMarginEur = 300m,
            CashFlows = Array.Empty<CloudBrokerCashFlowRaw>(),
            ClosedDeals = Array.Empty<CloudBrokerDealRaw>(),
        };
        cloudLive.ReconstructFromBrokerLedger(startLedger, initialBalanceOverrideEur: 300m);
        var liveSync = cloudLive.SynchronizeLiveLedgerDelta(ledger);
        check(liveSync.State == CloudStatelessOperationalState.Operational, "PhantomPeak_LiveOperational");
        check(liveSync.PeakSnapshot.PeakNavPerUnit == reconRes.PeakSnapshot.PeakNavPerUnit, "PhantomPeak_LiveEqualsReconPeakNav");
        check(liveSync.PeakSnapshot.DrawdownFraction == reconRes.PeakSnapshot.DrawdownFraction, "PhantomPeak_LiveEqualsReconDd");
        check(liveSync.PeakSnapshot.FloorEur == reconRes.PeakSnapshot.FloorEur, "PhantomPeak_LiveEqualsReconFloor");
    }

    private static void CheckFailClosedCorruptedBrokerHistory(Action<bool, string> check)
    {
        var openPos = new CloudBrokerOpenPositionRaw(
            "POS-1", "EURUSD", "FX_USD", "TREND", 1, 1000m, 1000L, 1.1000m, 1.0950m,
            0.0001m, 1.0m, 0.005m, false, 0.1m, 0.1m, 0m, 0m, 10m, 0m);

        // 1. Non-EUR currency -> fail-closed + close all open positions
        var nonEur = new CloudBrokerLedgerSnapshot(
            Binding, "USD", 1000L, 300m, 300m, 10m, 290m,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), [openPos]);
        var a1 = new CleanSlateCloudStatelessAdapter();
        var r1 = a1.ReconstructFromBrokerLedger(nonEur);
        check(r1.State == CloudStatelessOperationalState.HaltedFailClosed && !r1.CanOpenNewRisk && !r1.PeakSnapshot.IsValid, "FailClosed_NonEur");
        check(r1.ImmediateFloorGuardCloseIds.Count == 1 && r1.ImmediateFloorGuardCloseIds[0] == "POS-1", "FailClosed_NonEur_CloseAll");

        // 2. Broken BalanceAfterEur continuity -> fail-closed
        var brokenBal = new CloudBrokerLedgerSnapshot(
            Binding, "EUR", 2000L, 310m, 310m, 10m, 300m,
            Array.Empty<CloudBrokerCashFlowRaw>(),
            [new CloudBrokerDealRaw(1L, 2000L, "EURUSD", 10m, BalanceAfterEur: 999m)],
            [openPos]);
        var a2 = new CleanSlateCloudStatelessAdapter();
        var r2 = a2.ReconstructFromBrokerLedger(brokenBal, initialBalanceOverrideEur: 300m);
        check(r2.State == CloudStatelessOperationalState.HaltedFailClosed && !r2.PeakSnapshot.IsValid, "FailClosed_BrokenBalanceAfter");
        check(r2.ImmediateFloorGuardCloseIds.Count == 1, "FailClosed_BrokenBalanceAfter_CloseAll");

        // 3. Duplicate DealId -> fail-closed
        var dupDeal = new CloudBrokerLedgerSnapshot(
            Binding, "EUR", 2000L, 320m, 320m, 0m, 320m,
            Array.Empty<CloudBrokerCashFlowRaw>(),
            [
                new CloudBrokerDealRaw(7L, 1000L, "EURUSD", 10m),
                new CloudBrokerDealRaw(7L, 2000L, "EURUSD", 10m),
            ],
            Array.Empty<CloudBrokerOpenPositionRaw>());
        var r3 = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(dupDeal, initialBalanceOverrideEur: 300m);
        check(r3.State == CloudStatelessOperationalState.HaltedFailClosed, "FailClosed_DuplicateDealId");

        // 4. Unknown cash-flow type ("BONUS") -> fail-closed
        var badTx = new CloudBrokerLedgerSnapshot(
            Binding, "EUR", 2000L, 350m, 350m, 0m, 350m,
            [new CloudBrokerCashFlowRaw(1L, 1500L, "BONUS", 50m)],
            Array.Empty<CloudBrokerDealRaw>(),
            Array.Empty<CloudBrokerOpenPositionRaw>());
        var r4 = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(badTx, initialBalanceOverrideEur: 300m);
        check(r4.State == CloudStatelessOperationalState.HaltedFailClosed, "FailClosed_UnknownTxType");

        // 5. Orphan post-cash-flow deal -> fail-closed
        var orphanDeal = new CloudBrokerLedgerSnapshot(
            Binding, "EUR", 2000L, 310m, 310m, 0m, 310m,
            Array.Empty<CloudBrokerCashFlowRaw>(),
            [new CloudBrokerDealRaw(1L, 2000L, "EURUSD", 10m, AfterSameTimestampCashFlows: true)],
            Array.Empty<CloudBrokerOpenPositionRaw>());
        var r5 = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(orphanDeal, initialBalanceOverrideEur: 300m);
        check(r5.State == CloudStatelessOperationalState.HaltedFailClosed, "FailClosed_OrphanPostCfDeal");

        // 6. Broker balance mismatch vs reconstructed realized balance -> fail-closed
        var balMismatch = new CloudBrokerLedgerSnapshot(
            Binding, "EUR", 2000L, 350m, 350m, 0m, 350m,
            Array.Empty<CloudBrokerCashFlowRaw>(),
            [new CloudBrokerDealRaw(1L, 2000L, "EURUSD", 10m)],
            Array.Empty<CloudBrokerOpenPositionRaw>());
        var r6 = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(balMismatch, initialBalanceOverrideEur: 300m);
        check(r6.State == CloudStatelessOperationalState.HaltedFailClosed, "FailClosed_BrokerBalanceMismatch");

        // 7. Evaluating a closed bar while HaltedFailClosed returns 0 admissions and flags all open positions
        var bar = ToCloudBar(MakeReplayBar(3_600_000L, "EURUSD", "FX_USD", 1.1000m, 1.1002m));
        var evalHalted = a1.EvaluateClosedBarTimestamp(3_600_000L, [bar], nonEur);
        check(evalHalted.State == CloudStatelessOperationalState.HaltedFailClosed, "FailClosed_EvalStaysHalted");
        check(!evalHalted.CanOpenNewRisk && evalHalted.Decisions.Count == 0 && evalHalted.AdvisoryOrderIntents.Count == 0, "FailClosed_EvalZeroAdmissions");
        check(evalHalted.FloorGuardCloseIds.Count == 1 && evalHalted.FloorGuardCloseIds[0] == "POS-1", "FailClosed_EvalClosesOpenPos");
    }

    private static void CheckR1AdversarialRemediations(Action<bool, string> check)
    {
        // W1 (R1-B1): Initial-deposit account (no override, Tx #1 Deposit +300 EUR) followed by
        // simultaneous 2-deal batch in SynchronizeLiveLedgerDelta must NOT double-count initial funding.
        {
            var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var startupLedger = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 1000L, 300m, 300m, 0m, 300m,
                CashFlows: [new CloudBrokerCashFlowRaw(1L, 1000L, "Deposit", 300m, BalanceAfterEur: 300m)],
                ClosedDeals: Array.Empty<CloudBrokerDealRaw>(),
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());
            var startup = adapter.ReconstructFromBrokerLedger(startupLedger);
            check(startup.State == CloudStatelessOperationalState.Operational, "R1_W1_StartupOperational");
            check(startup.InferredInitialBalanceEur == 300m, "R1_W1_InferredInit300");

            var liveLedger = startupLedger with
            {
                CapturedAtUtcMs = 2000L,
                BalanceEur = 280m,
                EquityEur = 280m,
                FreeMarginEur = 280m,
                ClosedDeals =
                [
                    new CloudBrokerDealRaw(10L, 2000L, "EURUSD", -10m, BalanceAfterEur: 290m),
                    new CloudBrokerDealRaw(11L, 2000L, "GBPUSD", -10m, BalanceAfterEur: 280m),
                ],
            };
            var sync = adapter.SynchronizeLiveLedgerDelta(liveLedger);
            check(sync.State == CloudStatelessOperationalState.Operational, "R1_W1_LiveBatchOperationalNoDoubleCount");
            check(sync.CanOpenNewRisk, "R1_W1_CanOpenNewRisk");
            check(sync.NewDealsApplied == 2, "R1_W1_TwoDealsApplied");
            check(sync.PeakSnapshot.PeakNavPerUnit == 1.0m, "R1_W1_PeakNav1");
            check(Math.Abs(sync.PeakSnapshot.DrawdownFraction - (20m / 300m)) < 0.000001m, "R1_W1_DdExact");
        }

        // W2 (R1-B1): Intraday HWM peak (360 EUR -> PeakNav=1.20, Floor=259.20) MUST be preserved
        // across a simultaneous 2-deal batch (-20 EUR each -> Equity=260, DD=27.7778%).
        {
            var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var ledger0 = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 1000L, 300m, 300m, 0m, 300m,
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
            adapter.ReconstructFromBrokerLedger(ledger0, initialBalanceOverrideEur: 300m);

            // Observe intraday peak 360 EUR via live sync
            var peakLedger = ledger0 with { CapturedAtUtcMs = 1500L, EquityEur = 360m };
            var peakSync = adapter.SynchronizeLiveLedgerDelta(peakLedger);
            check(peakSync.PeakSnapshot.PeakNavPerUnit == 1.2m, "R1_W2_IntradayPeak120");
            check(peakSync.PeakSnapshot.FloorEur == 259.20m, "R1_W2_IntradayFloor25920");

            var batchLedger = ledger0 with
            {
                CapturedAtUtcMs = 2000L,
                BalanceEur = 260m,
                EquityEur = 260m,
                FreeMarginEur = 260m,
                ClosedDeals =
                [
                    new CloudBrokerDealRaw(10L, 2000L, "EURUSD", -20m, BalanceAfterEur: 280m),
                    new CloudBrokerDealRaw(11L, 2000L, "GBPUSD", -20m, BalanceAfterEur: 260m),
                ],
            };
            var batchSync = adapter.SynchronizeLiveLedgerDelta(batchLedger);
            check(batchSync.State == CloudStatelessOperationalState.Operational, "R1_W2_BatchOperational");
            check(batchSync.PeakSnapshot.PeakNavPerUnit == 1.2m, "R1_W2_IntradayPeakPreserved");
            check(batchSync.PeakSnapshot.FloorEur == 259.20m, "R1_W2_IntradayFloorPreserved");
            var expectedDd = 1m - (260m / 360m);
            check(Math.Abs(batchSync.PeakSnapshot.DrawdownFraction - expectedDd) < 0.000001m, "R1_W2_Dd2778Exact");
        }

        // W3 (R1-B2): Final floating PnL (+30 EUR) MUST NOT be injected onto earlier intermediate delta deals.
        // 300 EUR -> Deal #10 (+30, Bal=330), Deal #11 (-30, Bal=300), open +30 floating (Eq=330)
        // -> true PeakNav == 1.100000, EffectivePeak == 330, DD == 0% (NO 1.20 phantom peak!).
        {
            var adapter = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var ledger0 = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 1000L, 300m, 300m, 0m, 300m,
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
            adapter.ReconstructFromBrokerLedger(ledger0, initialBalanceOverrideEur: 300m);

            var deltaLedger = ledger0 with
            {
                CapturedAtUtcMs = 2010L,
                BalanceEur = 300m,
                EquityEur = 330m,
                FreeMarginEur = 330m,
                ClosedDeals =
                [
                    new CloudBrokerDealRaw(10L, 2000L, "EURUSD", +30m, BalanceAfterEur: 330m),
                    new CloudBrokerDealRaw(11L, 2005L, "EURUSD", -30m, BalanceAfterEur: 300m),
                ],
            };
            var sync = adapter.SynchronizeLiveLedgerDelta(deltaLedger);
            check(sync.State == CloudStatelessOperationalState.Operational, "R1_W3_Operational");
            check(sync.PeakSnapshot.PeakNavPerUnit == 1.10m, "R1_W3_NoPhantomPeak120");
            check(sync.PeakSnapshot.EffectivePeakEquityEur == 330m, "R1_W3_EffPeakExact330");
            check(sync.PeakSnapshot.DrawdownFraction == 0m, "R1_W3_ZeroDd");
        }

        // W4 (R1-B3): Deterministic causal ordering inference for same-timestamp cTrader deals & cash-flows
        // when AfterSameTimestampCashFlows is hardcoded false (cTrader History has no boolean).
        {
            var w4Ledger = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 2000L, 90m, 90m, 0m, 90m,
                CashFlows: [new CloudBrokerCashFlowRaw(1L, 2000L, "Withdrawal", -200m, BalanceAfterEur: 100m, PreCashFlowEquityEur: 300m)],
                ClosedDeals: [new CloudBrokerDealRaw(10L, 2000L, "EURUSD", -10m, BalanceAfterEur: 90m, AfterSameTimestampCashFlows: false)],
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());

            // Startup reconstruction
            var aRecon = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var rRecon = aRecon.ReconstructFromBrokerLedger(w4Ledger, initialBalanceOverrideEur: 300m);
            check(rRecon.State == CloudStatelessOperationalState.Operational, "R1_W4_ReconOperational");
            check(rRecon.PeakSnapshot.NavPerUnit == 0.90m, "R1_W4_ReconNavExact090");
            check(rRecon.PeakSnapshot.DrawdownFraction == 0.10m, "R1_W4_ReconDdExact010");

            // Live delta synchronization
            var aLive = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var startLedger = w4Ledger with
            {
                CapturedAtUtcMs = 1000L, BalanceEur = 300m, EquityEur = 300m, FreeMarginEur = 300m,
                CashFlows = Array.Empty<CloudBrokerCashFlowRaw>(), ClosedDeals = Array.Empty<CloudBrokerDealRaw>(),
            };
            aLive.ReconstructFromBrokerLedger(startLedger, initialBalanceOverrideEur: 300m);
            var rLive = aLive.SynchronizeLiveLedgerDelta(w4Ledger);
            check(rLive.State == CloudStatelessOperationalState.Operational, "R1_W4_LiveOperational");
            check(rLive.PeakSnapshot.NavPerUnit == rRecon.PeakSnapshot.NavPerUnit, "R1_W4_LiveEqualsReconNav");
            check(rLive.PeakSnapshot.DrawdownFraction == rRecon.PeakSnapshot.DrawdownFraction, "R1_W4_LiveEqualsReconDd");

            // Multi-event same-timestamp split: 1 deal pre-CF + Withdraw + 2 deals post-CF, all hardcoded false
            var splitLedger = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 2000L, 190m, 190m, 0m, 190m,
                CashFlows: [new CloudBrokerCashFlowRaw(1L, 2000L, "Withdrawal", -100m, BalanceAfterEur: 210m, PreCashFlowEquityEur: 310m)],
                ClosedDeals:
                [
                    new CloudBrokerDealRaw(10L, 2000L, "EURUSD", +10m, BalanceAfterEur: 310m, AfterSameTimestampCashFlows: false),
                    new CloudBrokerDealRaw(11L, 2000L, "GBPUSD", -10m, BalanceAfterEur: 200m, AfterSameTimestampCashFlows: false),
                    new CloudBrokerDealRaw(12L, 2000L, "USDJPY", -10m, BalanceAfterEur: 190m, AfterSameTimestampCashFlows: false),
                ],
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());
            var aSplit = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var rSplit = aSplit.ReconstructFromBrokerLedger(splitLedger, initialBalanceOverrideEur: 300m);
            check(rSplit.State == CloudStatelessOperationalState.Operational, "R1_W4_MixedSplitOperational");

            // Broken same-timestamp BalanceAfterEur -> fail-closed
            var brokenSameTs = w4Ledger with
            {
                ClosedDeals = [new CloudBrokerDealRaw(10L, 2000L, "EURUSD", -10m, BalanceAfterEur: 150m, AfterSameTimestampCashFlows: false)],
            };
            var rBroken = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(brokenSameTs, initialBalanceOverrideEur: 300m);
            check(rBroken.State == CloudStatelessOperationalState.HaltedFailClosed, "R1_W4_BrokenSameTsFailClosed");
        }

        // W9 (R1-m1): Strict allowlist rejects "DepositBonus", "DEPOSIT_BONUS", "WithdrawFee", etc.
        {
            string[] badTypes = ["DepositBonus", "DEPOSIT_BONUS", "WithdrawFee", "Credit", "Bonus", "Dividend", "Transfer"];
            for (var i = 0; i < badTypes.Length; i++)
            {
                var ok = CleanSlateBrokerLedgerBridge.TryParseCashFlow(
                    new CloudBrokerCashFlowRaw(100L + i, 2000L, badTypes[i], 50m),
                    out _, out var err);
                check(!ok && err is not null && err.StartsWith("CASHFLOW_UNSUPPORTED_TYPE:", StringComparison.Ordinal),
                    $"R1_W9_Reject_{badTypes[i]}");
            }
            check(CleanSlateBrokerLedgerBridge.TryParseCashFlow(
                new CloudBrokerCashFlowRaw(200L, 2000L, "Deposit", 50m), out _, out _), "R1_W9_Accept_Deposit");
            check(CleanSlateBrokerLedgerBridge.TryParseCashFlow(
                new CloudBrokerCashFlowRaw(201L, 2000L, "Withdrawal", -50m), out _, out _), "R1_W9_Accept_Withdrawal");
            check(CleanSlateBrokerLedgerBridge.TryParseCashFlow(
                new CloudBrokerCashFlowRaw(202L, 2000L, "Withdraw", 50m), out _, out _), "R1_W9_Accept_Withdraw");
        }

        // W10 & R1-B4: Zero fabricated StopLoss, real live Bid/Ask quotes, fail-closed quoteToEur.
        {
            var validPos = new CloudBrokerOpenPositionRaw(
                "POS-LIVE", "EURUSD", "FX_USD", "TREND", 1, 1000m, 1000L,
                EntryPrice: 1.1000m, StopPrice: 1.0950m, AdverseSlippagePrice: 0.0001m,
                EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.005m, CanCrossClose: false,
                EntryCostEur: 0.1m, CloseCostEur: 0.1m, MinimumCommissionEur: 0m,
                SwapPerDayPerUnitEur: 0m, MarginEur: 10m, FloatingNetProfitEur: 5m);
            var liveQuote = ToCloudBar(MakeReplayBar(2000L, "EURUSD", "FX_USD", 1.1050m, 1.1052m));
            var liveBars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal) { ["EURUSD"] = liveQuote };

            // Missing live quote -> fail-closed (NEVER fall back to EntryPrice!)
            check(!CleanSlateBrokerLedgerBridge.TryBuildOpenExposures([validPos], null, out _, out var noQuoteErr) &&
                  noQuoteErr is not null && noQuoteErr.Contains("OPEN_POSITION_MISSING_LIVE_QUOTE", StringComparison.Ordinal),
                  "R1_W10_MissingQuoteFailClosed");

            // With live quote -> ReferencePrice == live Bid (1.1050), ObservedMarketPrice == live Mid (1.1051), NOT EntryPrice (1.1000)
            check(CleanSlateBrokerLedgerBridge.TryBuildOpenExposures([validPos], liveBars, out var exps, out _) &&
                  exps.Count == 1 && exps[0].ReferencePrice == 1.1050m && exps[0].ObservedMarketPrice == 1.1051m,
                  "R1_W10_UsesLiveBidAndObservedPrice");

            // Missing StopLoss (StopPrice == 0m) -> fail-closed + FloorGuardCloseIds includes POS-NO-SL
            var noSlPos = validPos with { PositionId = "POS-NO-SL", StopPrice = 0m };
            var ledgerNoSl = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 2000L, 300m, 300m, 10m, 290m,
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), [noSlPos]);
            var rNoSl = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(ledgerNoSl, 300m, liveBars);
            check(rNoSl.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  !rNoSl.CanOpenNewRisk &&
                  rNoSl.HaltReason is not null && rNoSl.HaltReason.Contains("STOPLOSS", StringComparison.Ordinal) &&
                  rNoSl.ImmediateFloorGuardCloseIds.Count == 1 && rNoSl.ImmediateFloorGuardCloseIds[0] == "POS-NO-SL",
                  "R1_B4_MissingStopLossFailClosed");

            // Missing/invalid quoteToEur (EurPerUnitPerPrice <= 0m) -> fail-closed + FloorGuardCloseIds includes POS-NO-FX
            var noFxPos = validPos with { PositionId = "POS-NO-FX", EurPerUnitPerPrice = 0m };
            var ledgerNoFx = ledgerNoSl with { OpenPositions = [noFxPos] };
            var rNoFx = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(ledgerNoFx, 300m, liveBars);
            check(rNoFx.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  !rNoFx.CanOpenNewRisk &&
                  rNoFx.HaltReason is not null && rNoFx.HaltReason.Contains("QUOTE_TO_EUR", StringComparison.Ordinal) &&
                  rNoFx.ImmediateFloorGuardCloseIds.Count == 1 && rNoFx.ImmediateFloorGuardCloseIds[0] == "POS-NO-FX",
                  "R1_B4_MissingQuoteToEurFailClosed");
        }

        // R1-M1: InferPreCashFlowEquityEur preserves <= 0m; valid on initial funding deposit (== 0m),
        // fail-closed on post-initial transactions (NON_POSITIVE_PRE_CASH_FLOW_EQUITY).
        {
            var initPre = CleanSlateBrokerLedgerBridge.InferPreCashFlowEquityEur("Deposit", 300m, 300d);
            check(initPre == 0m, "R1_M1_InitialFundingPreEqZero");
            var initLedger = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 1000L, 300m, 300m, 0m, 300m,
                CashFlows: [new CloudBrokerCashFlowRaw(1L, 1000L, "Deposit", 300m, BalanceAfterEur: 300m, PreCashFlowEquityEur: initPre)],
                ClosedDeals: Array.Empty<CloudBrokerDealRaw>(),
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());
            var rInit = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(initLedger);
            check(rInit.State == CloudStatelessOperationalState.Operational, "R1_M1_InitialFundingPreEqZeroValid");

            // Post-initial deposit +50 EUR with corrupted post-equity 40 EUR -> inferredPre = -10m -> fail-closed!
            var badPre = CleanSlateBrokerLedgerBridge.InferPreCashFlowEquityEur("Deposit", 50m, 40d);
            check(badPre == -10m, "R1_M1_CorruptedPreEqPreserved");
            var badPostLedger = initLedger with
            {
                CapturedAtUtcMs = 2000L, BalanceEur = 350m, EquityEur = 350m, FreeMarginEur = 350m,
                CashFlows =
                [
                    new CloudBrokerCashFlowRaw(1L, 1000L, "Deposit", 300m, BalanceAfterEur: 300m, PreCashFlowEquityEur: 0m),
                    new CloudBrokerCashFlowRaw(2L, 2000L, "Deposit", 50m, BalanceAfterEur: 350m, PreCashFlowEquityEur: badPre),
                ],
            };
            var rBadPost = new CleanSlateCloudStatelessAdapter().ReconstructFromBrokerLedger(badPostLedger);
            check(rBadPost.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  rBadPost.HaltReason == "NON_POSITIVE_PRE_CASH_FLOW_EQUITY",
                  "R1_M1_PostInitialNonPositivePreEqFailClosed");
        }

        // R1-m2: Immutability & non-truncation verification of already-seen transactions & deals in live delta.
        {
            var baseLedger = new CloudBrokerLedgerSnapshot(
                Binding, "EUR", 2000L, 350m, 350m, 0m, 350m,
                CashFlows: [new CloudBrokerCashFlowRaw(1L, 1000L, "Deposit", 300m, BalanceAfterEur: 300m)],
                ClosedDeals: [new CloudBrokerDealRaw(10L, 2000L, "EURUSD", 50m, BalanceAfterEur: 350m)],
                OpenPositions: Array.Empty<CloudBrokerOpenPositionRaw>());

            // 1. Mutated historical cash flow -> fail-closed
            var a1 = new CleanSlateCloudStatelessAdapter();
            a1.ReconstructFromBrokerLedger(baseLedger);
            var mutatedCf = baseLedger with
            {
                CashFlows = [new CloudBrokerCashFlowRaw(1L, 1000L, "Deposit", 310m, BalanceAfterEur: 310m)],
            };
            var s1 = a1.SynchronizeLiveLedgerDelta(mutatedCf);
            check(s1.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  s1.HaltReason is not null && s1.HaltReason.StartsWith("HISTORICAL_CASHFLOW_MUTATED:", StringComparison.Ordinal),
                  "R1_m2_MutatedCashFlowFailClosed");

            // 2. Missing historical cash flow -> fail-closed
            var a2 = new CleanSlateCloudStatelessAdapter();
            a2.ReconstructFromBrokerLedger(baseLedger);
            var missingCf = baseLedger with { CashFlows = Array.Empty<CloudBrokerCashFlowRaw>() };
            var s2 = a2.SynchronizeLiveLedgerDelta(missingCf);
            check(s2.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  s2.HaltReason == "HISTORICAL_CASHFLOW_MISSING",
                  "R1_m2_MissingCashFlowFailClosed");

            // 3. Mutated historical deal -> fail-closed
            var a3 = new CleanSlateCloudStatelessAdapter();
            a3.ReconstructFromBrokerLedger(baseLedger);
            var mutatedDeal = baseLedger with
            {
                ClosedDeals = [new CloudBrokerDealRaw(10L, 2000L, "EURUSD", 55m, BalanceAfterEur: 355m)],
            };
            var s3 = a3.SynchronizeLiveLedgerDelta(mutatedDeal);
            check(s3.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  s3.HaltReason is not null && s3.HaltReason.StartsWith("HISTORICAL_DEAL_MUTATED:", StringComparison.Ordinal),
                  "R1_m2_MutatedDealFailClosed");

            // 4. Missing historical deal -> fail-closed
            var a4 = new CleanSlateCloudStatelessAdapter();
            a4.ReconstructFromBrokerLedger(baseLedger);
            var missingDeal = baseLedger with { ClosedDeals = Array.Empty<CloudBrokerDealRaw>() };
            var s4 = a4.SynchronizeLiveLedgerDelta(missingDeal);
            check(s4.State == CloudStatelessOperationalState.HaltedFailClosed &&
                  s4.HaltReason == "HISTORICAL_DEAL_MISSING",
                  "R1_m2_MissingDealFailClosed");
        }

        // Public ApplyRealizedDealBatch phase-mismatch guard
        {
            var eng = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "BATCH_GUARD_TEST");
            bool threw = false;
            try
            {
                eng.ApplyRealizedDealBatch(
                [
                    new BrokerRealizedDeal(1L, 1000L, "EURUSD", -5m, 295m, false),
                    new BrokerRealizedDeal(2L, 2000L, "GBPUSD", -5m, 290m, false),
                ]);
            }
            catch (ArgumentException)
            {
                threw = true;
            }
            check(threw && !eng.IsValid && eng.FailureReason == "DEAL_BATCH_PHASE_MISMATCH", "R1_B1_PublicBatchPhaseMismatchFailClosed");
        }
    }

    private static void CheckAccessRightsNoneAndZeroExecutableLocalStorage(Action<bool, string> check)
    {
        var repoRoot = FindRepoRoot();
        check(repoRoot is not null, "CloudSecurity_RepoRootFound");
        if (repoRoot is null) return;

        var cloudDir = Path.Combine(repoRoot, "src", "Mxm.Cloud");
        var mxmCloudPath = Path.Combine(cloudDir, "MxmCloud.cs");
        check(File.Exists(mxmCloudPath), "CloudSecurity_MxmCloudExists");

        var mxmCloudSrc = File.ReadAllText(mxmCloudPath);
        check(mxmCloudSrc.Contains("AccessRights = AccessRights.None", StringComparison.Ordinal), "CloudSecurity_AccessRightsNone");
        check(!mxmCloudSrc.Contains("AccessRights.FullAccess", StringComparison.Ordinal), "CloudSecurity_NoFullAccess");

        var csFiles = Directory.GetFiles(cloudDir, "*.cs", SearchOption.TopDirectoryOnly);
        check(csFiles.Length >= 10, "CloudSecurity_CloudFilesEnumerated");
        foreach (var file in csFiles)
        {
            var codeOnly = StripCSharpCommentsAndStringLiterals(File.ReadAllText(file));
            var hasExecLocalStorage = codeOnly.Contains("LocalStorage", StringComparison.Ordinal);
            check(!hasExecLocalStorage, $"CloudSecurity_ZeroExecutableLocalStorage_{Path.GetFileName(file)}");
        }
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "Mxm.Cloud")))
                return dir.FullName;
            dir = dir.Parent;
        }
        var cwd = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (cwd is not null)
        {
            if (Directory.Exists(Path.Combine(cwd.FullName, "src", "Mxm.Cloud")))
                return cwd.FullName;
            cwd = cwd.Parent;
        }
        return null;
    }

    private static string StripCSharpCommentsAndStringLiterals(string src)
    {
        var sb = new StringBuilder(src.Length);
        int i = 0;
        int n = src.Length;
        while (i < n)
        {
            char c = src[i];
            if (c == '/' && i + 1 < n && src[i + 1] == '/')
            {
                i += 2;
                while (i < n && src[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < n && src[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < n && !(src[i] == '*' && src[i + 1] == '/')) i++;
                i += 2;
                continue;
            }
            if (c == '@' && i + 1 < n && src[i + 1] == '"')
            {
                i += 2;
                while (i < n)
                {
                    if (src[i] == '"')
                    {
                        if (i + 1 < n && src[i + 1] == '"') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                sb.Append(' ');
                continue;
            }
            if (c == '"')
            {
                i++;
                while (i < n)
                {
                    if (src[i] == '\\') { i += 2; continue; }
                    if (src[i] == '"') { i++; break; }
                    i++;
                }
                sb.Append(' ');
                continue;
            }
            if (c == '\'')
            {
                i++;
                while (i < n)
                {
                    if (src[i] == '\\') { i += 2; continue; }
                    if (src[i] == '\'') { i++; break; }
                    i++;
                }
                sb.Append(' ');
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static CleanSlateReplayBar MakeReplayBar(long ts, string symbol, string factor, decimal bid, decimal ask) =>
        new(
            TimestampUtcMs: ts,
            Symbol: symbol,
            AssetClass: "FX",
            Factor: factor,
            Family: "TREND",
            Bid: bid,
            Ask: ask,
            High: ask + 0.0010m,
            Low: bid - 0.0010m,
            EurPerUnitPerPrice: 1.0m,
            MarginPerUnitEur: 0.03m,
            EntryCostPerUnitEur: 0.0001m,
            CloseCostPerUnitEur: 0.0001m,
            AdverseSlippagePrice: 0.0001m,
            GapFractionQ99: 0.002m,
            CanCrossClose: false,
            MinVolumeUnits: 100m,
            VolumeStepUnits: 100m,
            MaxVolumeUnits: 100000m,
            CostBps: 2.0,
            ObservedMarketPrice: (bid + ask) / 2m,
            MinimumCommissionEur: 0m,
            SwapPerDayPerUnitEur: 0m);

    private static CloudBarQuote ToCloudBar(CleanSlateReplayBar b) =>
        new(
            TimestampUtcMs: b.TimestampUtcMs,
            Symbol: b.Symbol,
            AssetClass: b.AssetClass,
            Factor: b.Factor,
            Family: b.Family,
            Bid: b.Bid,
            Ask: b.Ask,
            High: b.High,
            Low: b.Low,
            EurPerUnitPerPrice: b.EurPerUnitPerPrice,
            MarginPerUnitEur: b.MarginPerUnitEur,
            EntryCostPerUnitEur: b.EntryCostPerUnitEur,
            CloseCostPerUnitEur: b.CloseCostPerUnitEur,
            AdverseSlippagePrice: b.AdverseSlippagePrice,
            GapFractionQ99: b.GapFractionQ99,
            CanCrossClose: b.CanCrossClose,
            MinVolumeUnits: b.MinVolumeUnits,
            VolumeStepUnits: b.VolumeStepUnits,
            MaxVolumeUnits: b.MaxVolumeUnits,
            CostBps: b.CostBps,
            ObservedMarketPrice: b.ObservedMarketPrice,
            MinimumCommissionEur: b.MinimumCommissionEur,
            SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur,
            Open: b.Open,
            IntrabarRangeObserved: true); // IA-1285-m4: Replay bars carry the real observed bar range (explicit opt-in)

    private static CleanSlateCandidate MakeDeterministicCandidate(
        string symbol, string factor, string family, decimal entryPrice, decimal eurPerUnitPerPrice,
        decimal marginPerUnitEur, decimal entryCostPerUnitEur, decimal closeCostPerUnitEur,
        decimal adverseSlippagePrice, decimal gapFractionQ99, bool canCrossClose,
        decimal minVol, decimal volStep, decimal maxVol, decimal? observedMarketPrice) =>
        new(
            Symbol: symbol,
            Factor: factor,
            Family: family,
            Direction: 1,
            ReferencePrice: entryPrice,
            StopDistancePrice: 0.0050m,
            AdverseSlippagePrice: adverseSlippagePrice,
            EurPerUnitPerPrice: eurPerUnitPerPrice,
            GapFractionQ99: gapFractionQ99,
            CanCrossClose: canCrossClose,
            EntryCostPerUnitEur: entryCostPerUnitEur,
            CloseCostPerUnitEur: closeCostPerUnitEur,
            ExpectedGrossPerUnitEur: 0.0060m,
            ExpectedCostPerUnitEur: entryCostPerUnitEur + closeCostPerUnitEur,
            SigmaCyclePerUnitEur: 0.0040m,
            MarginPerUnitEur: marginPerUnitEur,
            MinVolumeUnits: minVol,
            VolumeStepUnits: volStep,
            MaxVolumeUnits: maxVol,
            ScoreLowerBound: 0.25,
            ObservedMarketPrice: observedMarketPrice);
}
