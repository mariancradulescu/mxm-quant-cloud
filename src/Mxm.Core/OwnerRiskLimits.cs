namespace Mxm.Core;
// Authority provenance only. Latest OWNER mandate withdraws fixed 1%/2% and
// historical EUR2/80/120 constraints. No admission routine may infer such caps.
public static class OwnerRiskAuthority
{
    public const string Authority="OWNER_EXPLICIT_ADAPTIVE_PORTFOLIO_MANDATE_20261103";
    public const decimal InitialCapitalEur=300m;
    public const decimal MaximumSystemDrawdown=.30m;
    public const int MinimumSystemRoundTripsPerEligibleWeek=21;

    // Strict system bound, not a certificate of continuous historical coverage.
    public static bool StrictlyAboveDrawdownFloor(decimal? liquidationEquityEur,decimal peakEur)
        =>peakEur>0m&&StrictlyAbovePositiveFloor(liquidationEquityEur,
            peakEur*(1m-MaximumSystemDrawdown));

    // Some management comparators already receive a monetary floor rather
    // than a peak. Keep the same strict relation, without a rounded inverse.
    internal static bool StrictlyAbovePositiveFloor(decimal? equityEur,decimal floorEur)
        =>floorEur>0m&&equityEur is decimal equity&&equity>floorEur;
}
