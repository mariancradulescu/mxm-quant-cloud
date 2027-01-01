// MXM P0.2 + P0.3: Unified Signal-to-Candidate Builder (ZERO hardcoded fallbacks)
// & Post-Sizing DynamicLeverage Margin Verification.
//
// Shared identically by Mxm.Cloud (CleanSlateBrokerLedgerBridge) and Mxm.Replay (CleanSlateReplayRunner)
// so Core, Replay, and Cloud never diverge on candidate construction or tiered leverage checks.
#nullable enable
using System;
using System.Collections.Generic;

namespace Mxm.Core.CleanSlate;

public sealed record DynamicLeverageTierSpec(
    decimal VolumeThresholdEur,
    decimal Leverage);

public sealed record CleanSlateCandidateMarketInput(
    string Symbol,
    string Factor,
    string Family,
    decimal Bid,
    decimal Ask,
    decimal EurPerUnitPerPrice,
    decimal MarginPerUnitEur,
    decimal EntryCostPerUnitEur,
    decimal CloseCostPerUnitEur,
    decimal AdverseSlippagePrice,
    decimal GapFractionQ99,
    bool CanCrossClose,
    decimal MinVolumeUnits,
    decimal VolumeStepUnits,
    decimal MaxVolumeUnits,
    decimal? ObservedMarketPrice);

public sealed record PostSizingMarginCheckResult(
    bool Passed,
    string? RejectionReason,
    decimal? VerifiedMarginEur);

public static class CleanSlateSignalCandidateBuilder
{
    public const double MaxStopDistanceFraction = 0.25d;

    /// <summary>
    /// Canonical signal-to-candidate builder shared by Replay and Cloud.
    /// Strictly fail-closed: NEVER falls back to hardcoded stopFrac (0.01) or sigmaFrac (0.005)
    /// or provisional monetary values (0m/1m).
    /// </summary>
    public static bool TryBuildCandidateFromSignal(
        CleanSlateCandidateMarketInput? market,
        MhTsrSignal? sig,
        out CleanSlateCandidate? candidate,
        out string? rejectionReason)
    {
        candidate = null;
        rejectionReason = null;

        if (market is null)
        {
            rejectionReason = "CANDIDATE_MARKET_INPUT_NULL";
            return false;
        }
        if (sig is null)
        {
            rejectionReason = "CANDIDATE_SIGNAL_NULL";
            return false;
        }
        if (sig.Direction != 1 && sig.Direction != -1)
        {
            rejectionReason = "CANDIDATE_SIGNAL_INVALID_DIRECTION";
            return false;
        }
        if (!double.IsFinite(sig.StopDistanceFraction) || sig.StopDistanceFraction <= 0d)
        {
            rejectionReason = "CANDIDATE_SIGNAL_INVALID_STOP_FRACTION";
            return false;
        }
        if (!double.IsFinite(sig.SigmaHorizon) || sig.SigmaHorizon <= 0d)
        {
            rejectionReason = "CANDIDATE_SIGNAL_INVALID_SIGMA_HORIZON";
            return false;
        }
        if (!double.IsFinite(sig.MuHatBps))
        {
            rejectionReason = "CANDIDATE_SIGNAL_INVALID_MU_HAT";
            return false;
        }
        if (!double.IsFinite(sig.ScoreLowerBound))
        {
            rejectionReason = "CANDIDATE_SIGNAL_INVALID_SCORE";
            return false;
        }
        return TryBuildCore(market, sig.Direction, sig.StopDistanceFraction, sig.SigmaHorizon, sig.MuHatBps, sig.ScoreLowerBound,
            out candidate, out rejectionReason);
    }

