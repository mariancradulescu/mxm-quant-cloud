using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Conditional historical quote stress. S0/S2 are modeled cost scenarios on
// the same source, not independent samples and not observed broker fills.
public sealed record NativeStopQuoteWitness(string SourceIdentity,string Symbol,int Side,int OriginalCost,
    long TriggerAt,long FillAt,decimal Stop,decimal EntryBid,decimal EntryAsk,decimal ExitBid,decimal ExitAsk,
    decimal PlannedSlip,decimal ActualSlip,bool CompleteCoverage,bool UnambiguousTrigger)
{
    public decimal ExitSide=>Side>0?ExitBid:ExitAsk;
}
public sealed record NativeStopQuoteSupport(string SourceIdentity,string Symbol,int Side,int TargetCost,long At,
    bool AcrossCost,int Triggers,int Days,long LatestAvailableAt,NativeStopQuoteWitness[] Witnesses);
public sealed record NativeStopQuoteProjection(decimal BaselineDownside,decimal PriceCostDownside,decimal GapAllowance,
    decimal? ConditionalAllInReserve,long? WorstTriggerAt,int Triggers)
{
    public bool CertifiedLossBound=>false;
}
public static class NativeStopQuoteScenarioRisk
{
    // The frozen replay uses cost/2 * observed spread. A witness is reusable
    // across cost scenarios only after BOTH observed slippages reproduce it.
    public static bool ModelWitness(NativeStopQuoteWitness w)
    {
        if(string.IsNullOrWhiteSpace(w.SourceIdentity)||string.IsNullOrWhiteSpace(w.Symbol)||
            w.Side is not (1 or -1)||w.OriginalCost is not (0 or 2)||w.TriggerAt<=0||w.FillAt<=w.TriggerAt||
            w.Stop<=0m||w.EntryBid<=0m||w.EntryAsk<w.EntryBid||w.ExitBid<=0m||w.ExitAsk<w.ExitBid||
            !w.CompleteCoverage||!w.UnambiguousTrigger||w.PlannedSlip<0m||w.ActualSlip<0m)return false;
        decimal factor=w.OriginalCost/2m;
        return Math.Abs(w.PlannedSlip-(w.EntryAsk-w.EntryBid)*factor)<=.000000000001m&&
            Math.Abs(w.ActualSlip-(w.ExitAsk-w.ExitBid)*factor)<=.000000000001m;
    }
    public static NativeStopQuoteSupport? Fit(IEnumerable<NativeStopQuoteWitness> prefix,string source,string symbol,
        int side,int cost,long at,bool acrossCost,int minimumTriggers=24,int minimumDays=5,int maximumEvents=168)
    {
        if(minimumTriggers<2||minimumDays<2||maximumEvents<minimumTriggers)throw new ArgumentException("STOP_QUOTE_SUPPORT_MINIMA");
        if(string.IsNullOrWhiteSpace(source)||string.IsNullOrWhiteSpace(symbol)||side is not (1 or -1)||
            cost is not (0 or 2)||at<=0)return null;
        var rows=prefix.Where(w=>ModelWitness(w)&&w.SourceIdentity==source&&w.Symbol==symbol&&w.Side==side&&
            w.FillAt<at&&(acrossCost||w.OriginalCost==cost)).ToArray();
        // Contradictory quote facts at the same source clock must not be pooled.
        if(rows.GroupBy(w=>w.FillAt).Any(g=>g.Select(w=>(w.ExitBid,w.ExitAsk)).Distinct().Count()!=1))return null;
        var groups=rows.GroupBy(w=>w.TriggerAt).OrderBy(g=>g.Key).TakeLast(maximumEvents).ToArray();
        int days=groups.Select(g=>g.Max(w=>w.FillAt)/86400000L).Distinct().Count();
        if(groups.Length<minimumTriggers||days<minimumDays)return null;
        var kept=groups.SelectMany(g=>g.Distinct()).ToArray();
        return new(source,symbol,side,cost,at,acrossCost,groups.Length,days,kept.Max(w=>w.FillAt),kept);
    }
    public static NativeStopQuoteProjection? Project(NativeRemainingMoneyState s,decimal stop,NativeStopQuoteSupport fit,
        decimal? futureFundingDebitCeiling,decimal? otherUnembeddedDebitCeiling)
    {
        var p=s.Position;var mark=s.CurrentMark;
        if(s.EvidenceIdentity!=fit.SourceIdentity||p.Symbol!=fit.Symbol||mark.Symbol!=p.Symbol||
            p.Side!=fit.Side||p.Side is not (1 or -1)||fit.TargetCost is not (0 or 2)||s.DecisionAt!=fit.At||
            s.KnownAt<=0||s.KnownAt>s.DecisionAt||mark.At!=s.DecisionAt||p.EntryAt<=0||p.EntryAt>s.DecisionAt||
            p.MonetaryDomain!="MODEL_REPLAY"||p.EntryPrice is not >0m||p.Units<=0m||mark.Bid<=0m||mark.Ask<mark.Bid||
            mark.EurCredit<=0m||mark.EurDebit<mark.EurCredit||mark.ExitFeePerUnit<0m||mark.ExitFeeFloor<0m||
            mark.SellFeePerUnit<0m||stop<=0m||p.Side*((p.Side>0?mark.Bid:mark.Ask)-stop)<=0m||
            futureFundingDebitCeiling<0m||otherUnembeddedDebitCeiling<0m||
            mark.LiquidationSlippagePerSide is not decimal slip||slip<0m||
            Math.Abs(slip-(mark.Ask-mark.Bid)*fit.TargetCost/2m)>.000000000001m||
            fit.Witnesses.Length==0||fit.LatestAvailableAt>=s.DecisionAt||
            fit.Witnesses.Max(w=>w.FillAt)!=fit.LatestAvailableAt||
            fit.Witnesses.Select(w=>w.TriggerAt).Distinct().Count()!=fit.Triggers||
            fit.Witnesses.Any(w=>!ModelWitness(w)||w.SourceIdentity!=fit.SourceIdentity||w.Symbol!=fit.Symbol||
                w.Side!=fit.Side||w.FillAt>=s.DecisionAt||!fit.AcrossCost&&w.OriginalCost!=fit.TargetCost)||
            fit.Witnesses.GroupBy(w=>w.FillAt).Any(g=>g.Select(w=>(w.ExitBid,w.ExitAsk)).Distinct().Count()!=1))return null;
        try
        {
            decimal current=NativeExecutableEconomics.LiquidationIncremental(mark,p.Side,p.Units,p.EntryPrice.Value);
            decimal Down(decimal price,decimal spread,decimal exitSlip)
            {
                var q=mark with {Bid=p.Side>0?price:price-spread,Ask=p.Side>0?price+spread:price,
                    LiquidationSlippagePerSide=exitSlip};
                return Math.Max(0m,current-NativeExecutableEconomics.LiquidationIncremental(q,p.Side,p.Units,p.EntryPrice.Value));
            }
            decimal baseline=Down(stop,mark.Ask-mark.Bid,slip),worst=baseline;
            long? trigger=null;
            // Each distinct trigger contributes a single worst scenario.
            // No probability or guaranteed stop bound is inferred from this maximum.
            foreach(var group in fit.Witnesses.GroupBy(w=>w.TriggerAt).OrderBy(g=>g.Key))
            {
                decimal projected=group.Max(w=>
                {
                    decimal price=stop*w.ExitSide/w.Stop,spread=stop*(w.ExitAsk-w.ExitBid)/w.Stop;
                    return Down(price,spread,spread*fit.TargetCost/2m);
                });
                if(projected>worst){worst=projected;trigger=group.Key;}
            }
            return new(baseline,worst,worst-baseline,worst+futureFundingDebitCeiling+otherUnembeddedDebitCeiling,trigger,fit.Triggers);
        }
        catch(ArgumentException){return null;}
    }
}

