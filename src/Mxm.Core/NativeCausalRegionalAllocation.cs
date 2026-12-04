namespace Mxm.Core;
public sealed record NativeRegionalMoneyCandidate(string Route,RegionalMoneyOpportunity Opportunity);
public sealed record NativeRegionalAllocationChoice(string Route,string OpportunityId,long At,int MatureDays,
    decimal? ExpectedGrossBps,decimal? ExpectedNetBps,bool Eligible,string Reason);
public static class NativeCausalRegionalAllocation
{
    const long Day=86400000L;
    // Fixed research estimator: 30 calendar days, at least five distinct
    // matured observation days. These are experimental settings, not OWNER gates.
    // Labels are observed price projections, not unexecuted broker fills.
    public static NativeRegionalAllocationChoice Assess(NativeRegionalMoneyCandidate query,
        IEnumerable<NativeRegionalMoneyCandidate> source,decimal costMultiplier)
    {
        if(costMultiplier<1m)throw new ArgumentException("REGIONAL_ALLOCATION_COST");
        var x=query.Opportunity;
        var past=source.Where(r=>r.Route==query.Route&&r.Opportunity.Symbol==x.Symbol&&
            r.Opportunity.Side==x.Side&&r.Opportunity.Through<x.At&&r.Opportunity.At>=x.At-30*Day&&
            r.Opportunity.PriceOutcomeBps.HasValue).Select(r=>r.Opportunity).ToArray();
        if(past.GroupBy(r=>r.Id,StringComparer.Ordinal).Any(g=>g.Distinct().Count()!=1))
            throw new InvalidDataException("REGIONAL_ALLOCATION_CONFLICT");
        var days=past.Distinct().GroupBy(r=>r.At/Day).Select(g=>g.Average(r=>r.Side*r.PriceOutcomeBps!.Value)).ToArray();
        if(days.Length<5||x.RoundTripCostBps is null)
            return new(query.Route,x.Id,x.At,days.Length,null,null,false,"WAIT_MATURE_PRICE_SUPPORT_OR_CURRENT_COST");
        decimal gross=days.Average(),net=gross-x.RoundTripCostBps.Value*costMultiplier;
        return new(query.Route,x.Id,x.At,days.Length,gross,net,gross>0m&&net>0m,
            gross>0m&&net>0m?"CONDITIONAL_GROSS_NET_SUPPORTED":"WAIT_EXPECTED_GROSS_OR_NET_NONPOSITIVE");
    }
}