    /// <summary>
    /// Track A PR-A2 (A5 cutover): canonical builder for candidates emitted by the native executive authority
    /// (CausalRlsSignalCandidate). Exact field mapping: Direction, StopDistanceFraction, SigmaHorizon,
    /// PredictedGrossEdgeBps (gross mu), ScoreLowerBound. Same fail-closed market validation and money math as MhTsr.
    /// </summary>
    public static bool TryBuildCandidateFromExecutive(
        CleanSlateCandidateMarketInput? market,
        CausalRlsSignalCandidate? sig,
        out CleanSlateCandidate? candidate,
        out string? rejectionReason)
    {
        candidate = null;
        rejectionReason = null;
        if (market is null) { rejectionReason = "CANDIDATE_MARKET_INPUT_NULL"; return false; }
        if (sig is null) { rejectionReason = "CANDIDATE_SIGNAL_NULL"; return false; }
        if (!string.Equals(sig.Symbol, market.Symbol, StringComparison.Ordinal)) { rejectionReason = "CANDIDATE_SIGNAL_SYMBOL_MISMATCH"; return false; }
        if (sig.Direction != 1 && sig.Direction != -1) { rejectionReason = "CANDIDATE_SIGNAL_INVALID_DIRECTION"; return false; }
        if (!double.IsFinite(sig.StopDistanceFraction) || sig.StopDistanceFraction <= 0d) { rejectionReason = "CANDIDATE_SIGNAL_INVALID_STOP_FRACTION"; return false; }
        if (!double.IsFinite(sig.SigmaHorizon) || sig.SigmaHorizon <= 0d) { rejectionReason = "CANDIDATE_SIGNAL_INVALID_SIGMA_HORIZON"; return false; }
        if (!double.IsFinite(sig.PredictedGrossEdgeBps)) { rejectionReason = "CANDIDATE_SIGNAL_INVALID_MU_HAT"; return false; }
        if (!double.IsFinite(sig.ScoreLowerBound)) { rejectionReason = "CANDIDATE_SIGNAL_INVALID_SCORE"; return false; }
        return TryBuildCore(market, sig.Direction, sig.StopDistanceFraction, sig.SigmaHorizon, sig.PredictedGrossEdgeBps, sig.ScoreLowerBound,
            out candidate, out rejectionReason);
    }

    public static CleanSlateCandidate? BuildCandidateFromExecutive(CleanSlateCandidateMarketInput? market, CausalRlsSignalCandidate? sig) =>
        TryBuildCandidateFromExecutive(market, sig, out var candidate, out _) ? candidate : null;

