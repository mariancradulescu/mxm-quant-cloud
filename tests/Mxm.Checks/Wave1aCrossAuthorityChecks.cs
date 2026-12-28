// MXM Wave 1A (T2): cross-authority oracle checks for the single Core economic authority.
// Every check compares, with exact decimal equality (divergence 0), what a component computes against the single
// Core function it must call (NativeContinuousRiskAllocator / TrackACostAccounting / CleanSlateFamilyCircuitBreaker),
// plus adversarial witnesses where the previous parallel formulas would have produced a different answer.
// Synthetic, deterministic, no economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core.CleanSlate;

internal static class Wave1aCrossAuthorityChecks
{
    internal static int DistinctChecks { get; private set; }

    private static CleanSlateCandidate Cand(decimal minU, decimal maxU, decimal gross = 0.0030m, decimal entryCpu = 0.00003m, decimal closeCpu = 0.00003m) => new(
        Symbol: "EURUSD", Factor: "FX_USD", Family: "TREND", Direction: 1, ReferencePrice: 1.1000m, StopDistancePrice: 0.0050m,
        AdverseSlippagePrice: 0.0001m, EurPerUnitPerPrice: 0.90m, GapFractionQ99: 0.005m, CanCrossClose: true,
        EntryCostPerUnitEur: entryCpu, CloseCostPerUnitEur: closeCpu, ExpectedGrossPerUnitEur: gross,
        ExpectedCostPerUnitEur: entryCpu + closeCpu, SigmaCyclePerUnitEur: 0.004m, MarginPerUnitEur: 0.033m,
        MinVolumeUnits: minU, VolumeStepUnits: 1000m, MaxVolumeUnits: maxU, ScoreLowerBound: 0.5d, ObservedMarketPrice: 1.1000m);

    private static CleanSlateExposure Exp(string id, CleanSlateExposureKind kind, decimal vol, decimal refPx, decimal stop, decimal close, decimal entry, string factor = "FX_USD") =>
        new(id, "EURUSD", factor, "TREND", kind, vol, refPx, stop, 0.0001m, 0.90m, 0.005m, true, close, entry, vol * 0.033m, refPx);

    private static decimal PerUnit(CleanSlateCandidate c) => NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(
        ContinuousRiskConfig.Canonical, c.Factor, c.Symbol, 1m, c.StopDistancePrice, c.AdverseSlippagePrice, c.ReferencePrice,
        c.EurPerUnitPerPrice, c.GapFractionQ99, c.CanCrossClose, c.CloseCostPerUnitEur, c.EntryCostPerUnitEur);

    internal static void Run(Action<bool, string> check)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        void C(bool ok, string name) { names.Add(name); check(ok, name); }
        var cfg = ContinuousRiskConfig.Canonical;

