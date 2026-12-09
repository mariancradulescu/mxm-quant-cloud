namespace Mxm.Core;

// A segment ends at a reduction or final close. At a partial fill the
// remaining liquidation must be included exactly once, with its own fee floor.
// The next segment starts at that same residual lifetime valuation.
public sealed record NativeExposureSegmentReceipt(string PositionId,long From,long Through,
    decimal OriginalUnits,decimal ClosedUnits,decimal ReferenceLifetimeNetEur,decimal ReserveEur,
    decimal FragmentNetAtFillEur,decimal ResidualLifetimeNetAtFillEur,bool FundingKnownAtFill,
    string ReferenceBasis);
public sealed record NativeExposureSegmentResult(NativeExposureSegmentReceipt Receipt,
    decimal? SegmentLossAtFillEur,decimal? OverrunAtFillEur,decimal? FinalFragmentNetEur,
    decimal? FinalSegmentLossEur,decimal? FinalOverrunEur,decimal? FinalLifetimeFragmentLossEur);
public static class NativeExposureSegmentAccounting
{
    public static NativeExposureSegmentResult Reconcile(NativeExposureSegmentReceipt r,
        LedgerReconciledFragment final,bool fundingFinallyKnown)
    {
        var f=final.Original;
        if(r.PositionId!=f.PositionId||r.Through!=f.ClosedAt||r.From>=r.Through||
            r.OriginalUnits<=0m||r.ClosedUnits!=f.Units||r.ClosedUnits>r.OriginalUnits||
            r.FragmentNetAtFillEur!=f.NetEur||r.ReserveEur<0m||
            (r.ClosedUnits==r.OriginalUnits)!=f.CompletesRoundTrip||
            f.CompletesRoundTrip&&r.ResidualLifetimeNetAtFillEur!=0m||
            !f.CompletesRoundTrip&&(!r.FundingKnownAtFill||final.SignedLateFundingEur!=0m))
            throw new ArgumentException("SEGMENT_MONETARY_BASIS");
        // A reduction with unresolved funding is not admitted by the economic
        // lifecycle. Its historical residual reference cannot be retrospectively
        // repaired by allocating only the closed share of an unknown debit.
        decimal Loss(decimal net)=>Math.Max(0m,r.ReferenceLifetimeNetEur-net-r.ResidualLifetimeNetAtFillEur);
        decimal? atFill=r.FundingKnownAtFill?Loss(f.NetEur):null;
        decimal? finalLoss=fundingFinallyKnown?Loss(final.NetEur):null;
        return new(r,atFill,atFill is decimal a?Math.Max(0m,a-r.ReserveEur):null,
            fundingFinallyKnown?final.NetEur:null,finalLoss,finalLoss is decimal b?Math.Max(0m,b-r.ReserveEur):null,
            fundingFinallyKnown?Math.Max(0m,-final.NetEur):null);
    }
}
