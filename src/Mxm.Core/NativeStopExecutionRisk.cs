using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Causal empirical support for adverse execution after a native stop.
// The stop observation is not the fill. These samples are conditional
// modeled executions, not a broker guarantee or continuous-DD certificate.
public sealed record NativeStopExecutionObservation(string SourceIdentity,string Symbol,int Side,int CostScenario,
    long TriggerAt,long FillAt,decimal Stop,decimal ExitSide,decimal ExpectedSlip,decimal ExitSlip,
    bool CompleteTriggerCoverage,bool UnambiguousTrigger)
{
    public decimal SignedQuoteGapFraction=>Side*(Stop-ExitSide)/Stop;
    public decimal SignedAdditionalSlipFraction=>(ExitSlip-ExpectedSlip)/Stop;
}
public sealed record NativeStopExecutionSupport(string SourceIdentity,string Symbol,int Side,int CostScenario,
    long DecisionAt,int DistinctTriggers,int MaturityDays,long LatestAvailableAt,
    decimal MeanSignedQuoteGapFraction,decimal MeanSignedAdditionalSlipFraction,
    decimal MeanPositiveExecutionGapFraction,decimal WorstObservedExecutionGapFraction,
    NativeStopExecutionObservation[] MatchedEvents)
{
    public bool CertifiedLossBound=>false;
}
public sealed record NativeStopResidualProjection(decimal CurrentLiquidationIncrement,decimal BaselineStopIncrement,
    decimal BaselineAdditionalDownside,decimal WorstProjectedAdditionalDownside,decimal IncrementalGapAllowance,
    decimal? FundingAndOtherDebitCeiling,decimal? ConditionalResidualReserve,int DistinctTriggers)
{
    public bool CertifiedLossBound=>false;
}

public static class NativeStopExecutionRisk
{
    static bool Valid(NativeStopExecutionObservation x)=>!string.IsNullOrWhiteSpace(x.SourceIdentity)&&
        !string.IsNullOrWhiteSpace(x.Symbol)&&x.Side is 1 or -1&&x.CostScenario>=0&&x.TriggerAt>0&&x.FillAt>x.TriggerAt&&
        x.Stop>0m&&x.ExitSide>0m&&x.ExpectedSlip>=0m&&x.ExitSlip>=0m&&x.CompleteTriggerCoverage&&x.UnambiguousTrigger;

    // Multiple portfolios may observe the same raw market event. Count
    // each trigger clock once within a source/symbol/side/cost stratum;
    // take the worst combined observed execution gap within that event.
    public static NativeStopExecutionSupport? Estimate(IEnumerable<NativeStopExecutionObservation> prefix,
        string source,string symbol,int side,int cost,long at,int minimumTriggers=24,int minimumDays=5,int maximumEvents=168)
    {
        if(minimumTriggers<2||minimumDays<2||maximumEvents<minimumTriggers)throw new ArgumentException("STOP_EXECUTION_SUPPORT_MINIMA");
        if(string.IsNullOrWhiteSpace(source)||string.IsNullOrWhiteSpace(symbol)||side is not (1 or -1)||at<=0)return null;
        var rows=prefix.Where(x=>Valid(x)&&x.SourceIdentity==source&&x.Symbol==symbol&&x.Side==side&&
            x.CostScenario==cost&&x.FillAt<at).GroupBy(x=>x.TriggerAt)
            .Select(g=>g.OrderByDescending(x=>x.SignedQuoteGapFraction+x.SignedAdditionalSlipFraction)
                .ThenBy(x=>x.FillAt).ThenBy(x=>x.Stop).ThenBy(x=>x.ExitSide).ThenBy(x=>x.ExpectedSlip).ThenBy(x=>x.ExitSlip).First())
            .OrderBy(x=>x.TriggerAt).TakeLast(maximumEvents).ToArray();
        int days=rows.Select(x=>x.FillAt/86400000L).Distinct().Count();
        if(rows.Length<minimumTriggers||days<minimumDays)return null;
        decimal gap(NativeStopExecutionObservation x)=>Math.Max(0m,x.SignedQuoteGapFraction+x.SignedAdditionalSlipFraction);
        return new(source,symbol,side,cost,at,rows.Length,days,rows.Max(x=>x.FillAt),
            rows.Average(x=>x.SignedQuoteGapFraction),rows.Average(x=>x.SignedAdditionalSlipFraction),
            rows.Average(gap),rows.Max(gap),rows);
    }

