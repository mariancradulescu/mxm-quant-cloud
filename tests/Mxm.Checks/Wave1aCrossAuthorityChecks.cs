// MXM Wave 1A (T2): cross-authority oracle checks for the single Core economic authority.
// Every check compares, with exact decimal equality (divergence 0), what a component computes against the single
// Core function it must call (NativeContinuousRiskAllocator / TrackACostAccounting / CleanSlateFamilyCircuitBreaker),
// plus adversarial witnesses where the previous parallel formulas would have produced a different answer.
// Synthetic, deterministic, no economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CleanSlateCoreSessionPhases
{
    internal const string Gate = Mxm.Replay.CleanSlate.CleanSlateCoreSession.ExistingNotionalPhaseGate;
    internal const string PostSizing = Mxm.Replay.CleanSlate.CleanSlateCoreSession.ExistingNotionalPhasePostSizing;
}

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

    // Audit M2 / T3: INDEPENDENT closed-form oracle (no production helper): u (stop + slip) cv + u p cv effGap + close + entry,
    // effGap = max(declared gap, OWNER asset-class floor) with the floor written as a literal by each caller (FX 6-char pair = 2%).
    private static decimal OracleWcl(decimal u, decimal stopDist, decimal slip, decimal px, decimal cv, decimal effGap, decimal close, decimal entry) =>
        u * (stopDist + slip) * cv + u * px * cv * effGap + close + entry;

    private static decimal PerUnit(CleanSlateCandidate c) => NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(
        ContinuousRiskConfig.Canonical, c.Factor, c.Symbol, 1m, c.StopDistancePrice, c.AdverseSlippagePrice, c.ReferencePrice,
        c.EurPerUnitPerPrice, c.GapFractionQ99, c.CanCrossClose, c.CloseCostPerUnitEur, c.EntryCostPerUnitEur);

    private static bool SameBreaker(CleanSlateBreakerState a, CleanSlateBreakerState b) =>
        a.Tripped == b.Tripped && a.Cycles == b.Cycles &&
        (double.IsNaN(a.HacLowerBound) ? double.IsNaN(b.HacLowerBound) : a.HacLowerBound == b.HacLowerBound);

    private sealed record BreakerParityResult(int Compared, int Mismatches, string FirstMismatch, int TrippedSteps, int NonTrippedStepsWithCycles,
        int ReplayCycles, int PartialCycles, int SigmaChecked, int SigmaMismatches, int RestartCompared, int RestartMismatches,
        bool ReplayIrIsNetOverSigma, bool NetOverEquityDiffers, bool FailClosedTripped, int FailClosedUnpriceable, bool NonMxmIgnored, int NonMxmCycles,
        int ReplayTrippedSteps = 0, int CloudTrippedSteps = 0, int ReplayTripOnsets = 0, int CloudTripOnsets = 0);

    /// <summary>
    /// Wave 1A-2 T2 harness: Replay leads on the IA-CP-I2 fixture; Cloud receives only what a cBot reads (closed bars and the broker
    /// History: ClosingTime = Replay stamp + 1 h, NetProfit, closed volume, Label) and rebuilds the breaker statelessly.
    /// </summary>
    private static BreakerParityResult RunBreakerParity()
    {
        const long hour = 3_600_000L;
        var stream = Gate1IaCpI2IntrabarPeakChecks.Fixture();
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        CleanSlateCloudConfig CloudCfg() => CleanSlateCloudConfig.CreateLiveOperational("WAVE1A2_T2", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg };
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, 1000m, "WAVE1A2_T2",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var cloud = new CleanSlateCloudStatelessAdapter(CloudCfg());
        List<CloudBrokerDealRaw> History(CleanSlateReplayResult res, long ts) => res.BrokerRealizedDeals.Where(d => d.TimestampUtcMs <= ts).Select(d =>
        {
            var c = res.ClosedCycles.First(x => x.DealId == d.DealId);
            return new CloudBrokerDealRaw(d.DealId + 1, d.TimestampUtcMs + hour, d.Symbol, d.NetProfitEur, EntryTimeUtcMs: c.EntryTimeUtcMs,
                EntryPrice: c.EntryPrice, ClosingPrice: c.ExitPrice, Direction: c.Direction, VolumeUnits: c.VolumeUnits,
                Label: CleanSlateOrderLabel.Format(c.HorizonBars, c.Symbol, c.Direction, c.EntryTimeUtcMs));
        }).ToList();
        CloudBrokerLedgerSnapshot Ledger(long ts, List<CloudBrokerDealRaw> deals) => new("acct", "EUR", ts, 1000m, 1000m, 0m, 1000m,
            Array.Empty<CloudBrokerCashFlowRaw>(), deals, Array.Empty<CloudBrokerOpenPositionRaw>());
        int compared = 0, mism = 0, tripped = 0, nonTripped = 0, restartCompared = 0, restartMism = 0; var first = "";
        // Wave 1A-2 (DIRECTOR M0): per-surface trip counts, counted independently (steps tripped and non-tripped -> tripped onsets).
        int rTrip = 0, cTrip = 0, rOnset = 0, cOnset = 0; bool rPrev = false, cPrev = false;
        var steps = new List<(long, IReadOnlyList<CloudBarQuote>)>();
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            replay.StepTimestamp(ts, row);
            var quotes = (IReadOnlyList<CloudBarQuote>)row.Select(Gate1IaCpI2IntrabarPeakChecks.ToCloud).ToList();
            steps.Add((ts, quotes));
            cloud.WarmupClosedBars(new[] { (ts, quotes) });
            var res = replay.BuildResult();
            var ledger = Ledger(ts, History(res, ts));
            var r = CleanSlateFamilyCircuitBreaker.Evaluate(ts, replay.FamilyBreakerCycles);
            var c = cloud.ReconstructFamilyBreaker(ts, ledger);
            compared++;
            var same = SameBreaker(r, c);
            if (!same) { mism++; if (first.Length == 0) first = ts + " R=" + r + " C=" + c; }
            if (r.Tripped && c.Tripped) tripped++;
            if (r.Tripped) { rTrip++; if (!rPrev) rOnset++; }
            if (c.Tripped) { cTrip++; if (!cPrev) cOnset++; }
            rPrev = r.Tripped; cPrev = c.Tripped;
            if (!r.Tripped && !c.Tripped && r.Cycles > 0) nonTripped++;
            if (steps.Count % 150 == 0)
            {
                // Stateless restart: nothing survives but the broker History and the re-loaded closed bars.
                var fresh = new CleanSlateCloudStatelessAdapter(CloudCfg());
                fresh.WarmupClosedBars(steps);
                restartCompared++;
                if (!SameBreaker(fresh.ReconstructFamilyBreaker(ts, ledger), c)) restartMism++;
            }
        }
        var final = replay.BuildResult();
        var lastTs = stream[^1][0].TimestampUtcMs;
        var finalDeals = History(final, lastTs);
        int sigmaChecked = 0, sigmaMism = 0;
        foreach (var cyc in final.ClosedCycles)
        {
            var spu = cloud.BreakerSigmaPerUnitForLabel(CleanSlateOrderLabel.Format(cyc.HorizonBars, cyc.Symbol, cyc.Direction, cyc.EntryTimeUtcMs));
            sigmaChecked++;
            if (spu is null || spu.Value * cyc.VolumeUnits != cyc.SigmaEurAtEntry) sigmaMism++;
        }
        var partial = final.ClosedCycles.Count(x => x.ExitReason == "PARTIAL_ACTIVE_REDUCE");
        var series = replay.FamilyBreakerCycles;
        var irSigma = series.Count == final.ClosedCycles.Count && series.Count > 0 &&
            final.ClosedCycles.Select((x, i) => series[i].NetIr == CleanSlateFamilyCircuitBreaker.RealizedNetIr(x.NetPnlEur, x.SigmaEurAtEntry) &&
                                                series[i].CloseUnixMs == x.ExitTimeUtcMs).All(b => b);
        var equityDiffers = final.ClosedCycles.Select((x, i) => series[i].NetIr != (double)(x.NetPnlEur / 1000m)).Any(b => b);
        // Fail-closed: bars retained only from after the first labelled signal; non-MXM deals ignored.
        var firstSignal = final.ClosedCycles.Min(x => x.EntryTimeUtcMs);
        var late = new CleanSlateCloudStatelessAdapter(CloudCfg());
        late.WarmupClosedBars(steps.Where(s => s.Item1 > firstSignal).ToList());
        var fcState = late.ReconstructFamilyBreaker(lastTs, Ledger(lastTs, finalDeals));
        var noLabel = new CleanSlateCloudStatelessAdapter(CloudCfg());
        noLabel.WarmupClosedBars(steps);
        var nl = noLabel.ReconstructFamilyBreaker(lastTs, Ledger(lastTs, finalDeals.Select(d => d with { Label = null }).ToList()));
        return new BreakerParityResult(compared, mism, first, tripped, nonTripped, final.ClosedCycles.Count, partial, sigmaChecked, sigmaMism,
            restartCompared, restartMism, irSigma, equityDiffers, fcState.Tripped && double.IsNaN(fcState.HacLowerBound) && late.BreakerUnpriceableCycleCount > 0,
            late.BreakerUnpriceableCycleCount, !nl.Tripped && nl.Cycles == 0, nl.Cycles, rTrip, cTrip, rOnset, cOnset);
    }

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
        C(rev.Passed && rev.PostFillDrawdownFloorEur == 216m,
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
            // T3: literal FX flash-gap floor 2% (declared 0.5%, CanCrossClose=false still floored), per-side minimum 0.05 + 0.05.
            var priceLoss = OracleWcl(1000m, Math.Abs(fill - 1.0952m), effSlip, fill, 0.90m, 0.020m, 0m, 0m);
            var oracle = priceLoss + priceLoss * 0.007m + (0.05m + 0.05m);
            C(rev.UpdatedWorstCaseLossEur == oracle,
                $"WAVE1A-T2-04: fill revalidator WCL == Core effective WCL kernel + conversion fee + per-side commissions (rev={rev.UpdatedWorstCaseLossEur}, oracle={oracle})");
        }

        {
            var held = Exp("H1", CleanSlateExposureKind.Held, 1000m, 1.1000m, 1.0950m, 0.05m, 0m, "FX_EUR_CROSS");
            var pend = Exp("P1", CleanSlateExposureKind.Pending, 1000m, 1.1000m, 1.0960m, 0.05m, 0.03m, "FX_EUR_CROSS");
            var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "W1A_T2"));
            var c = Cand(1000m, 100_000m);
            var d = al.Evaluate(300m, 0m, new[] { held, pend }, c);
            var heldOracle = OracleWcl(1000m, 0.0050m, 0.0001m, 1.1000m, 0.90m, 0.020m, 0.05m, 0m) + OracleWcl(1000m, 0.0040m, 0.0001m, 1.1000m, 0.90m, 0.020m, 0.05m, 0.03m); // 24.44 + 23.57 (T3 literal)
            C(d.Admitted && d.HeldPendingWorstCaseEur == heldOracle && heldOracle == 48.01m,
                $"WAVE1A-T2-05: allocator Held+Pending WCL == sum of Core EffectiveWorstCaseLossEur over the same book (APM / ranker budget source) (alloc={d.HeldPendingWorstCaseEur}, oracle={heldOracle}, reason={d.Reason})");
            var perUnitOracle = OracleWcl(1m, 0.0050m, 0.0001m, 1.1000m, 0.90m, 0.020m, 0.00003m, 0.00003m); // T3 literal
            C(d.Admitted && d.WorstCaseNewEur == perUnitOracle * d.VolumeUnits && PerUnit(c) == perUnitOracle,
                $"WAVE1A-T2-06: allocator new-exposure WCL == Core effective per-unit kernel x volume (alloc={d.WorstCaseNewEur}, vol={d.VolumeUnits})");
            var gov = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(cfg, c.Factor, c.Symbol, c.ReferencePrice, c.StopDistancePrice,
                c.AdverseSlippagePrice, c.EurPerUnitPerPrice, c.GapFractionQ99, c.CanCrossClose, c.EntryCostPerUnitEur, c.CloseCostPerUnitEur);
            C(gov == perUnitOracle, $"WAVE1A-T2-07: XIX-A governance per-unit WCL == allocator per-unit WCL (gov={gov}, alloc={PerUnit(c)})");
            var publicBase = NativeContinuousRiskAllocator.WorstCaseLoss(held);
            var kernelBase = NativeContinuousRiskAllocator.WorstCaseLossEur(held.VolumeUnits, Math.Abs(held.ReferencePrice - held.StopPrice),
                held.AdverseSlippagePrice, held.ReferencePrice, held.EurPerUnitPerPrice, held.GapFractionQ99, held.CloseCostEur, 0m);
            C(publicBase == kernelBase && publicBase == 9.59m && NativeContinuousRiskAllocator.WorstCaseLossPerUnit(c) ==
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
            // T3: independent closed form; per-side minimum max(0.1, 0.05) = 0.1 per side; FX floor 2% > declared 0.2%.
            var entryComm = Math.Max(inp.EntryCostPerUnitEur * inp.MinVolumeUnits, inp.MinimumCommissionEur) / inp.MinVolumeUnits;
            var exitComm = Math.Max(inp.CloseCostPerUnitEur * inp.MinVolumeUnits, inp.MinimumCommissionEur) / inp.MinVolumeUnits;
            var oracle = OracleWcl(inp.MinVolumeUnits, stop, slip, mid, inp.EurPerUnitPerPrice, 0.020m, exitComm * inp.MinVolumeUnits, entryComm * inp.MinVolumeUnits);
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
            C(h1 == 62m && h2 == 140m && h2 == 500m - al2.FloorEur && // T3 literals: 350 - 0.72 x 400 = 62; 500 - 0.72 x 500 = 140
              NativeContinuousRiskAllocator.AdmissionRiskHeadroomEur(250m, 400m) == 0m,
                $"WAVE1A-T2-20: APM risk headroom == E - allocator F_t on the causal peak max(peak, E), clamped at 0 (h1={h1}, h2={h2})");
        }

        // ---- (5) Breaker unit: NET / sigma (single Core definition) ----------------------------------------------
        {
            C(CleanSlateFamilyCircuitBreaker.RealizedNetIr(-1.5m, 10m) == -0.15d && CleanSlateFamilyCircuitBreaker.RealizedNetIr(5m, 0m) == 0d &&
              CleanSlateFamilyCircuitBreaker.RealizedNetIr(1m, -1m) == 0d,
                "WAVE1A-T2-21: Core RealizedNetIr = realized NET / sigma at entry; non-positive sigma contributes 0 (Wave2Eval behaviour preserved)");
            // Witness of the units NOT being interchangeable (Wave 1A-2 closed the former Replay NET / equity divergence; see (6)).
            const long week = 7L * 86_400_000L;
            var now = 8L * week;
            var sigmaCycles = Enumerable.Range(0, 8).Select(i => (now - i * week / 2, CleanSlateFamilyCircuitBreaker.RealizedNetIr(-0.60m, 10m))).ToList();
            var equityCycles = Enumerable.Range(0, 8).Select(i => (now - i * week / 2, (double)(-0.60m / 300m))).ToList();
            var bSigma = CleanSlateFamilyCircuitBreaker.Evaluate(now, sigmaCycles);
            var bEquity = CleanSlateFamilyCircuitBreaker.Evaluate(now, equityCycles);
            C(bSigma.Tripped && !bEquity.Tripped,
                $"WAVE1A-T2-22: the same -0.60 EUR cycles trip the -0.02 breaker in NET / sigma units ({bSigma.HacLowerBound}) but not in NET / equity units ({bEquity.HacLowerBound}): the units are not interchangeable");
        }

        // ---- (6) Audit remediation: B1, shared T2 scenario through Core / Replay / Cloud (Wave2Eval: --selftest + e2e) --------
        {
            // B1: the validated EFFECTIVE WCL (fill revalidation Held / Factor in MxmCloud, Replay and the Cloud adapter) vs the retired base form.
            var noCross = new CleanSlateExposure("B1", "EURUSD", "FX_USD", "TREND", CleanSlateExposureKind.Held, 1000m, 1.1000m, 1.0950m, 0.0001m, 0.90m, 0.005m, false, 0.05m, 0m, 33m, 1.1000m);
            var eff = NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(cfg, noCross);
            var baseW = NativeContinuousRiskAllocator.WorstCaseLoss(noCross);
            C(eff == OracleWcl(1000m, 0.0050m, 0.0001m, 1.1000m, 0.90m, 0.020m, 0.05m, 0m) && eff == 24.44m && baseW == 4.64m && eff > baseW,
                $"WAVE1A-T2-23: B1 fill-revalidation book WCL = effective Core WCL with the 2% FX flash-gap floor even when CanCrossClose=false (24.44), never the base 4.64 (eff={eff}, base={baseW})");
            var badExp = noCross with { AdverseSlippagePrice = 0m };
            var threw = false;
            try { NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(cfg, badExp); } catch (ArgumentException) { threw = true; }
            C(threw, "WAVE1A-T2-24: validated effective WCL keeps the base invariant validation (invalid exposure throws, fail-closed)");
        }
        {
            // T2-SHARED scenario (identical literals in research/wave2eval --selftest WAVE1A_T2_SHARED_APM_BUDGET_LITERAL_ORACLE).
            var t2Held = new CleanSlateExposure("T2E", "EURUSD", "FX_USD", "MH-TSR", CleanSlateExposureKind.Held, 1000m, 1.1000m, 1.0900m, 0.0002m, 0.9m, 0.005m, true, 0.07m, 0m, 40m, 1.1000m);
            var t2Pend = new CleanSlateExposure("T2P", "GBPUSD", "FX_USD", "MH-TSR", CleanSlateExposureKind.Pending, 1000m, 1.2500m, 1.2400m, 0.0002m, 0.9m, 0.03m, false, 0.08m, 0.09m, 50m, 1.2500m);
            var both = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(cfg, 400m, 450m, new[] { t2Held, t2Pend }, true);
            // literals: held 9.18 + 19.80 + 0.07 = 29.05; pending 9.18 + 33.75 + 0.08 + 0.09 = 43.10; F_t = 0.72 x 450 = 324;
            // free risk = 400 - 324 - 72.15 = 3.85; free margin = 0.50 x 400 - 90 = 110 (broker E - used would be 310).
            C(both.UsedRiskEur == 72.15m && both.UsedMarginEur == 90m && both.FreeMarginEur == 110m && both.FreeRiskBudgetEur == 3.85m &&
              both.RiskOf("T2E") == 29.05m && both.RiskOf("T2P") == 43.10m && !both.FailClosed,
                $"WAVE1A-T2-25: Core APM budget on the shared Held + Pending scenario = literal oracle (risk {both.UsedRiskEur}, margin {both.FreeMarginEur}, freeRisk {both.FreeRiskBudgetEur})");
            var heldOnly = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(cfg, 400m, 450m, new[] { t2Held }, true);
            C(heldOnly.UsedRiskEur == 29.05m && heldOnly.FreeMarginEur == 160m && heldOnly.FreeRiskBudgetEur == 46.95m,
                "WAVE1A-T2-26: Core APM budget on the held-only shared scenario = the Wave2Eval --selftest literal oracle (29.05 / 160 / 46.95)");
            var incomplete = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(cfg, 400m, 450m, new[] { t2Held }, false);
            var noPeak = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(cfg, 400m, null, new[] { t2Held }, true);
            C(incomplete.FailClosed && incomplete.FreeMarginEur == 0m && incomplete.FreeRiskBudgetEur == 0m &&
              noPeak.FailClosed && noPeak.FreeMarginEur == 0m && noPeak.FreeRiskBudgetEur == 0m,
                "WAVE1A-T2-27: missing quote (incomplete book) or unknown peak -> APM budget fail-closed (0 / 0), never skipped (audit m4)");
        }
        {
            var (replayBudgets, cloudBudgets) = CtraderParityUnexecutedActiveCloseChecks.Wave1aApmBudgetSessions();
            static (int N, int Open, int MarginBinding, int RiskPositive, bool Ok, string Bad) Inv(IReadOnlyList<(long TimestampUtcMs, ActiveManagementBudget Budget)> bs)
            {
                int n = 0, open = 0, mb = 0, rp = 0; var ok = true; var bad = "";
                foreach (var (ts, b) in bs)
                {
                    n++;
                    var peak = b.PeakEquityEur ?? 0m;
                    // T3 literals: 50% margin cap, F_t = 0.72 x causal peak; fail-closed -> 0 / 0.
                    var fm = b.FailClosed ? 0m : Math.Max(0m, 0.50m * b.EquityEur - b.UsedMarginEur);
                    var fr = b.FailClosed ? 0m : Math.Max(0m, b.EquityEur - 0.72m * Math.Max(peak, b.EquityEur) - b.UsedRiskEur);
                    var sum = 0m; foreach (var v in b.RiskByExposureId.Values) sum += v;
                    var good = b.FreeMarginEur == fm && Math.Abs(b.FreeRiskBudgetEur - fr) <= 0.0000000001m && Math.Abs(b.UsedRiskEur - sum) <= 0.0000000001m;
                    if (!good && ok) bad = $"ts={ts} fm={b.FreeMarginEur}/{fm} fr={b.FreeRiskBudgetEur}/{fr}";
                    ok &= good;
                    if (!b.FailClosed) open++;
                    if (!b.FailClosed && b.FreeMarginEur < b.EquityEur - b.UsedMarginEur) mb++;
                    if (fr > 0m) rp++;
                }
                return (n, open, mb, rp, ok, bad);
            }
            var r = Inv(replayBudgets);
            C(r.Ok && r.Open > 0 && r.MarginBinding > 0 && r.RiskPositive > 0,
                $"WAVE1A-T2-28: Replay SESSION feeds the manager exactly max(0, 0.50E - usedMargin) and max(0, E - 0.72 x peak - usedRisk) at every evaluated close (kills M6a) (n={r.N}, open={r.Open}, marginBinding={r.MarginBinding}, riskPositive={r.RiskPositive} {r.Bad})");
            var c = Inv(cloudBudgets);
            C(c.Ok && c.Open > 0 && c.MarginBinding > 0 && c.RiskPositive > 0,
                $"WAVE1A-T2-29: Cloud adapter SESSION feeds the manager the same Core budget at every evaluated close (kills M6b / M7) (n={c.N}, open={c.Open}, marginBinding={c.MarginBinding}, riskPositive={c.RiskPositive} {c.Bad})");
            // Independent cross-authority oracle (audit M2): at each evaluated close the Cloud book risk must EQUAL the Replay book risk at the
            // same timestamp (same Held + Pending book, same Core function): per-exposure effective WCL, used risk, used margin, 50% free margin,
            // fail-closed flag. The causal PEAK is compared separately and only REPORTED: Replay applies the intrabar floating peak while the
            // Cloud adapter (restart-parity shadow, IA-1285-M3) treats it as a witness only - a pre-existing peak-semantics difference outside
            // Wave 1A, declared in the PR body; each side's free risk against its OWN peak is pinned by T2-28 / T2-29.
            var replayByTs = new Dictionary<long, ActiveManagementBudget>();
            foreach (var (ts, b) in replayBudgets) replayByTs[ts] = b;
            int matched = 0, multi = 0, peakDiff = 0; var parityOk = true; var parityBad = "";
            foreach (var (ts, cb) in cloudBudgets)
            {
                if (!replayByTs.TryGetValue(ts, out var rb)) { parityOk = false; parityBad = $"cloud ts={ts} absent in Replay"; break; }
                matched++;
                if (rb.RiskByExposureId.Count > 1) multi++;
                if (rb.PeakEquityEur != cb.PeakEquityEur) peakDiff++;
                var same = rb.FailClosed == cb.FailClosed && rb.FreeMarginEur == cb.FreeMarginEur && rb.UsedRiskEur == cb.UsedRiskEur &&
                           rb.UsedMarginEur == cb.UsedMarginEur && rb.EquityEur == cb.EquityEur && rb.RiskByExposureId.Count == cb.RiskByExposureId.Count;
                foreach (var kv in rb.RiskByExposureId) same &= cb.RiskByExposureId.TryGetValue(kv.Key, out var cv) && cv == kv.Value;
                if (!same && parityOk) parityBad = $"ts={ts} R(fm={rb.FreeMarginEur},ur={rb.UsedRiskEur},um={rb.UsedMarginEur},n={rb.RiskByExposureId.Count}) C(fm={cb.FreeMarginEur},ur={cb.UsedRiskEur},um={cb.UsedMarginEur},n={cb.RiskByExposureId.Count})";
                parityOk &= same;
            }
            C(parityOk && matched > 0 && matched == replayBudgets.Count && multi > 0,
                $"WAVE1A-T2-32: Cloud APM book risk / margin == Replay APM book risk / margin per exposure at every evaluated close of the shared session (independent cross-authority oracle) (matched={matched}/{replayBudgets.Count}, multiExposureCloses={multi}, peakDiffReportedOnly={peakDiff} {parityBad})");
        }
        {
            var c = Cand(1000m, 1000m);
            var w = NativeContinuousRiskAllocator.CandidateWorstCaseLossEur(cfg, c, c.MinVolumeUnits);
            var wReplay = Mxm.Replay.CleanSlate.CleanSlateCoreSession.CandidateMinLotWclEur(cfg, c);
            C(w == OracleWcl(1000m, 0.0050m, 0.0001m, 1.1000m, 0.90m, 0.020m, 0.03m, 0.03m) && w == 24.45m && wReplay == 24.45m,
                $"WAVE1A-T2-30: candidate WCL at the minimum lot (Replay ranker CandidateMinLotWclEur, MinimumLotFeasibility) = literal additive oracle 24.45 (kills M3c) (w={w}, replay={wReplay})");
            var inp = new CleanSlateCompetingCandidateInput("EURUSD", 1.09995m, 1.10005m, 0.9m, 1000m, 0.0367m, 0.0001m, 0.0001m, 0.05m,
                0.0001m, 0.002m, 0m, 1320, DayOfWeek.Wednesday, false, 1_704_200_400_000L, Factor: "FX_USD");
            var sig = new CausalRlsSignalCandidate("EURUSD", "COMPACT", "H1", 24, 1, 40d, 1d, 39d, 1d, 0.004d, 0.01d, 1d, 50d, 50d, Array.Empty<double>());
            var canon = CleanSlateCompetingCandidatePricing.FromBarTerms(inp, sig);
            var strict = CleanSlateCompetingCandidatePricing.FromBarTerms(inp, sig, new ContinuousRiskConfig { FxGapReserveFloor = 0.030m });
            var mid = (inp.Bid + inp.Ask) / 2m;
            C(canon is not null && strict is not null && strict.RequiredRiskBudgetEur - canon.RequiredRiskBudgetEur == 1000m * mid * 0.9m * 0.010m,
                $"WAVE1A-T2-31: rotation candidate risk honours the SESSION RiskConfig (3% FX floor adds exactly u p cv 1%), not a hard-wired Canonical (audit m5)");
        }

        {
            // ---- (7) E488: ONE basis for the existing same-symbol notional (DynamicUniverse gate == post-sizing tiered margin) ----
            // T3 literal oracle: Held long 1000 EURUSD marked at the current close-side price 1.1050 (entry was 1.1000) with
            // cv 0.90 -> 1000 x 1.1050 x 0.90 = 994.50; Pending 2000 at its worst admissible price 1.1060 -> 1990.80; other symbol ignored.
            var held = Exp("N1", CleanSlateExposureKind.Held, 1000m, 1.1050m, 1.0950m, 0.05m, 0m);
            var pend = Exp("N2", CleanSlateExposureKind.Pending, 2000m, 1.1060m, 1.0960m, 0.05m, 0.05m);
            var other = Exp("N3", CleanSlateExposureKind.Held, 1000m, 1.2500m, 1.2400m, 0.05m, 0m) with { Symbol = "GBPUSD" };
            var n = CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(new[] { held, pend, other }, "EURUSD");
            var entryBasis = 1000m * 1.1000m * 0.90m + 2000m * 1.1060m * 0.90m; // the retired Replay gate basis (entry price)
            C(n == 994.50m + 1990.80m && n != entryBasis && CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(null, "EURUSD") == 0m,
                $"WAVE1A-T2-33: E488 existing same-symbol notional = Σ |u| x current book price x cv over the Held + Pending book (2985.30), never the entry-price basis ({entryBasis}) (n={n})");

            // Session level: every candidate that reaches the post-sizing tiered-margin check was gated on the SAME notional (same ts, symbol, value).
            var s = CtraderParityUnexecutedActiveCloseChecks.Wave1aReplaySession();
            var tr = s.ExistingSymbolNotionalTrace;
            // Each post-sizing record must follow its OWN evaluation's gate record (same ts, symbol, value) in trace order.
            int posts = 0, postsNonZero = 0; var basisOk = true; var basisBad = "";
            (long Ts, string Sym, decimal N)? lastGate = null;
            foreach (var t in tr)
            {
                if (t.Phase == CleanSlateCoreSessionPhases.Gate) { lastGate = (t.TimestampUtcMs, t.Symbol, t.NotionalEur); continue; }
                if (t.Phase != CleanSlateCoreSessionPhases.PostSizing) continue;
                posts++;
                if (t.NotionalEur > 0m) postsNonZero++;
                var same = lastGate is { } lg && lg.Ts == t.TimestampUtcMs && lg.Sym == t.Symbol && lg.N == t.NotionalEur;
                if (!same && basisOk) basisBad = $"ts={t.TimestampUtcMs} {t.Symbol} post={t.NotionalEur} gate={(lastGate is { } g2 ? g2.N : -1m)}";
                basisOk &= same;
            }
            // Audit M3c (session level): every minimum-lot candidate WCL the Replay ranker received = the independent additive
            // closed form (literal 2% FX flash-gap floor for 6-char ISO FX pairs), never the retired max(stop, gap) form.
            int rk = 0, rkFx = 0; var rkOk = true; var rkBad = "";
            var sr = CtraderParityUnexecutedActiveCloseChecks.Wave1aReplaySession(portfolioRanking: true);
            foreach (var (cand, w) in sr.CandidateRankWclTrace)
            {
                rk++;
                // T3 literal OWNER floors: metals 3%, 6-char ISO FX pairs (G8 currencies) 2%; any other class is not pinned here.
                var iso = new[] { "EUR", "USD", "GBP", "JPY", "CHF", "AUD", "NZD", "CAD" };
                decimal floorLit;
                if (cand.Symbol.StartsWith("XAU", StringComparison.Ordinal) || cand.Symbol.StartsWith("XAG", StringComparison.Ordinal)) floorLit = 0.030m;
                else if (cand.Symbol.Length == 6 && iso.Contains(cand.Symbol[..3]) && iso.Contains(cand.Symbol[3..])) floorLit = 0.020m;
                else continue;
                rkFx++;
                var g = cand.GapFractionQ99 > floorLit ? cand.GapFractionQ99 : floorLit;
                var o = OracleWcl(cand.MinVolumeUnits, cand.StopDistancePrice, cand.AdverseSlippagePrice, cand.ReferencePrice, cand.EurPerUnitPerPrice, g,
                    cand.CloseCostPerUnitEur * cand.MinVolumeUnits, cand.EntryCostPerUnitEur * cand.MinVolumeUnits);
                var ok = Math.Abs(w - o) <= 0.0000000001m;
                if (!ok && rkOk) rkBad = $"{cand.Symbol} w={w} oracle={o}";
                rkOk &= ok;
            }
            C(rkOk && rkFx > 0,
                $"WAVE1A-T2-35: Replay SESSION ranker minimum-lot candidate WCL = independent additive oracle at every ranked FX / metal candidate (kills M3c at the session wrapper) (ranked={rk}, pinned={rkFx} {rkBad})");
            C(basisOk && posts > 0 && postsNonZero > 0,
                $"WAVE1A-T2-34: E488 Replay SESSION feeds the DynamicUniverse gate and the post-sizing tiered margin the SAME existing same-symbol notional (posts={posts}, nonZero={postsNonZero} {basisBad})");
        }

        // ---- (7) Wave 1A-2: Replay == Cloud breaker on NET / σ (stateless σ reconstruction from the broker History) -------
        {
            var a = CleanSlateFamilyCircuitBreaker.ClosedUnitsSigmaEur(0.0123m, 300m);
            C(a == 3.69m && CleanSlateFamilyCircuitBreaker.ClosedUnitsSigmaEur(0.0123m, 0m) == 0m && CleanSlateFamilyCircuitBreaker.ClosedUnitsSigmaEur(0m, 300m) == 0m &&
              CleanSlateFamilyCircuitBreaker.ClosedCycleNetIr(-1.845m, 0.0123m, 300m) == CleanSlateFamilyCircuitBreaker.RealizedNetIr(-1.845m, 0.0123m * 300m) &&
              CleanSlateFamilyCircuitBreaker.ClosedCycleNetIr(-1.845m, 0.0123m, 300m) == -0.5d,
                "WAVE1A2-T2-23: Core ClosedCycleNetIr = RealizedNetIr(NET, σ per unit at entry × CLOSED units): a partial close is priced on the closed units only");
            var fc = CleanSlateFamilyCircuitBreaker.FailClosedUnpriceable(3);
            C(fc.Tripped && double.IsNaN(fc.HacLowerBound) && fc.Cycles == 3,
                "WAVE1A2-T2-24: an unpriceable in-window cycle fails CLOSED (tripped, lower bound unknown): never looser");
            // MU1 (audit 6ba9564b m-1): the trip is STRICT, lower < TripLevel. With 8 identical cycles the HAC variance is exactly 0,
            // so the lower bound IS the cycle value: exactly TripLevel must NOT trip, one ulp below must trip.
            const long bNow = 4_000_000_000_000L;
            const long bDay = 86_400_000L;
            List<(long CloseUnixMs, double NetIr)> Flat(double v) => Enumerable.Range(1, 8).Select(i => (bNow - i * bDay, v)).ToList();
            var atLevel = CleanSlateFamilyCircuitBreaker.Evaluate(bNow, Flat(CleanSlateFamilyCircuitBreaker.TripLevel));
            var belowLevel = CleanSlateFamilyCircuitBreaker.Evaluate(bNow, Flat(Math.BitDecrement(CleanSlateFamilyCircuitBreaker.TripLevel)));
            C(atLevel.Cycles == 8 && atLevel.HacLowerBound == CleanSlateFamilyCircuitBreaker.TripLevel && !atLevel.Tripped &&
              belowLevel.Cycles == 8 && belowLevel.HacLowerBound < CleanSlateFamilyCircuitBreaker.TripLevel && belowLevel.Tripped,
                $"WAVE1A2-T2-33: breaker boundary is strict: 8 identical cycles give lower == TripLevel exactly ({atLevel.HacLowerBound:R}) and do NOT trip; one ulp below ({belowLevel.HacLowerBound:R}) trips (kills '<' -> '<=')");

            var run = RunBreakerParity();
            Console.WriteLine($"WAVE1A2_BREAKER_PARITY compared={run.Compared} mismatches={run.Mismatches} tripped={run.TrippedSteps} nonTrippedWithCycles={run.NonTrippedStepsWithCycles} cycles={run.ReplayCycles} partial={run.PartialCycles} sigmaChecked={run.SigmaChecked} sigmaMismatches={run.SigmaMismatches} restarts={run.RestartCompared} restartMismatches={run.RestartMismatches} failClosedUnpriceable={run.FailClosedUnpriceable}");
            C(run.Compared > 0 && run.Mismatches == 0,
                $"WAVE1A2-T2-25: stateless Cloud breaker (broker History + causal bars) == Replay breaker at EVERY step: Tripped, HAC lower bound (exact double), cycle count (compared={run.Compared}, mismatches={run.Mismatches}, first={run.FirstMismatch})");
            C(run.TrippedSteps > 0 && run.NonTrippedStepsWithCycles > 0,
                $"WAVE1A2-T2-26: the parity covers effective trips AND non-tripped states with cycles in both Replay and Cloud (tripped={run.TrippedSteps}, nonTrippedWithCycles={run.NonTrippedStepsWithCycles})");
            Console.WriteLine($"WAVE1A2_BREAKER_TRIPS replayTrippedSteps={run.ReplayTrippedSteps} cloudTrippedSteps={run.CloudTrippedSteps} replayTripOnsets={run.ReplayTripOnsets} cloudTripOnsets={run.CloudTripOnsets} compared={run.Compared}");
            C(run.ReplayTrippedSteps > 0 && run.ReplayTrippedSteps == run.CloudTrippedSteps && run.ReplayTripOnsets > 0 && run.ReplayTripOnsets == run.CloudTripOnsets,
                $"WAVE1A2-T2-26b: the NET / σ breaker EFFECTIVELY trips on both surfaces, counted independently: same tripped steps and same trip onsets (R steps={run.ReplayTrippedSteps}, C steps={run.CloudTrippedSteps}, R onsets={run.ReplayTripOnsets}, C onsets={run.CloudTripOnsets})");
            C(run.PartialCycles > 0 && run.SigmaChecked == run.ReplayCycles && run.SigmaMismatches == 0,
                $"WAVE1A2-T2-27: Cloud σ at entry per label × closed volume == Replay SigmaEurAtEntry of every cycle, incl. partial reductions (cycles={run.ReplayCycles}, partial={run.PartialCycles}, checked={run.SigmaChecked}, mismatches={run.SigmaMismatches})");
            C(run.RestartCompared > 0 && run.RestartMismatches == 0,
                $"WAVE1A2-T2-28: full stateless restart (fresh adapter + closed-bar warmup + broker History) rebuilds the identical breaker (restarts={run.RestartCompared}, mismatches={run.RestartMismatches})");
            C(run.ReplayIrIsNetOverSigma && run.NetOverEquityDiffers,
                $"WAVE1A2-T2-29: Replay breaker series == Core RealizedNetIr(NET, σ of the closed units) element-wise (the function Wave2Eval calls), and differs from NET / equity (sigmaSeries={run.ReplayIrIsNetOverSigma}, equityDiffers={run.NetOverEquityDiffers})");
            C(run.FailClosedTripped && run.NonMxmIgnored,
                $"WAVE1A2-T2-30: History older than the retained bars => fail-closed trip (unpriceable={run.FailClosedUnpriceable}); deals without an MXM label are not family cycles (cycles={run.NonMxmCycles})");
            var prod = Gate1IaCpI2IntrabarPeakChecks.Run(true, Gate1IaCpI2IntrabarPeakChecks.ToCloud);
            var rb = prod.Replay.LastFamilyBreaker; var cb = prod.Cloud.LastReconstructedBreaker;
            var minVolR = prod.Replay.BuildResult().Decisions.Count(d => d.Admitted && d.Reason == "ADMIT_BREAKER_MIN_VOLUME");
            Console.WriteLine($"WAVE1A2_BREAKER_DECISION_EFFECT replayAdmitBreakerMinVolume={minVolR} decisionMismatchTs={prod.DecisionMismatches} cloudLooser={prod.CloudLooserCount}");
            C(minVolR > 0 && prod.DecisionMismatches == 0 && prod.CloudLooserCount == 0,
                $"WAVE1A2-T2-32: the trip changes decisions on the production path (ADMIT_BREAKER_MIN_VOLUME admissions={minVolR}) and Cloud takes the SAME decisions at every step (reason and volume, decisionMismatchTs={prod.DecisionMismatches}, looser={prod.CloudLooserCount})");
            // The FINAL state may be untripped (the breaker recovers); on main after #1314 it is (lower bound > TripLevel, identical R/C).
            // The effective trip on this production path is witnessed by the min-volume admissions (T2-32), not by the final state.
            C(rb is not null && cb is not null && SameBreaker(rb, cb) && (cb.Tripped || minVolR > 0) && prod.DecisionMismatches == 0 && prod.CloudLooserCount == 0 && prod.Halts == 0,
                $"WAVE1A2-T2-31: production path (EvaluateClosedBarTimestamp without an explicit breaker, E452) feeds the reconstructed breaker: same final state as Replay and identical decisions (R={rb}, C={cb}, decisionMismatchTs={prod.DecisionMismatches}, looser={prod.CloudLooserCount})");
        }

        DistinctChecks = names.Count;
    }
}