        // ---- (1) Floor DD: one authority (E258 / D1) -------------------------------------------------------------
        {
            var ok = true;
            foreach (var peak in new[] { 300m, 400m, 1234.5678m })
            {
                var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(peak, "W1A_T2"));
                var eng = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, peak, "W1A_T2");
                ok &= al.FloorEur == NativeContinuousRiskAllocator.AdmissionFloorEur(peak) &&
                      NativeContinuousRiskAllocator.AdmissionFloorEur(peak) == 0.72m * peak &&
                      NativeContinuousRiskAllocator.HardDrawdownFloorEur(peak) == 0.70m * peak &&
                      eng.FloorEur == NativeContinuousRiskAllocator.AdmissionFloorEur(eng.EffectivePeakEquityEur) &&
                      eng.HardLimitFloorEur == NativeContinuousRiskAllocator.HardDrawdownFloorEur(eng.EffectivePeakEquityEur);
            }
            C(ok, "WAVE1A-T2-01: allocator F_t == cash-flow peak engine FloorEur == Core AdmissionFloorEur (0.72 x Peak); hard limit == Core HardDrawdownFloorEur (0.70 x Peak)");
        }

        var revBase = new CleanSlateFillRevalidationRequest(
            Symbol: "EURUSD", Factor: "FX_USD", Direction: 1, VolumeUnits: 1000m,
            DecisionEntryPrice: 1.1002m, StopPrice: 1.0952m, DecisionSpreadPrice: 0.0002m,
            CurrentBid: 1.1000m, CurrentAsk: 1.1002m, EurPerUnitPerPrice: 0.90m,
            AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.005m, CanCrossClose: false,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
            MinimumCommissionEur: 0.05m, EstimatedSwapPerUnitEur: 0m,
            PnlConversionFeeRate: 0.007m, IsEurQuoted: false, ExpectedGrossPerUnitEur: 0.0050m,
            CurrentEquityEur: 300m, EffectivePeakEquityEur: 300m, CurrentUsedMarginEur: 0m, CurrentFreeMarginEur: 300m,
            RequiredMarginForOrderEur: 33m, HeldPendingWorstCaseEur: 0m, ExistingFactorWorstCaseEur: 0m);
        var rev = CleanSlateFillRevalidator.Validate(revBase);
        C(rev.Passed && rev.PostFillDrawdownFloorEur == NativeContinuousRiskAllocator.AdmissionFloorEur(revBase.EffectivePeakEquityEur),
            $"WAVE1A-T2-02: fill revalidator post-fill floor == allocator F_t (Core AdmissionFloorEur), not 0.70 x Peak (floor={rev.PostFillDrawdownFloorEur})");

        // Adversarial: projected worst-case equity between 0.70 x Peak (210) and F_t (216) must be refused at fill, exactly as admission refuses it.
        {
            var heldForGap = 300m - 213m - rev.UpdatedWorstCaseLossEur;
            var mid = CleanSlateFillRevalidator.Validate(revBase with { HeldPendingWorstCaseEur = heldForGap });
            C(!mid.Passed && mid.Reason == CleanSlateFillRevalidator.ReasonRiskOrDdBreach && mid.ProjectedWorstCaseEquityEur == 213m &&
              mid.ProjectedWorstCaseEquityEur > NativeContinuousRiskAllocator.HardDrawdownFloorEur(300m),
                $"WAVE1A-T2-03: projected equity 213 EUR in (0.70P=210, F_t=216) is refused at fill (previously accepted against 0.70P) (reason={mid.Reason})");
        }

        // ---- (2) WCL: one kernel ---------------------------------------------------------------------------------
        {
            var fill = rev.ExecutableFillPrice;
            var effSlip = Math.Max(revBase.AdverseSlippagePrice, fill * cfg.MinAdverseSlippageFractionOfPrice);
            var priceLoss = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(cfg, revBase.Factor, revBase.Symbol, revBase.VolumeUnits,
                Math.Abs(fill - revBase.StopPrice), effSlip, fill, revBase.EurPerUnitPerPrice, revBase.GapFractionQ99, revBase.CanCrossClose, 0m, 0m);
            var oracle = priceLoss + priceLoss * revBase.PnlConversionFeeRate +
                TrackACostAccounting.EffectiveRoundTripCommissionEur(revBase.VolumeUnits * revBase.EntryCostPerUnitEur,
                    revBase.VolumeUnits * revBase.CloseCostPerUnitEur, revBase.MinimumCommissionEur);
            C(rev.UpdatedWorstCaseLossEur == oracle,
                $"WAVE1A-T2-04: fill revalidator WCL == Core effective WCL kernel + conversion fee + per-side commissions (rev={rev.UpdatedWorstCaseLossEur}, oracle={oracle})");
        }

        {
            var held = Exp("H1", CleanSlateExposureKind.Held, 1000m, 1.1000m, 1.0950m, 0.05m, 0m, "FX_EUR_CROSS");
            var pend = Exp("P1", CleanSlateExposureKind.Pending, 1000m, 1.1000m, 1.0960m, 0.05m, 0.03m, "FX_EUR_CROSS");
            var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "W1A_T2"));
            var c = Cand(1000m, 100_000m);
            var d = al.Evaluate(300m, 0m, new[] { held, pend }, c);
            var heldOracle = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(cfg, held) + NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(cfg, pend);
            C(d.Admitted && d.HeldPendingWorstCaseEur == heldOracle,
                $"WAVE1A-T2-05: allocator Held+Pending WCL == sum of Core EffectiveWorstCaseLossEur over the same book (APM / ranker budget source) (alloc={d.HeldPendingWorstCaseEur}, oracle={heldOracle}, reason={d.Reason})");
            C(d.Admitted && d.WorstCaseNewEur == PerUnit(c) * d.VolumeUnits,
                $"WAVE1A-T2-06: allocator new-exposure WCL == Core effective per-unit kernel x volume (alloc={d.WorstCaseNewEur}, vol={d.VolumeUnits})");
            var gov = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(cfg, c.Factor, c.Symbol, c.ReferencePrice, c.StopDistancePrice,
                c.AdverseSlippagePrice, c.EurPerUnitPerPrice, c.GapFractionQ99, c.CanCrossClose, c.EntryCostPerUnitEur, c.CloseCostPerUnitEur);
            C(gov == PerUnit(c), $"WAVE1A-T2-07: XIX-A governance per-unit WCL == allocator per-unit WCL (gov={gov}, alloc={PerUnit(c)})");
            var publicBase = NativeContinuousRiskAllocator.WorstCaseLoss(held);
            var kernelBase = NativeContinuousRiskAllocator.WorstCaseLossEur(held.VolumeUnits, Math.Abs(held.ReferencePrice - held.StopPrice),
                held.AdverseSlippagePrice, held.ReferencePrice, held.EurPerUnitPerPrice, held.GapFractionQ99, held.CloseCostEur, 0m);
            C(publicBase == kernelBase && NativeContinuousRiskAllocator.WorstCaseLossPerUnit(c) ==
                  NativeContinuousRiskAllocator.WorstCaseLossEur(1m, c.StopDistancePrice, c.AdverseSlippagePrice, c.ReferencePrice, c.EurPerUnitPerPrice, c.GapFractionQ99, c.CloseCostPerUnitEur, c.EntryCostPerUnitEur),
                "WAVE1A-T2-08: public base WorstCaseLoss / WorstCaseLossPerUnit are the same Core kernel");
        }

        // Adversarial: gap larger than the stop. Additive kernel (stop + slippage + gap) is strictly larger than max(stop, gap).
        {
            decimal v = 1000m, stop = 0.0010m, slip = 0.0001m, px = 1.1000m, cv = 0.90m, gap = 0.05m;
            var additive = NativeContinuousRiskAllocator.WorstCaseLossEur(v, stop, slip, px, cv, gap, 0m, 0m);
            var maxForm = (Math.Max(stop, px * gap) + slip) * v * cv;
            C(additive == v * (stop + slip) * cv + v * px * cv * gap && additive > maxForm,
                $"WAVE1A-T2-09: gap > stop: Core WCL is additive ({additive}) and exceeds the retired max(stop, gap) form ({maxForm})");
        }

        // Rotation candidate risk (Replay/Cloud pricing) == allocator effective WCL at the minimum lot.
        {
            var inp = new CleanSlateCompetingCandidateInput("EURUSD", 1.09995m, 1.10005m, 0.9m, 1000m, 0.0367m, 0.0001m, 0.0001m, 0.05m,
                0.0001m, 0.002m, 0m, 1320, DayOfWeek.Wednesday, false, 1_704_200_400_000L, Factor: "FX_USD");
            var sig = new CausalRlsSignalCandidate("EURUSD", "COMPACT", "H1", 24, 1, 40d, 1d, 39d, 1d, 0.004d, 0.01d, 1d, 50d, 50d, Array.Empty<double>());
            var snap = CleanSlateCompetingCandidatePricing.FromBarTerms(inp, sig);
            var mid = (inp.Bid + inp.Ask) / 2m;
            var stop = (decimal)sig.StopDistanceFraction * mid;
            var slip = Math.Max(inp.Ask - inp.Bid, Math.Max(inp.AdverseSlippagePrice, Math.Max(0.001m * stop, 0.00001m)));
            var entryComm = TrackACostAccounting.EffectiveSideCommissionEur(inp.EntryCostPerUnitEur * inp.MinVolumeUnits, inp.MinimumCommissionEur) / inp.MinVolumeUnits;
            var exitComm = TrackACostAccounting.EffectiveSideCommissionEur(inp.CloseCostPerUnitEur * inp.MinVolumeUnits, inp.MinimumCommissionEur) / inp.MinVolumeUnits;
            var oracle = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(cfg, "FX_USD", "EURUSD", inp.MinVolumeUnits, stop, slip, mid,
                inp.EurPerUnitPerPrice, inp.GapFractionQ99, true, exitComm * inp.MinVolumeUnits, entryComm * inp.MinVolumeUnits);
            C(snap is not null && snap.RequiredRiskBudgetEur == oracle,
                $"WAVE1A-T2-10: rotation candidate RequiredRiskBudgetEur (Replay/Cloud/Wave2 pricing) == Core effective WCL at the minimum lot (snap={snap?.RequiredRiskBudgetEur}, oracle={oracle})");
        }

        // ---- (3) Minimum commission: one per-side rule (E474 / E476) ---------------------------------------------
        C(TrackACostAccounting.EffectiveRoundTripCommissionEur(0.02m, 0.08m, 0.05m) == 0.13m &&
          TrackACostAccounting.EffectiveSideCommissionEur(0.02m, 0.05m) == 0.05m && TrackACostAccounting.EffectiveSideCommissionEur(0.08m, 0.05m) == 0.08m,
            "WAVE1A-T2-11: minimum commission applies per side (0.05 + 0.08 = 0.13), never once per round trip (retired max(0.05, 0.10) = 0.10)");
        {
            // Admission (CashFlowAdjustedPeakEngine) with the SAME per-side rule realized by Replay / revalidation / Wave2Eval.
            var c = Cand(1000m, 1000m, gross: 0.0030m, entryCpu: 0.000002m, closeCpu: 0.000002m);
            var engA = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "W1A_T2_MINCOMM_A");
            var dRej = new DualModeContinuousRiskAllocator(engA).Evaluate(300m, 0m, Array.Empty<CleanSlateExposure>(), c,
                new CleanSlateBreakerState(false, 1.0, 10), minimumCommissionEur: 2.00m, estimatedSwapPerUnitEur: 0m);
            C(!dRej.Admitted && dRej.Reason == DualModeContinuousRiskAllocator.RejectNoNetEdgeAfterMinCommissionAndSwap,
                $"WAVE1A-T2-12: admission refuses gross 3.00 EUR <= per-side minimum 2 x 2.00 EUR (retired round-trip rule admitted it) (reason={dRej.Reason})");
            var engB = new CashFlowAdjustedPeakEngine(OperationalCapitalMode.LiveOperational, 300m, "W1A_T2_MINCOMM_B");
            var dOk = new DualModeContinuousRiskAllocator(engB).Evaluate(300m, 0m, Array.Empty<CleanSlateExposure>(), c,
                new CleanSlateBreakerState(false, 1.0, 10), minimumCommissionEur: 1.00m, estimatedSwapPerUnitEur: 0m);
            var linear = 1000m * (c.EntryCostPerUnitEur + c.CloseCostPerUnitEur);
            var effective = TrackACostAccounting.EffectiveRoundTripCommissionEur(1000m * c.EntryCostPerUnitEur, 1000m * c.CloseCostPerUnitEur, 1.00m);
            C(dOk.Admitted && dOk.VolumeUnits == 1000m && effective == 2.00m && dOk.WorstCaseNewEur == PerUnit(c) * 1000m + (effective - linear),
                $"WAVE1A-T2-13: admitted WCL carries exactly the per-side minimum surcharge (effective={effective}, linear={linear}, wcl={dOk.WorstCaseNewEur}, reason={dOk.Reason})");
        }
        {
            var revMin = CleanSlateFillRevalidator.Validate(revBase with { MinimumCommissionEur = 0.50m, ExpectedGrossPerUnitEur = 0.0050m });
            var expectedComm = TrackACostAccounting.EffectiveRoundTripCommissionEur(1000m * 0.00003m, 1000m * 0.00003m, 0.50m);
            C(expectedComm == 1.00m && revMin.UpdatedRoundTripCostEur - CleanSlateFillRevalidator.Validate(revBase with { MinimumCommissionEur = 0m }).UpdatedRoundTripCostEur == expectedComm - 0.06m,
                $"WAVE1A-T2-14: fill revalidation cost uses the same per-side minimum (delta={revMin.UpdatedRoundTripCostEur})");
        }

        // ---- (4) Rotation without double deduction + real APM margin budget (E329 / E461) ------------------------
        {
            var pos = new OpenPositionSnapshot("P-T2", "EURUSD", 1, 1000m, 1000m, 1000m, 1.1m, 1.1m, 0m, 0m,
                5d, 0.50m, 1, 0.90d, 2d, 0.10m, 40d, 40d, 50m, 10m, 4, 0m, 0.50m);
            var cand = new CompetingCandidateSnapshot("XAUUSD", "BREAKOUT", "H1", 1, ExpectedNetEdgeBps: 30d, ExpectedNetEdgeEur: 1.40m,
                RequiredMarginEur: 40m, RequiredRiskBudgetEur: 8m, RotationRoundTripCostEur: 0.30m, EntryCostBps: 2d);
            var rot = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(pos, new[] { cand }, 0m, 0m));
            C(rot.InputValid && rot.Action == ActivePositionAction.Close && rot.BestOpportunityAdvantageEur == 1.40m - 0.50m - 0.10m,
                $"WAVE1A-T2-15: rotation advantage = candidate NET - residual - position close cost, candidate cost deducted zero extra times (adv={rot.BestOpportunityAdvantageEur}, action={rot.Action})");
            var rotHugeEntryBps = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(pos, new[] { cand with { EntryCostBps = 1000d } }, 0m, 0m));
            C(rotHugeEntryBps.Action == rot.Action && rotHugeEntryBps.BestOpportunityAdvantageEur == rot.BestOpportunityAdvantageEur,
                "WAVE1A-T2-16: EntryCostBps is descriptive only: the bps advantage no longer re-deducts the candidate entry cost (EUR and bps agree)");
            var hurdle = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(pos, new[] { cand with { RotationRoundTripCostEur = 0.35m } }, 0m, 0m));
            C(hurdle.Action == ActivePositionAction.Hold && hurdle.BestOpportunityAdvantageEur == 0.80m,
                $"WAVE1A-T2-17: the anti-churn friction hurdle 2 x (close + candidate round trip) still applies (0.80 < 0.90 -> Hold) (action={hurdle.Action})");
        }
        {
            C(NativeContinuousRiskAllocator.OperationalFreeMarginEur(300m, 100m) == 50m && NativeContinuousRiskAllocator.OperationalFreeMarginEur(300m, 200m) == 0m &&
              NativeContinuousRiskAllocator.OperationalFreeMarginEur(300m, 0m) == 150m,
                "WAVE1A-T2-18: APM free margin = max(0, 0.50 x E - usedMargin) (never the broker E - usedMargin)");
            // Adversarial: broker free margin 180 EUR would fund a 33 EUR candidate; the allocator's 50% cap (budget 30) refuses it.
            var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "W1A_T2"));
            var c = Cand(1000m, 1000m);
            var d = al.Evaluate(300m, 120m, Array.Empty<CleanSlateExposure>(), c);
            var apmBudget = NativeContinuousRiskAllocator.OperationalFreeMarginEur(300m, 120m);
            C(!d.Admitted && d.Reason == "REJECT_MARGIN_CAP" && c.MarginPerUnitEur * c.MinVolumeUnits > apmBudget && c.MarginPerUnitEur * c.MinVolumeUnits <= 300m - 120m,
                $"WAVE1A-T2-19: APM margin budget agrees with the allocator margin cap where the broker free margin would not (alloc={d.Reason}, apm={apmBudget})");
            var al2 = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "W1A_T2"));
            al2.ObserveEquity(350m);
            var h1 = NativeContinuousRiskAllocator.AdmissionRiskHeadroomEur(350m, 400m);
            al2.ObserveEquity(500m);
            var h2 = NativeContinuousRiskAllocator.AdmissionRiskHeadroomEur(500m, 400m);
            C(h1 == 350m - NativeContinuousRiskAllocator.AdmissionFloorEur(400m) && h2 == 500m - al2.FloorEur &&
              NativeContinuousRiskAllocator.AdmissionRiskHeadroomEur(250m, 400m) == 0m,
                $"WAVE1A-T2-20: APM risk headroom == E - allocator F_t on the causal peak max(peak, E), clamped at 0 (h1={h1}, h2={h2})");
        }

        // ---- (5) Breaker unit: NET / sigma (single Core definition) ----------------------------------------------
        {
            C(CleanSlateFamilyCircuitBreaker.RealizedNetIr(-1.5m, 10m) == -0.15d && CleanSlateFamilyCircuitBreaker.RealizedNetIr(5m, 0m) == 0d &&
              CleanSlateFamilyCircuitBreaker.RealizedNetIr(1m, -1m) == 0d,
                "WAVE1A-T2-21: Core RealizedNetIr = realized NET / sigma at entry; non-positive sigma contributes 0 (Wave2Eval behaviour preserved)");
            // Witness of the units NOT being interchangeable (documents the open Replay NET / equity divergence, see PR report).
            const long week = 7L * 86_400_000L;
            var now = 8L * week;
            var sigmaCycles = Enumerable.Range(0, 8).Select(i => (now - i * week / 2, CleanSlateFamilyCircuitBreaker.RealizedNetIr(-0.60m, 10m))).ToList();
            var equityCycles = Enumerable.Range(0, 8).Select(i => (now - i * week / 2, (double)(-0.60m / 300m))).ToList();
            var bSigma = CleanSlateFamilyCircuitBreaker.Evaluate(now, sigmaCycles);
            var bEquity = CleanSlateFamilyCircuitBreaker.Evaluate(now, equityCycles);
            C(bSigma.Tripped && !bEquity.Tripped,
                $"WAVE1A-T2-22: the same -0.60 EUR cycles trip the -0.02 breaker in NET / sigma units ({bSigma.HacLowerBound}) but not in NET / equity units ({bEquity.HacLowerBound}): the units are not interchangeable");
        }

        DistinctChecks = names.Count;
    }
}
