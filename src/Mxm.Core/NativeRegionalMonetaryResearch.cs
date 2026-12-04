namespace Mxm.Core;

// Conditional development projection, never authentic fills or a replacement for
// NativeFundedLedger. Current minimum-contract terms are explicitly projected
// backwards; the two-hour label clock is not an operational time-exit rule.
public sealed record RegionalMoneyOpportunity(string Id,string Symbol,long At,long Through,int Week,int Side,
    decimal MinimumUnits,decimal NotionalEur,decimal MarginEur,decimal ScaleBps,decimal? PriceOutcomeBps,
    decimal? RoundTripCostBps);
public sealed record RegionalMoneyEpisode(string Id,string Symbol,long At,long Through,int Week,int Side,
    decimal Units,decimal GrossEur,decimal CostsEur,decimal NetEur);
public sealed record RegionalMoneyProjection(decimal InitialEur,decimal ClosedGrossEur,decimal ClosedCostsEur,
    decimal ClosedNetEur,decimal ProjectedCashEur,int Admitted,int RejectedCapacity,int RejectedRisk,
    int RejectedMissingTerms,int Unresolved,int PeakConcurrent,decimal MaximumReservedMarginEur,
    decimal ClosedCashDrawdown,RegionalMoneyEpisode[] Episodes,bool FloatingEquityKnown=false,
    bool ExecutionsAuthentic=false,bool OwnerRiskCertified=false,bool SystemHard21Certified=false);

public static class NativeRegionalMonetaryResearch
{
    public static RegionalMoneyProjection Project(IEnumerable<RegionalMoneyOpportunity> source,
        decimal costMultiplier,decimal rangeBudgetFraction)
    {
        if(costMultiplier<1m||rangeBudgetFraction<=0m||rangeBudgetFraction>=.30m)
            throw new ArgumentException("REGIONAL_MONEY_PROFILE");
        var rows=source.OrderBy(x=>x.At).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        if(rows.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=rows.Length||
           rows.Any(x=>x.At<=0||x.Through<=x.At||x.Side is not (-1 or 1)))
            throw new ArgumentException("REGIONAL_MONEY_IDENTITIES");
        decimal cash=300m,peak=300m,dd=0m,maxMargin=0m;
        int capacity=0,risk=0,missing=0,admitted=0,concurrent=0;
        var held=new List<RegionalMoneyOpportunity>();var episodes=new List<RegionalMoneyEpisode>();
        decimal Cost(RegionalMoneyOpportunity x)=>decimal.Round(x.NotionalEur*x.RoundTripCostBps!.Value/10000m*costMultiplier,12,MidpointRounding.ToEven);
        void Settle(long clock)
        {
            foreach(var x in held.Where(x=>x.Through<=clock&&x.PriceOutcomeBps.HasValue).OrderBy(x=>x.Through).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray())
            {
                decimal gross=decimal.Round(x.NotionalEur*x.Side*x.PriceOutcomeBps!.Value/10000m,12,MidpointRounding.ToEven),cost=Cost(x);
                cash+=gross-cost;peak=Math.Max(peak,cash);dd=Math.Max(dd,peak>0m?(peak-cash)/peak:0m);
                episodes.Add(new(x.Id,x.Symbol,x.At,x.Through,x.Week,x.Side,x.MinimumUnits,gross,cost,gross-cost));held.Remove(x);
            }
        }
        foreach(var x in rows)
        {
            Settle(x.At);
            if(x.MinimumUnits<=0m||x.NotionalEur<=0m||x.MarginEur<=0m||x.ScaleBps<=0m||x.RoundTripCostBps is null or <0m){missing++;continue;}
            // Real quotes/margin at a later actual fill remain unverified.
            // No target outcome is consulted to decide admission or size.
            decimal committed=held.Sum(y=>y.MarginEur+Cost(y));
            decimal proposed=Cost(x)+x.NotionalEur*x.ScaleBps/10000m;
            decimal riskCommitted=held.Sum(y=>Cost(y)+y.NotionalEur*y.ScaleBps/10000m);
            if(cash<=0m||x.MarginEur+Cost(x)>cash-committed){capacity++;continue;}
            if(proposed+riskCommitted>Math.Min(300m,cash)*rangeBudgetFraction){risk++;continue;}
            held.Add(x);admitted++;concurrent=Math.Max(concurrent,held.Count);
            maxMargin=Math.Max(maxMargin,held.Sum(y=>y.MarginEur));
        }
        Settle(long.MaxValue);
        decimal g=episodes.Sum(x=>x.GrossEur),c=episodes.Sum(x=>x.CostsEur);
        return new(300m,g,c,g-c,cash,admitted,capacity,risk,missing,held.Count,concurrent,maxMargin,dd,episodes.ToArray());
    }
}
