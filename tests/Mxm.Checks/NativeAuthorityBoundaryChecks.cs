using System;
using System.Linq;
using Mxm.Core;

internal static class NativeAuthorityBoundaryChecks
{
    public static void Run(Action<bool, string> check)
    {
        var path = new NativeAuthorityKernels(
            typeof(NativeProductResearchLoop),
            typeof(NativeEntryOutcomeCalibration),
            typeof(NativeFundedSession),
            typeof(NativeFundedLedger),
            typeof(NativeBrokerContractCosts),
            typeof(NativeFundedLedger),
            typeof(NativePerformanceScorecard));
        var book = new NativeFundedLedger().Summary();
        var score = NativePerformanceScorecard.Calculate(
            new NativeEconomicScorecardInput("FUTURE_SYNTHETIC_ONLY",
                Array.Empty<LedgerClosedFragment>(),
                Array.Empty<NativeEconomicMark>(),
                Array.Empty<NativeEntryRisk>(),
                new[] { "2026-W47" }));
        var review = NativeAuthorityBoundary.Examine(path, score, book);
        check(review.SharedCoreTypes, "native authority requires shared Mxm.Core classes");
        check(!review.ClosedBookArithmeticAligned && !review.ReadyForNativeEconomicAudit,
            "zero-trade synthetics cannot masquerade as a reconciled book or audit-ready economics");
        check(!review.EconomicQualificationDemonstrated && !review.TradingAuthorized,
            "compilation and zero-trade scorecard never authorize economics or orders");
        check(review.BlockingReasons.Contains("SYSTEM_HARD21_ALL_ELIGIBLE_WEEKS_NOT_PROVEN") &&
              review.BlockingReasons.Contains("CONTINUOUS_FLOATING_DRAWDOWN_30_PERCENT_NOT_CERTIFIED"),
            "systemic HARD21 and floating-DD remain separate protective gates");
        var replayOnly = path with { Model = typeof(string) };
        var mismatch = NativeAuthorityBoundary.Examine(replayOnly, score, book,
            SameInputFeatureModelDecisionFillAndMoneyParityAttested: true,
            EntireEligibleWeekCalendarAttested: true,
            IndependentTwelveMonthConfirmationAttested: true);
        check(!mismatch.SharedCoreTypes && !mismatch.ReadyForNativeEconomicAudit &&
              mismatch.BlockingReasons.Contains("POLICY_OR_FINANCE_CODE_OUTSIDE_SHARED_MXM_CORE"),
            "non-Core model is ineligible even if a caller asserts all parity attestations");
        check(!mismatch.EconomicQualificationDemonstrated && !mismatch.TradingAuthorized,
            "unverified attestations never bypass missing economic and broker evidence");
        check(OwnerRiskAuthority.InitialCapitalEur == 300m &&
              OwnerRiskAuthority.MinimumSystemRoundTripsPerEligibleWeek == 21 &&
              OwnerRiskAuthority.MaximumSystemDrawdown == .30m,
            "OWNER EUR300, systemic HARD21 and DD30 remain unchanged");
        check(!OwnerRiskAuthority.StrictlyAboveDrawdownFloor(210m,300m)&&
            !OwnerRiskAuthority.StrictlyAboveDrawdownFloor(209.999999m,300m)&&
            OwnerRiskAuthority.StrictlyAboveDrawdownFloor(210.000001m,300m),
            "strict capital floor rejects equality and below, accepts exact positive headroom");
        check(!OwnerRiskAuthority.StrictlyAboveDrawdownFloor(null,300m)&&
            !OwnerRiskAuthority.StrictlyAboveDrawdownFloor(300m,0m)&&
            !OwnerRiskAuthority.StrictlyAboveDrawdownFloor(280m,400m)&&
            OwnerRiskAuthority.StrictlyAboveDrawdownFloor(280.000001m,400m),
            "strict drawdown floor uses witnessed peak, not initial cash or unknown");
        const string ddBlock="CONTINUOUS_FLOATING_DRAWDOWN_30_PERCENT_NOT_CERTIFIED";
        var declaredContinuousBook=book with {GlobalDrawdownCertified=true};
        var declaredContinuousScore=score with {ContinuousDrawdownCertified=true};
        check(!NativeAuthorityBoundary.Examine(path,declaredContinuousScore with {
                MaximumSampledFloatingDrawdown=.299999m},declaredContinuousBook).BlockingReasons.Contains(ddBlock),
            "prospective strict OWNER drawdown gate permits evidence below 30 percent for further audit only");
        check(NativeAuthorityBoundary.Examine(path,declaredContinuousScore with {
                MaximumSampledFloatingDrawdown=.30m},declaredContinuousBook).BlockingReasons.Contains(ddBlock),
            "exactly 30 percent floating and cost-inclusive drawdown fails current strict OWNER qualification");
        check(NativeAuthorityBoundary.Examine(path,declaredContinuousScore with {
                MaximumSampledFloatingDrawdown=.300001m},declaredContinuousBook).BlockingReasons.Contains(ddBlock),
            "drawdown above 30 percent remains ineligible");
        check(NativeAuthorityBoundary.Examine(path,declaredContinuousScore with {
                MaximumSampledFloatingDrawdown=.10m},book).BlockingReasons.Contains(ddBlock),
            "a small sampled drawdown cannot substitute for continuous global evidence");
    }
}