    private static bool TryBuildCore(
        CleanSlateCandidateMarketInput market,
        int direction,
        double stopDistanceFraction,
        double sigmaHorizon,
        double muHatBps,
        double scoreLowerBound,
        out CleanSlateCandidate? candidate,
        out string? rejectionReason)
    {
        candidate = null;
        rejectionReason = null;
        if (string.IsNullOrWhiteSpace(market.Symbol) ||
            string.IsNullOrWhiteSpace(market.Factor) ||
            string.IsNullOrWhiteSpace(market.Family))
        {
            rejectionReason = "CANDIDATE_MARKET_METADATA_BLANK";
            return false;
        }
        if (market.Bid <= 0m || market.Ask < market.Bid)
        {
            rejectionReason = "CANDIDATE_INVALID_BID_ASK";
            return false;
        }
        if (market.EurPerUnitPerPrice <= 0m)
        {
            rejectionReason = "CANDIDATE_INVALID_QUOTE_TO_EUR";
            return false;
        }
        if (market.MarginPerUnitEur <= 0m)
        {
            rejectionReason = "CANDIDATE_INVALID_MARGIN_PER_UNIT";
            return false;
        }
        if (market.EntryCostPerUnitEur < 0m || market.CloseCostPerUnitEur < 0m)
        {
            rejectionReason = "CANDIDATE_NEGATIVE_COST_PER_UNIT";
            return false;
        }
        if (market.AdverseSlippagePrice <= 0m)
        {
            rejectionReason = "CANDIDATE_INVALID_ADVERSE_SLIPPAGE";
            return false;
        }
        if (market.GapFractionQ99 < 0m || (market.CanCrossClose && market.GapFractionQ99 <= 0m))
        {
            rejectionReason = "CANDIDATE_INVALID_GAP_RESERVE";
            return false;
        }
        if (market.MinVolumeUnits <= 0m || market.VolumeStepUnits <= 0m || market.MaxVolumeUnits < market.MinVolumeUnits)
        {
            rejectionReason = "CANDIDATE_INVALID_VOLUME_CONSTRAINTS";
            return false;
        }
        if (!market.ObservedMarketPrice.HasValue || market.ObservedMarketPrice.Value <= 0m)
        {
            rejectionReason = "CANDIDATE_MISSING_OBSERVED_MARKET_PRICE";
            return false;
        }

        try
        {
            var entryPrice = direction > 0 ? market.Ask : market.Bid;
            var stopFrac = Math.Min(stopDistanceFraction, MaxStopDistanceFraction);
            var stopDistance = checked(entryPrice * Convert.ToDecimal(stopFrac));
            if (stopDistance <= 0m)
            {
                rejectionReason = "CANDIDATE_NON_POSITIVE_STOP_DISTANCE";
                return false;
            }

            var muFrac = Math.Abs(muHatBps) / 10000d;
            var expectedGrossPerUnit = checked(entryPrice * Convert.ToDecimal(muFrac) * market.EurPerUnitPerPrice);
            var expectedCostPerUnit = checked(market.EntryCostPerUnitEur + market.CloseCostPerUnitEur);
            var sigmaPerUnit = checked(entryPrice * Convert.ToDecimal(sigmaHorizon) * market.EurPerUnitPerPrice);
            if (sigmaPerUnit <= 0m)
            {
                rejectionReason = "CANDIDATE_NON_POSITIVE_SIGMA";
                return false;
            }

            candidate = new CleanSlateCandidate(
                Symbol: market.Symbol,
                Factor: market.Factor,
                Family: market.Family,
                Direction: direction,
                ReferencePrice: entryPrice,
                StopDistancePrice: stopDistance,
                AdverseSlippagePrice: market.AdverseSlippagePrice,
                EurPerUnitPerPrice: market.EurPerUnitPerPrice,
                GapFractionQ99: market.GapFractionQ99,
                CanCrossClose: market.CanCrossClose,
                EntryCostPerUnitEur: market.EntryCostPerUnitEur,
                CloseCostPerUnitEur: market.CloseCostPerUnitEur,
                ExpectedGrossPerUnitEur: expectedGrossPerUnit,
                ExpectedCostPerUnitEur: expectedCostPerUnit,
                SigmaCyclePerUnitEur: sigmaPerUnit,
                MarginPerUnitEur: market.MarginPerUnitEur,
                MinVolumeUnits: market.MinVolumeUnits,
                VolumeStepUnits: market.VolumeStepUnits,
                MaxVolumeUnits: market.MaxVolumeUnits,
                ScoreLowerBound: scoreLowerBound,
                ObservedMarketPrice: market.ObservedMarketPrice);
            return true;
        }
        catch (OverflowException)
        {
            rejectionReason = "CANDIDATE_ARITHMETIC_OVERFLOW";
            return false;
        }
    }

    public static CleanSlateCandidate? BuildCandidateFromSignal(
        CleanSlateCandidateMarketInput? market,
        MhTsrSignal? sig) =>
        TryBuildCandidateFromSignal(market, sig, out var candidate, out _) ? candidate : null;

    /// <summary>
    /// Wave 1A (E488): the ONLY basis of the existing same-symbol notional fed to the tiered DynamicLeverage margin, used
    /// identically by the pre-admission DynamicUniverse gate and by the post-sizing margin verification (Replay and the Cloud
    /// adapter). Sum over the SAME Held + Pending book the allocator admits against (CleanSlateExposure: Held at the current
    /// close-side mark, Pending at its worst admissible price, each with the book's EurPerUnitPerPrice) of
    /// |VolumeUnits| x ReferencePrice x EurPerUnitPerPrice. Before Wave 1A the Replay gate priced the same position at its ENTRY
    /// price / entry FX and the post-sizing check at the candidate's current price / FX (two bases in one step).
    /// </summary>
    public static decimal ExistingSymbolNotionalEur(IReadOnlyList<CleanSlateExposure>? book, string symbol)
    {
        decimal notional = 0m;
        if (book is null) return notional;
        for (var i = 0; i < book.Count; i++)
        {
            var e = book[i];
            if (e is not null && string.Equals(e.Symbol, symbol, StringComparison.Ordinal))
                notional = checked(notional + Math.Abs(e.VolumeUnits) * e.ReferencePrice * e.EurPerUnitPerPrice);
        }
        return notional;
    }

