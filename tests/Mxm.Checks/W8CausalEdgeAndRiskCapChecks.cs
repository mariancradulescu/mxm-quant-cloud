// MXM Val 8 — Unit & Adversarial Checks for Components E, C, A, B, D + Core Parity + R1-m1.
// Synthetic checks only; nothing here is an economic qualification.
#nullable enable
using System;
using Mxm.Core.CleanSlate;

internal static class W8CausalEdgeAndRiskCapChecks
{
    public static void Run(Action<bool, string> check)
    {
        // =====================================================================
        // 1. R1-m1: MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle
        // =====================================================================
        var baseCand = new MultiFamilySignalCandidate(
            Symbol: "SYNTH_A",
            FamilyId: MultiFamilyCausalSignalEngine.FamilyMhTsr,
            Timeframe: CausalTimeframe.H1,
            Direction: 1,
            RawStrength: 1.5d,
            ExpectedGrossEdgeBps: 30d,
            EstimatedCostBps: 8d,
            ExpectedNetEdgeBps: 22d,
            EstimatedVolatilityBps: 40d,
            SuggestedStopDistanceFraction: 0.01d,
            SuggestedHorizonBars: 8,
            SuggestedHorizonHours: 8,
            Confidence: 0.65d,
            DecisionTimeUtcMs: 1_736_121_600_000L);

        check(MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(baseCand),
            "W8_R1M1_VALID_CANDIDATE_ADMITTED");
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(baseCand with { ExpectedGrossEdgeBps = 0d, EstimatedCostBps = 0d, ExpectedNetEdgeBps = 0d }),
            "W8_R1M1_ZERO_GROSS_REJECTED");
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(baseCand with { ExpectedGrossEdgeBps = -5d }),
            "W8_R1M1_NEGATIVE_GROSS_REJECTED");
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(baseCand with { ExpectedGrossEdgeBps = 25d, EstimatedCostBps = 8d, ExpectedNetEdgeBps = 20d }),
            "W8_R1M1_INCONSISTENT_NET_GT_GROSS_MINUS_COST_REJECTED");
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(baseCand with { ExpectedGrossEdgeBps = double.NaN }),
            "W8_R1M1_NAN_GROSS_FAIL_CLOSED");
        check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(baseCand with { EstimatedCostBps = -1d }),
            "W8_R1M1_NEGATIVE_COST_FAIL_CLOSED");

        // =====================================================================
        // 2. Component A (Core parity): Scale-invariant PassesExecutionUnitEconomicsGate
        // =====================================================================
        var cfg = new ExecutionUnitEconomicsConfig();
        // Same bps & Net/WCL ratio across 1x (300 EUR scale) and 10x (3,000 EUR scale) -> identical verdict!
        var scale300Pass = new ExecutionUnitEconomicsInput(
            ExpectedGrossEdgeBps: 14.0d, TrueRoundTripCostBps: 5.0d,
            GrossTotalEur: 0.14m, TrueFrictionTotalEur: 0.05m, MinLotWclEur: 4.0m,
            ExecutionVolumeUnits: 1m, MinVolumeUnits: 1m, IsBreakerMinVolume: false);
        var scale3000Pass = new ExecutionUnitEconomicsInput(
            ExpectedGrossEdgeBps: 14.0d, TrueRoundTripCostBps: 5.0d,
            GrossTotalEur: 1.40m, TrueFrictionTotalEur: 0.50m, MinLotWclEur: 40.0m,
            ExecutionVolumeUnits: 10m, MinVolumeUnits: 10m, IsBreakerMinVolume: false);
        // Even tiny notional (0.014 EUR gross, 0.005 EUR cost, 0.40 EUR WCL -> Net/WCL = 0.0225 >= 0.015) passes without 0.05 EUR distortion!
        var tinyNotionalPass = new ExecutionUnitEconomicsInput(
            ExpectedGrossEdgeBps: 14.0d, TrueRoundTripCostBps: 5.0d,
            GrossTotalEur: 0.014m, TrueFrictionTotalEur: 0.005m, MinLotWclEur: 0.40m,
            ExecutionVolumeUnits: 1m, MinVolumeUnits: 1m, IsBreakerMinVolume: false);

        check(CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(scale300Pass, cfg, out _) &&
              CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(scale3000Pass, cfg, out _) &&
              CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(tinyNotionalPass, cfg, out _),
            "W8_EXEC_GATE_SCALE_INVARIANT_NO_0_05_EUR_DISTORTION");

        // Large notional with huge WCL (e.g. min-lot FX with Net=0.10 EUR but WCL=30 EUR -> 0.0033 < 0.015) REJECTED!
        var hugeWclReject = new ExecutionUnitEconomicsInput(
            ExpectedGrossEdgeBps: 14.0d, TrueRoundTripCostBps: 5.0d,
            GrossTotalEur: 0.14m, TrueFrictionTotalEur: 0.04m, MinLotWclEur: 30.0m,
            ExecutionVolumeUnits: 1m, MinVolumeUnits: 1m, IsBreakerMinVolume: false);
        check(!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(hugeWclReject, cfg, out var wclRej) &&
              wclRej == CausalUnitEconomicsGovernance.RejectNetToWclRatio,
            "W8_EXEC_GATE_REJECTS_LOW_NET_TO_WCL_RATIO");

        // Breaker requires stricter K (2.00) and MinNetBps (3.5)
        var marginalForBreaker = new ExecutionUnitEconomicsInput(
            ExpectedGrossEdgeBps: 9.0d, TrueRoundTripCostBps: 5.0d,
            GrossTotalEur: 0.09m, TrueFrictionTotalEur: 0.05m, MinLotWclEur: 2.0m,
            ExecutionVolumeUnits: 1m, MinVolumeUnits: 1m, IsBreakerMinVolume: true);
        check(!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(marginalForBreaker, cfg, out var brkRej) &&
              brkRej == CausalUnitEconomicsGovernance.RejectBreakerHurdle,
            "W8_EXEC_GATE_BREAKER_STRICTER_HURDLE");

        // Invalid / NaN inputs fail closed
        check(!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
            scale300Pass with { ExpectedGrossEdgeBps = double.NaN }, cfg, out var nanRej) &&
              nanRej == CausalUnitEconomicsGovernance.RejectInvalidInput,
            "W8_EXEC_GATE_NAN_FAIL_CLOSED");

        // =====================================================================
        // 3. Component A: CausalOnlineEdgeCalibrator (Zero prior, convergence, StopTail, Anti-lookahead)
        // =====================================================================
        var cal = new CausalOnlineEdgeCalibrator();
        var est0 = cal.CalibrateGrossEdgeBps("MH-TSR", "H1", CausalVolatilityRegime.Mid, 30d);
        check(est0.InputValid && est0.EffectiveObservations == 0d && est0.CalibratedGrossEdgeBps == 0d,
            "W8_CALIBRATOR_ZERO_PRIOR_AT_N0");

        // Strict anti-lookahead: future CloseTimeUtcMs > decisionTimeUtcMs MUST be ignored
        var acceptedFuture = cal.ObserveIfMatured(
            new EdgeCalibrationObservation("MH-TSR", "H1", CausalVolatilityRegime.Mid, 25d, 40d, CloseTimeUtcMs: 5000L),
            decisionTimeUtcMs: 4000L);
        check(!acceptedFuture && cal.TotalObserved == 0 && cal.IgnoredFutureObservations == 1,
            "W8_CALIBRATOR_STRICT_ANTI_LOOKAHEAD");

        // Feed 120 matured positive observations -> converges smoothly toward realized gross edge (~20 bps)
        for (var i = 0; i < 120; i++)
        {
            var tClose = 1000L + i * 100L;
            var pred = 15d + (i % 5) * 3d;
            var real = 0.8d * pred + 4d; // ~16..26 bps
            cal.ObserveIfMatured(new EdgeCalibrationObservation("MH-TSR", "H1", CausalVolatilityRegime.Mid, pred, real, tClose), tClose);
        }
        var est120 = cal.CalibrateGrossEdgeBps("MH-TSR", "H1", CausalVolatilityRegime.Mid, 24d);
        check(est120.InputValid && est120.CalibratedGrossEdgeBps > 12d && est120.CalibratedGrossEdgeBps < 26d && est120.EffectiveObservations > 40d,
            "W8_CALIBRATOR_CONVERGES_TO_REALIZED_EDGE");

        // StopTailCostBps_EWMA & TrueRoundTripCostBps (XIX-A v2)
        var priorTail = cal.GetStopTailCostBps("SYM_X", currentSpreadBps: 4.0d);
        check(Math.Abs(priorTail - 1.0d) < 1e-9d, "W8_CALIBRATOR_STOP_TAIL_CONSERVATIVE_PRIOR");
        for (var i = 0; i < 40; i++)
            cal.ObserveStopTailIfMatured("SYM_X", 8.0d, 1000L + i, 2000L);
        var updatedTail = cal.GetStopTailCostBps("SYM_X", currentSpreadBps: 4.0d);
        var trueCost = cal.ComputeTrueRoundTripCostBps(spreadBps: 4d, commissionBps: 1d, adverseSwapBps: 0.5d, slippageBps: 0.5d, stopTailKey: "SYM_X");
        check(updatedTail > priorTail && updatedTail < 8.0d && Math.Abs(trueCost - (4d + 1d + 0.5d + 1.0d + updatedTail)) < 1e-9d,
            "W8_CALIBRATOR_TRUE_COST_INCLUDES_STOP_TAIL_EWMA");
        check(!cal.ObserveStopTailIfMatured("SYM_X", 10d, closeTimeUtcMs: 9999L, decisionTimeUtcMs: 5000L),
            "W8_CALIBRATOR_STOP_TAIL_ANTI_LOOKAHEAD");

        // =====================================================================
        // 4. Component B: CausalUnitEconomicsAdapter (Soft-demote, Re-admit, Spread & Friction/Vol filters)
        // =====================================================================
        var adapter = new CausalUnitEconomicsAdapter();
        // Anti-lookahead
        check(!adapter.ObserveEpisode(new UnitEconomicsObservation("SYM_B", "MH-TSR", "M15", -10d, 2d, 12d, 5000L, true), 4000L) &&
              adapter.IgnoredFutureObservations == 1,
            "W8_ADAPTER_STRICT_ANTI_LOOKAHEAD");

        // Warmup neutral before MinObservationsForDemote
        var evalWarm = adapter.EvaluateTuple("SYM_B", "MH-TSR", "M15");
        check(evalWarm.Admitted && !evalWarm.IsDemoted && evalWarm.TrustMultiplier == 1.0d,
            "W8_ADAPTER_WARMUP_NEUTRAL");

        // Feed 15 strongly negative matured episodes -> soft-demote triggered
        for (var i = 0; i < 15; i++)
            adapter.ObserveEpisode(new UnitEconomicsObservation("SYM_B", "MH-TSR", "M15", -10d + (i % 3), 2d, 12d, 1000L + i, true), 2000L);
        var evalDemoted = adapter.EvaluateTuple("SYM_B", "MH-TSR", "M15");
        check(!evalDemoted.Admitted && evalDemoted.IsDemoted && evalDemoted.TrustMultiplier == 0d,
            "W8_ADAPTER_SOFT_DEMOTES_TOXIC_TUPLE");

        // Subsequent positive ShadowReplay episodes push EWMA mean >= ReadmitMinMeanNetBps -> automatic re-admission!
        for (var i = 0; i < 60; i++)
            adapter.ObserveEpisode(new UnitEconomicsObservation("SYM_B", "MH-TSR", "M15", +12d, 18d, 6d, 3000L + i, IsShadowEpisode: true), 4000L);
        var evalReadmit = adapter.EvaluateTuple("SYM_B", "MH-TSR", "M15");
        check(evalReadmit.Admitted && !evalReadmit.IsDemoted && evalReadmit.TrustMultiplier == 1.0d,
            "W8_ADAPTER_AUTO_READMITS_VIA_SHADOW_REPLAY");

        // Causal liquidity spread spike filter
        for (var i = 0; i < 20; i++) adapter.ObserveSpread("SYM_B", 2.0d);
        check(adapter.PassesLiquiditySpreadFilter("SYM_B", 3.5d) &&
              !adapter.PassesLiquiditySpreadFilter("SYM_B", 4.5d) &&
              !adapter.PassesLiquiditySpreadFilter("SYM_B", double.NaN),
            "W8_ADAPTER_LIQUIDITY_SPREAD_SPIKE_FILTER");

        // Causal friction-to-volatility filter: TrueCostBps / (sigma_H * 10_000) <= 0.25
        check(CausalUnitEconomicsAdapter.PassesFrictionToVolatilityFilter(trueRoundTripCostBps: 10d, sigmaHorizonFraction: 0.005d) && // 10 / 50 = 0.20 <= 0.25
              !CausalUnitEconomicsAdapter.PassesFrictionToVolatilityFilter(trueRoundTripCostBps: 15d, sigmaHorizonFraction: 0.005d) && // 15 / 50 = 0.30 > 0.25
              !CausalUnitEconomicsAdapter.PassesFrictionToVolatilityFilter(10d, 0d) &&
              !CausalUnitEconomicsAdapter.PassesFrictionToVolatilityFilter(double.NaN, 0.01d),
            "W8_ADAPTER_FRICTION_TO_VOLATILITY_FILTER");

        // =====================================================================
        // 5. Component C & D: SinglePositionWclCap + Progressive DD-Throttle + MinHoldingBarsBeforeRotation
        // =====================================================================
        // Dynamic capital SinglePositionWclCap = min(0.20 * (E - 0.72*P), 0.04 * E)
        var cap300 = CausalUnitEconomicsGovernance.ComputeSinglePositionWclCapEur(300m, 300m);     // min(16.8, 12.0) = 12.0
        var cap3000 = CausalUnitEconomicsGovernance.ComputeSinglePositionWclCapEur(3000m, 3000m);  // min(168, 120) = 120.0
        var capDd20 = CausalUnitEconomicsGovernance.ComputeSinglePositionWclCapEur(240m, 300m);    // room=24 -> min(4.8, 9.6) = 4.8
        check(cap300 == 12.0m && cap3000 == 120.0m && capDd20 == 4.8m &&
              CausalUnitEconomicsGovernance.ComputeSinglePositionWclCapEur(0m, 300m) == 0m,
            "W8_SINGLE_POSITION_WCL_CAP_DYNAMIC_FORMULA");

        // DD-Throttle monotonicity and capital-scale invariance (300 EUR vs 3,000 EUR)
        var t0 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(300m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);    // 0% DD
        var t10 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(270m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);   // 10% DD
        var t14 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(258m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);   // 14% DD
        var t14Big = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(2580m, 3000m, LegacyGovernanceConfigs.Val8DdThrottle); // 14% DD at 10x capital
        var t20 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(240m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);   // 20% DD
        var t22 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(234m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);   // 22% DD
        check(t0.InputValid && !t0.IsThrottled && t0.WclCapMultiplier == 1.0m &&
              !t10.IsThrottled && t10.WclCapMultiplier == 1.0m &&
              t14.IsThrottled && !t14.IsRecoveryMode && t14.WclCapMultiplier < 1.0m && t14.WclCapMultiplier > 0.50m &&
              t14.WclCapMultiplier == t14Big.WclCapMultiplier && Math.Abs(t14.MinNetBpsAdditive - t14Big.MinNetBpsAdditive) < 1e-12d &&
              t20.IsRecoveryMode && t20.WclCapMultiplier == 0.50m && t20.MinAdapterTrustMultiplier == 0.0d &&
              t22.IsRecoveryMode && t22.WclCapMultiplier == 0.50m,
            "W8_DD_THROTTLE_MONOTONE_AND_CAPITAL_SCALE_INVARIANT");
        check(!CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(-10m, 300m, LegacyGovernanceConfigs.Val8DdThrottle).InputValid,
            "W8_DD_THROTTLE_INVALID_INPUT_FAIL_CLOSED");

        // APM MinHoldingBarsBeforeRotation = 3 blocks rotation at HoldingBars=2, allows at HoldingBars=3
        var rotPosEarly = new OpenPositionSnapshot("P-ROT", "EURUSD", 1, 1000m, 1000m, 100m, 1.1m, 1.1m, 0m, 0m,
            5d, 0.20m, 1, 0.4d, 1d, 0.10m, 40d, 40d, 50m, 10m, HoldingBars: 2, BestUnrealizedNetEur: 0m, InitialExpectedEdgeEur: 0.50m);
        var strongComp = new CompetingCandidateSnapshot("XAUUSD", MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression, "H1", 1,
            ExpectedNetEdgeBps: 45d, ExpectedNetEdgeEur: 3.00m, RequiredMarginEur: 40m, RequiredRiskBudgetEur: 8m,
            RotationRoundTripCostEur: 0.20m, EntryCostBps: 2d);
        var decEarly = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            rotPosEarly, new[] { strongComp }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m));
        var decMature = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            rotPosEarly with { HoldingBars = 3 }, new[] { strongComp }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m));
        var decBadCfg = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
            rotPosEarly, Config: new ActivePositionManagementConfig { MinHoldingBarsBeforeRotation = -1 }));
        check(decEarly.InputValid && decEarly.Action == ActivePositionAction.Hold &&
              decMature.InputValid && decMature.Action == ActivePositionAction.Close && decMature.ReasonCode == "CLOSE_OPPORTUNITY_ROTATION" &&
              !decBadCfg.InputValid,
            "W8_APM_MIN_HOLDING_BARS_BEFORE_ROTATION");

        // =====================================================================
        // 6. Component E: ShadowCounterfactualReplay Multi-Family Tagging & Propagation
        // =====================================================================
        var sh = new ShadowCounterfactualReplay(new ShadowReplayConfig { FeatureDimension = 2, NumExperts = 2 });
        var enq = sh.EnqueueEpisode(new ShadowEpisodeCandidate(
            Symbol: "SYNTH_E", Direction: 1, HorizonBars: 4, EntryPrice: 100m, ExpectedCostBps: 3d,
            Features: new[] { 1d, 0.5d }, ExpertPredictionsBps: new[] { 15d, 10d },
            CreatedBarIndex: 10, MaturityBarIndex: 14, CreatedTimestampUtcMs: 1000L, Financing: null,
            FamilyId: MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression,
            Timeframe: "H4", PredictedGrossEdgeBps: 22.5d, VolatilityRatio: 1.35d));
        var mat = sh.OnBarClosed(14, new System.Collections.Generic.Dictionary<string, ShadowClosedQuote>
        {
            ["SYNTH_E"] = new ShadowClosedQuote("SYNTH_E", 100.30m, 1.5d, 0.5d, 0d, 0.5d)
        });
        check(enq && mat.Count == 1 &&
              mat[0].FamilyId == MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression &&
              mat[0].Timeframe == "H4" &&
              Math.Abs(mat[0].PredictedGrossEdgeBps - 22.5d) < 1e-9d &&
              Math.Abs(mat[0].VolatilityRatio - 1.35d) < 1e-9d,
            "W8_SHADOW_REPLAY_MULTIFAMILY_TAG_PROPAGATION");

        // =====================================================================
        // 7. Determinism check: 2 identical runs produce bit-for-bit identical estimates
        // =====================================================================
        var calA = new CausalOnlineEdgeCalibrator();
        var calB = new CausalOnlineEdgeCalibrator();
        for (var i = 0; i < 30; i++)
        {
            var obs = new EdgeCalibrationObservation("F1", "H1", CausalVolatilityRegime.Low, 18d + i * 0.2d, 15d + (i % 4) * 2d, 100L + i);
            calA.ObserveIfMatured(obs, 500L);
            calB.ObserveIfMatured(obs, 500L);
        }
        var rA = calA.CalibrateGrossEdgeBps("F1", "H1", CausalVolatilityRegime.Low, 20d);
        var rB = calB.CalibrateGrossEdgeBps("F1", "H1", CausalVolatilityRegime.Low, 20d);
        check(rA == rB, "W8_CALIBRATOR_STRICT_DETERMINISM");

        // =====================================================================
        // 8. R2 Adversarial Witness R1-M1: Multi-lot SinglePositionWclCap + DD-Throttle
        //    proving NativeContinuousRiskAllocator cannot bypass WCL cap via VolumeUnits > minU
        // =====================================================================
        var peak300 = ReconstructedPeakState.Known(300m, "SYNTH");
        var allocNormal = new NativeContinuousRiskAllocator(peak300, ContinuousRiskConfig.Canonical);
        var capNormal = CausalUnitEconomicsGovernance.ComputeSinglePositionWclCapEur(300m, 300m); // 12.00 EUR
        var perUnitR1M1 = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(
            allocNormal.Config, "energy", "SYNTH_OIL", 80m, 0.80m, 0.05m, 0.90m, 0.030m, true, 0.01m, 0.01m);
        // Uncapped allocator would allocate multiple lots exceeding 12.00 EUR WCL
        var uncappedCand = new CleanSlateCandidate("SYNTH_OIL", "energy", "MH-TSR", 1, 80m, 0.80m, 0.05m, 0.90m,
            0.030m, true, 0.01m, 0.01m, ExpectedGrossPerUnitEur: 1.20m, ExpectedCostPerUnitEur: 0.10m,
            SigmaCyclePerUnitEur: 0.50m, MarginPerUnitEur: 2.0m, MinVolumeUnits: 1m, VolumeStepUnits: 1m,
            MaxVolumeUnits: 100m, ScoreLowerBound: 1.5d, ObservedMarketPrice: 80m);
        var uncappedDec = allocNormal.Evaluate(300m, 0m, Array.Empty<CleanSlateExposure>(), uncappedCand, null);
        var capMaxNormal = CausalUnitEconomicsGovernance.ComputeMaxVolumeForWclCap(capNormal, perUnitR1M1, 1m, 1m, 100m);
        var cappedDec = allocNormal.Evaluate(300m, 0m, Array.Empty<CleanSlateExposure>(), uncappedCand with { MaxVolumeUnits = capMaxNormal }, null);
        check(uncappedDec.Admitted && uncappedDec.WorstCaseNewEur > capNormal &&
              cappedDec.Admitted && cappedDec.VolumeUnits == capMaxNormal && cappedDec.WorstCaseNewEur <= capNormal &&
              (capMaxNormal + 1m) * perUnitR1M1 > capNormal,
            "W8_R2_R1M1_MULTILOT_CAPPED_AT_SINGLE_POSITION_WCL_CAP");

        // Same scenario under DD-Throttle (16% DD -> eq=252, peak=300, WclCapMultiplier < 1.0)
        var thr16 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(252m, 300m, LegacyGovernanceConfigs.Val8DdThrottle);
        var capThr16 = CausalUnitEconomicsGovernance.ComputeSinglePositionWclCapEur(252m, 300m, wclCapMultiplier: thr16.WclCapMultiplier);
        var capMaxThr16 = CausalUnitEconomicsGovernance.ComputeMaxVolumeForWclCap(capThr16, perUnitR1M1, 1m, 1m, 100m);
        var cappedDecThr = allocNormal.Evaluate(252m, 0m, Array.Empty<CleanSlateExposure>(), uncappedCand with { MaxVolumeUnits = capMaxThr16 }, null);
        check(thr16.IsThrottled && capMaxThr16 >= 1m && capMaxThr16 < capMaxNormal &&
              cappedDecThr.Admitted && cappedDecThr.WorstCaseNewEur <= capThr16,
            "W8_R2_R1M1_DD_THROTTLE_MULTILOT_CAPPED");

        // When even minU exceeds cap -> ComputeMaxVolumeForWclCap returns 0m fail-closed
        var impossibleCap = CausalUnitEconomicsGovernance.ComputeMaxVolumeForWclCap(1.0m, perUnitR1M1, 1m, 1m, 100m);
        check(impossibleCap == 0m, "W8_R2_R1M1_MIN_LOT_EXCEEDING_CAP_RETURNS_ZERO_FAIL_CLOSED");

        // =====================================================================
        // 9. R2 Adversarial Witness R1-m1: OverflowException & Poisoned DdThrottle fail-closed
        // =====================================================================
        var threwAny = false;
        bool rOvf1 = true, rOvf2 = true, rOvf3 = true, rNanDd = true, rInfDd = true, rNegDd = true, rNegK = true, rDecOvf = true;
        string rejOvf1 = "", rejNanDd = "", rejNegDd = "", rejDecOvf = "";
        try
        {
            rOvf1 = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
                scale300Pass, new ExecutionUnitEconomicsConfig { NormalGrossToFrictionMultiple = 1e30d }, out rejOvf1);
            rOvf2 = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
                scale300Pass, new ExecutionUnitEconomicsConfig { NormalGrossToFrictionMultiple = double.MaxValue }, out _);
            rOvf3 = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
                scale300Pass with { ExpectedGrossEdgeBps = double.PositiveInfinity }, cfg, out _);
            var nanDd = new ProgressiveDdThrottleResult(0.12d, 0.80m, double.NaN, double.NaN, 0d, true, false, InputValid: true);
            rNanDd = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
                scale300Pass with { DdThrottle = nanDd }, cfg, out rejNanDd);
            var infDd = new ProgressiveDdThrottleResult(0.12d, 0.80m, double.PositiveInfinity, 0d, 0d, true, false, InputValid: true);
            rInfDd = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
                scale300Pass with { DdThrottle = infDd }, cfg, out _);
            var negDd = new ProgressiveDdThrottleResult(0.12d, 0.80m, -100d, -5d, 0d, true, false, InputValid: true);
            rNegDd = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
                scale300Pass with { ExpectedGrossEdgeBps = 6d, TrueRoundTripCostBps = 5d, GrossTotalEur = 0.06m, TrueFrictionTotalEur = 0.05m, DdThrottle = negDd },
                cfg, out rejNegDd);
            var negKOnly = new ProgressiveDdThrottleResult(0.12d, 0.80m, 0d, -0.5d, 0d, true, false, InputValid: true);
            rNegK = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(
                scale300Pass with { DdThrottle = negKOnly }, cfg, out _);
            var extremeDecInput = scale300Pass with { TrueFrictionTotalEur = decimal.MaxValue / 1.5m, GrossTotalEur = decimal.MaxValue };
            rDecOvf = CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(extremeDecInput, cfg, out rejDecOvf);
        }
        catch (Exception)
        {
            threwAny = true;
        }
        check(!threwAny &&
              !rOvf1 && rejOvf1 == CausalUnitEconomicsGovernance.RejectInvalidInput &&
              !rOvf2 && !rOvf3 &&
              !rNanDd && rejNanDd == CausalUnitEconomicsGovernance.RejectInvalidInput &&
              !rInfDd &&
              !rNegDd && rejNegDd == CausalUnitEconomicsGovernance.RejectInvalidInput &&
              !rNegK &&
              !rDecOvf && rejDecOvf == CausalUnitEconomicsGovernance.RejectInvalidInput,
            "W8_R2_R1m1_NO_OVERFLOW_AND_POISON_DD_THROTTLE_FAIL_CLOSED");
    }
}