    // Reprice a held fragment from its *current* cash-incremental liquidation.
    // All scenario prices use current signed FX/fee terms, not future FX.
    // A missing financing or other debit ceiling prevents an all-in reserve.
    public static NativeStopResidualProjection? Project(NativeRemainingMoneyState state,decimal stop,
        NativeStopExecutionSupport support,decimal? futureFundingDebitCeiling,decimal? otherUnembeddedDebitCeiling)
    {
        var p=state.Position;var mark=state.CurrentMark;
        if(p.Symbol!=support.Symbol||p.Side!=support.Side||state.DecisionAt!=support.DecisionAt||
            support.LatestAvailableAt>=state.DecisionAt||support.MatchedEvents.Length!=support.DistinctTriggers||
            support.MatchedEvents.Length==0||support.MatchedEvents.Any(x=>!Valid(x)||x.FillAt>=state.DecisionAt||
                x.SourceIdentity!=support.SourceIdentity||x.Symbol!=support.Symbol||x.Side!=support.Side||x.CostScenario!=support.CostScenario)||
            support.MatchedEvents.Select(x=>x.TriggerAt).Distinct().Count()!=support.DistinctTriggers||
            p.MonetaryDomain!="MODEL_REPLAY"||p.EntryPrice is not >0m||p.Units<=0m||p.Side is not (1 or -1)||
            state.KnownAt<=0||state.KnownAt>state.DecisionAt||mark.At!=state.DecisionAt||mark.Symbol!=p.Symbol||
            mark.Bid<=0m||mark.Ask<mark.Bid||mark.EurCredit<=0m||mark.EurDebit<mark.EurCredit||
            mark.ExitFeePerUnit<0m||mark.ExitFeeFloor<0m||mark.SellFeePerUnit<0m||
            mark.LiquidationSlippagePerSide is not decimal slip||slip<0m||stop<=0m||
            p.Side*((p.Side>0?mark.Bid:mark.Ask)-stop)<=0m||futureFundingDebitCeiling<0m||otherUnembeddedDebitCeiling<0m)return null;
        decimal Liquidation(decimal price,decimal exitSlip)
        {
            // Shift both sides consistently; only the executable side enters
            // this native settlement. No spread or entry fee is charged twice.
            decimal shift=price-(p.Side>0?mark.Bid:mark.Ask);
            var q=mark with {Bid=mark.Bid+shift,Ask=mark.Ask+shift,LiquidationSlippagePerSide=exitSlip};
            if(q.Bid<=0m||q.Ask<q.Bid)throw new ArgumentException("STOP_PROJECTION_PRICE_DOMAIN");
            return NativeExecutableEconomics.LiquidationIncremental(q,p.Side,p.Units,p.EntryPrice.Value);
        }
        try
        {
            decimal current=NativeExecutableEconomics.LiquidationIncremental(mark,p.Side,p.Units,p.EntryPrice.Value),
                baseline=Liquidation(stop,slip),baseLoss=Math.Max(0m,current-baseline);
            decimal worst=baseLoss;
            foreach(var x in support.MatchedEvents)
            {
                decimal projectedSide=stop-p.Side*stop*x.SignedQuoteGapFraction;
                decimal projectedSlip=Math.Max(0m,slip+stop*x.SignedAdditionalSlipFraction);
                worst=Math.Max(worst,Math.Max(0m,current-Liquidation(projectedSide,projectedSlip)));
            }
            decimal? debit=futureFundingDebitCeiling+otherUnembeddedDebitCeiling;
            return new(current,baseline,baseLoss,worst,worst-baseLoss,debit,worst+debit,support.DistinctTriggers);
        }
        catch(ArgumentException){return null;}
    }
}