    /// <summary>
    /// Computes exact tiered DynamicLeverage margin in EUR for a final sized volume.
    /// Tiers are sorted by VolumeThresholdEur ascending (progressive notional brackets);
    /// effective leverage in each bracket is min(tier.Leverage, accountPreciseLeverage).
    /// Returns null fail-closed if inputs are invalid.
    /// </summary>
    public static decimal? ComputeTieredDynamicLeverageMarginEur(
        decimal volumeUnits,
        decimal referencePrice,
        decimal eurPerUnitPerPrice,
        IReadOnlyList<DynamicLeverageTierSpec>? tiers,
        decimal accountPreciseLeverage,
        decimal existingSymbolNotionalEur = 0m)
    {
        if (volumeUnits <= 0m || referencePrice <= 0m || eurPerUnitPerPrice <= 0m ||
            accountPreciseLeverage <= 0m || existingSymbolNotionalEur < 0m)
            return null;

        try
        {
            var newNotionalEur = checked(volumeUnits * referencePrice * eurPerUnitPerPrice);
            if (newNotionalEur <= 0m)
                return null;

            if (tiers is null || tiers.Count == 0)
                return newNotionalEur / accountPreciseLeverage;

            var sorted = new List<DynamicLeverageTierSpec>(tiers.Count);
            for (var i = 0; i < tiers.Count; i++)
            {
                var t = tiers[i];
                if (t is null || t.VolumeThresholdEur <= 0m || t.Leverage <= 0m)
                    return null;
                sorted.Add(t);
            }
            sorted.Sort(static (a, b) => a.VolumeThresholdEur.CompareTo(b.VolumeThresholdEur));

            // R1-M4: Fail closed on duplicate or contradictory tier volume thresholds.
            for (var i = 1; i < sorted.Count; i++)
            {
                if (sorted[i].VolumeThresholdEur == sorted[i - 1].VolumeThresholdEur)
                    return null;
            }

            // R1-M4: Exact marginal margin = CumulativeMargin(existing + new) - CumulativeMargin(existing).
            var totalNotionalEur = checked(existingSymbolNotionalEur + newNotionalEur);
            var totalMarginAfter = ComputeCumulativeTieredMarginEur(totalNotionalEur, sorted, accountPreciseLeverage);
            var totalMarginBefore = existingSymbolNotionalEur > 0m
                ? ComputeCumulativeTieredMarginEur(existingSymbolNotionalEur, sorted, accountPreciseLeverage)
                : 0m;
            if (!totalMarginAfter.HasValue || !totalMarginBefore.HasValue)
                return null;

            var marginalMargin = checked(totalMarginAfter.Value - totalMarginBefore.Value);
            return marginalMargin > 0m ? marginalMargin : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    /// <summary>
    /// Wave 1A follow-up m-N2 (E488 in Cloud): the ONE order-margin basis of post-sizing and of fill revalidation in Replay, in the Cloud
    /// adapter and in the cBot fill path: the Core tiered marginal margin over the existing same-symbol notional
    /// (ExistingSymbolNotionalEur, the same value the DynamicUniverse gate uses). The broker estimate (cTrader Symbol.GetEstimatedMargin)
    /// is only a conservative floor: its official documentation does not state whether it accounts for the existing exposure on the
    /// symbol live (it states that in backtesting / optimisation it does NOT), so it never replaces the Core basis.
    /// Fail-closed (null): invalid inputs, a supplied broker estimate that is missing / non-positive, or no Core leverage terms while the
    /// symbol already carries exposure (the existing notional cannot be priced). Without Core terms and without existing exposure the
    /// broker estimate for the new volume alone is the margin (nothing else to account for).
    /// </summary>
    public static decimal? UnifiedOrderMarginEur(
        decimal volumeUnits,
        decimal referencePrice,
        decimal eurPerUnitPerPrice,
        IReadOnlyList<DynamicLeverageTierSpec>? tiers,
        decimal? accountPreciseLeverage,
        decimal existingSymbolNotionalEur,
        decimal? brokerEstimatedMarginEur,
        bool brokerEstimateSupplied)
    {
        if (volumeUnits <= 0m || existingSymbolNotionalEur < 0m)
            return null;
        if (brokerEstimateSupplied && brokerEstimatedMarginEur is not > 0m)
            return null;
        var core = accountPreciseLeverage is decimal lev && lev > 0m
            ? ComputeTieredDynamicLeverageMarginEur(volumeUnits, referencePrice, eurPerUnitPerPrice, tiers, lev, existingSymbolNotionalEur)
            : null;
        if (core is not decimal c)
            return brokerEstimateSupplied && existingSymbolNotionalEur == 0m ? brokerEstimatedMarginEur : null;
        return brokerEstimateSupplied && brokerEstimatedMarginEur is decimal b && b > c ? b : c;
    }

    private static decimal? ComputeCumulativeTieredMarginEur(
        decimal notionalEur,
        List<DynamicLeverageTierSpec> sortedTiers,
        decimal accountPreciseLeverage)
    {
        decimal remaining = notionalEur;
        decimal prevCap = 0m;
        decimal totalMargin = 0m;

        for (var i = 0; i < sortedTiers.Count && remaining > 0m; i++)
        {
            var tier = sortedTiers[i];
            var effectiveLev = Math.Min(tier.Leverage, accountPreciseLeverage);
            if (effectiveLev <= 0m)
                return null;

            var bracketWidth = tier.VolumeThresholdEur - prevCap;
            if (bracketWidth <= 0m)
                return null;

            var slice = remaining < bracketWidth ? remaining : bracketWidth;
            totalMargin = checked(totalMargin + (slice / effectiveLev));
            remaining = checked(remaining - slice);
            prevCap = tier.VolumeThresholdEur;
        }

        if (remaining > 0m)
        {
            var lastLev = Math.Min(sortedTiers[sortedTiers.Count - 1].Leverage, accountPreciseLeverage);
            if (lastLev <= 0m)
                return null;
            totalMargin = checked(totalMargin + (remaining / lastLev));
        }

        return totalMargin;
    }

    /// <summary>
    /// P0.3: Post-sizing margin verification against broker GetEstimatedMargin / tiered DynamicLeverage.
    /// Ensures nonlinear leverage tiers on finalVolume never breach equity margin cap or free margin.
    /// </summary>
    public static PostSizingMarginCheckResult VerifyPostSizingMargin(
        CleanSlateDecision decision,
        decimal equityEur,
        decimal usedMarginEur,
        decimal freeMarginEur,
        decimal maxMarginFraction,
        Func<decimal, decimal?> finalVolumeMarginEstimator)
    {
        if (decision is null || !decision.Admitted || decision.VolumeUnits <= 0m)
            return new PostSizingMarginCheckResult(true, null, null);
        if (equityEur <= 0m || usedMarginEur < 0m || freeMarginEur < 0m || maxMarginFraction <= 0m || maxMarginFraction > 1m)
            return new PostSizingMarginCheckResult(false, "REJECT_POST_SIZING_MARGIN_INVALID_ACCOUNT_STATE", null);
        if (finalVolumeMarginEstimator is null)
            return new PostSizingMarginCheckResult(false, "REJECT_POST_SIZING_MARGIN_ESTIMATOR_MISSING", null);

        var estMargin = finalVolumeMarginEstimator(decision.VolumeUnits);
        if (!estMargin.HasValue || estMargin.Value <= 0m)
            return new PostSizingMarginCheckResult(false, "REJECT_POST_SIZING_MARGIN_UNAVAILABLE", null);

        try
        {
            var maxAllowedTotalMargin = checked(equityEur * maxMarginFraction);
            var projectedUsedMargin = checked(usedMarginEur + estMargin.Value);
            if (projectedUsedMargin > maxAllowedTotalMargin)
                return new PostSizingMarginCheckResult(false, "REJECT_POST_SIZING_DYNAMIC_LEVERAGE_MARGIN_CAP", estMargin.Value);
            if (estMargin.Value > freeMarginEur)
                return new PostSizingMarginCheckResult(false, "REJECT_POST_SIZING_FREE_MARGIN_INSUFFICIENT", estMargin.Value);
            return new PostSizingMarginCheckResult(true, null, estMargin.Value);
        }
        catch (OverflowException)
        {
            return new PostSizingMarginCheckResult(false, "REJECT_POST_SIZING_MARGIN_OVERFLOW", null);
        }
    }
}