// Remaining-action forecasts are already conditional on an exact action
// recipe. Calibration never combines costs, residual volumes, symbols or
// horizons merely because the raw model uses the same feature names.
public sealed record NativeContextForecast(string SourceIdentity,string RecipeKey,string Information,string Identity,
    long At,decimal Prior,decimal Geometry,decimal Context);
public sealed record NativeContextFeedback(NativeContextForecast Forecast,long AvailableAt,decimal ObservedAdvantage);
public sealed record NativeContextAdaptation(decimal Prior,decimal MsePrediction,decimal UtilityPrediction,
    string MseChoice,string UtilityChoice,int Clocks,int Days,long? LatestAvailableAt,
    int UtilityDisagreementDays,decimal MatureIncrementalUtility,string Status)
{
    public bool PortfolioProfitCertified=>false;
    public bool CapitalOpportunityPriced=>false;
}
public static class NativeRemainingContextAdaptation
{
    static bool Valid(NativeContextForecast x)=>!string.IsNullOrWhiteSpace(x.SourceIdentity)&&
        !string.IsNullOrWhiteSpace(x.RecipeKey)&&!string.IsNullOrWhiteSpace(x.Information)&&
        !string.IsNullOrWhiteSpace(x.Identity)&&x.At>0;
    public static NativeContextAdaptation? Fit(IEnumerable<NativeContextFeedback> prefix,NativeContextForecast current,
        int minimumClocks=8,int minimumDays=3,int minimumDisagreementDays=3,int maximumClocks=168)
    {
        if(minimumClocks<2||minimumDays<2||minimumDisagreementDays<2||maximumClocks<minimumClocks)
            throw new ArgumentException("CONTEXT_ADAPTATION_SUPPORT_MINIMA");
        if(!Valid(current))return null;
        var matching=prefix.Where(r=>Valid(r.Forecast)&&r.Forecast.SourceIdentity==current.SourceIdentity&&
            r.Forecast.RecipeKey==current.RecipeKey&&r.Forecast.Information==current.Information&&
            r.Forecast.Identity!=current.Identity&&r.Forecast.At<current.At&&
            r.AvailableAt>r.Forecast.At&&r.AvailableAt<current.At).ToArray();
        if(matching.Select(r=>r.Forecast.Identity).Distinct(StringComparer.Ordinal).Count()!=matching.Length)
            throw new ArgumentException("CONTEXT_ADAPTATION_DUPLICATE_IDENTITY");
        var clocks=matching.GroupBy(r=>r.Forecast.At).OrderBy(g=>g.Key).TakeLast(maximumClocks).ToArray();
        var days=clocks.GroupBy(g=>g.Key/86400000L).ToArray();
        long? latest=clocks.Length==0?null:clocks.SelectMany(g=>g).Max(r=>r.AvailableAt);
        NativeContextAdaptation PriorOnly(string status)=>new(current.Prior,current.Prior,current.Prior,
            "PRIOR","PRIOR",clocks.Length,days.Length,latest,0,0m,status);
        if(clocks.Length<minimumClocks||days.Length<minimumDays)return PriorOnly("INSUFFICIENT_MATURE_MATCHED_SUPPORT");
        // Fixed exploratory candidate family, not optimized on the current label.
        // Equal calendar day mass, then equal decision-clock mass within day.
        var candidates=new List<(string Name,int Kind,decimal Weight)>{("PRIOR",0,0m)};
        foreach(decimal w in new[]{.25m,.5m,.75m,1m})
        {
            candidates.Add(("GEOMETRY_"+(int)(w*100m),1,w));
            candidates.Add(("CONTEXT_"+(int)(w*100m),2,w));
        }
        decimal Prediction(NativeContextForecast x,(string Name,int Kind,decimal Weight) c)
            =>x.Prior+c.Weight*((c.Kind==1?x.Geometry:c.Kind==2?x.Context:x.Prior)-x.Prior);
        decimal Sq(decimal x)=>x*x;
        decimal Utility(NativeContextFeedback r,(string Name,int Kind,decimal Weight) c)
            =>r.ObservedAdvantage*((Prediction(r.Forecast,c)>0m?1m:0m)-(r.Forecast.Prior>0m?1m:0m));
        decimal DayMean(IEnumerable<IGrouping<long,NativeContextFeedback>> day,Func<NativeContextFeedback,decimal> f)
            =>day.Average(g=>g.Average(f));
        var scores=candidates.Select((c,i)=>
        {
            var values=days.Select(day=>DayMean(day,r=>Utility(r,c))).ToArray();
            int disagreement=days.Count(day=>day.Any(g=>g.Any(r=>(Prediction(r.Forecast,c)>0m)!=(r.Forecast.Prior>0m))));
            return new {Candidate=c,Index=i,Mse=days.Average(day=>DayMean(day,r=>Sq(Prediction(r.Forecast,c)-r.ObservedAdvantage))),
                Utility=values.Average(),Disagreement=disagreement,Positive=values.Count(x=>x>0m),Negative=values.Count(x=>x<0m)};
        }).ToArray();
        var mse=scores.OrderBy(x=>x.Mse).ThenBy(x=>x.Index).First();
        var utility=scores.Where(x=>x.Disagreement>=minimumDisagreementDays&&x.Utility>0m&&x.Positive>x.Negative)
            .OrderByDescending(x=>x.Utility).ThenBy(x=>x.Index).FirstOrDefault()??scores[0];
        return new(current.Prior,Prediction(current,mse.Candidate),Prediction(current,utility.Candidate),
            mse.Candidate.Name,utility.Candidate.Name,clocks.Length,days.Length,latest,
            utility.Disagreement,utility.Utility,"MATCHED_MATURE_PREQUENTIAL_CALIBRATION");
    }
}
