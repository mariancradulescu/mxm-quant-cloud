using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Historical conditional outcomes on a common liquidation reference. No quote
// is projected into the current clock and no missing capital price is set to zero.
public sealed record NativeMatureHeldObservation(string SourceIdentity,string PhysicalIdentity,string ComparisonKey,long Origin,long At,
    NativeObservedRemainingLabel[] Labels);
public sealed record NativeMatureHeldValue(decimal ResidualUnits,string Action,decimal MeanIncrementalNet,
    decimal MeanSignedFunding,decimal MeanOccupiedUnitHours,decimal WorstObservedIncrementalLoss,
    decimal AdvantageOverClose,decimal AdditionalUnitHoursOverClose,decimal? BreakEvenCapitalEurPerUnitHour);
public sealed record NativeMatureHeldReview(string ComparisonKey,long At,decimal? CurrentLiquidationIncrement,
    int MatchedStates,int Origins,int Days,long LatestAvailableAt,NativeMatureHeldValue[] Alternatives)
{
    public bool CapitalOpportunityPriceKnown=>false;
    public bool RiskTransitionCertified=>false;
    public bool EconomicActionAuthorized=>false;
}
public static class NativeMatureHeldManagement
{
    // Exact matched physical scenario cohort, equal day and origin mass.
    // The full mature prefix is used, not a fixed retrospective window.
    public static NativeMatureHeldReview? Estimate(string sourceIdentity,string key,long origin,long at,decimal units,decimal minimum,
        decimal step,decimal? current,IEnumerable<NativeMatureHeldObservation> history)
    {
        bool Grid(decimal n)=>n>=minimum&&n%step==0m;
        if(string.IsNullOrWhiteSpace(sourceIdentity)||string.IsNullOrWhiteSpace(key)||origin<=0||at<=origin||minimum<=0m||step<=0m||!Grid(units))return null;
        var roster=new List<decimal>{0m,units};
        decimal smallest=decimal.Ceiling(minimum/step)*step;
        for(decimal residual=smallest;units-residual>=minimum;residual+=step)roster.Add(residual);
        roster.Sort();
        bool Valid(NativeMatureHeldObservation s)
        {
            if(s.SourceIdentity!=sourceIdentity||s.ComparisonKey!=key||s.Origin>=origin||s.Origin<=0||s.At<=s.Origin||s.At>=at||
                s.Labels.Length!=roster.Count||string.IsNullOrWhiteSpace(s.PhysicalIdentity)||
                !s.Labels.Select(l=>l.ResidualUnits).OrderBy(n=>n).SequenceEqual(roster))return false;
            var first=s.Labels[0];
            foreach(var l in s.Labels)
            {
                if(l.ComparisonKey!=key||l.PositionIdentity!=first.PositionIdentity||l.Origin!=s.Origin||l.DecisionAt!=s.At||
                    l.CurrentLiquidationIncrement!=first.CurrentLiquidationIncrement||
                    l.ClosedUnits+l.ResidualUnits!=units||l.AvailableAt>=at||l.AvailableAt<=s.At||
                    l.FutureSignedFunding is not decimal funding||l.IncrementalNet is not decimal net||
                    net!=l.IncrementalPriceAndExitCosts+funding)return false;
                string action=l.ResidualUnits==0m?"CLOSE":l.ClosedUnits==0m?"HOLD":"REDUCE";
                if(l.Action!=action||
                    (l.ClosedUnits>0m?(l.FirstExitAt is not long x||x<=s.At||x>l.AvailableAt):l.FirstExitAt.HasValue)||
                    (l.ResidualUnits>0m?(l.ResidualExitAt is not long y||y<=s.At||y>l.AvailableAt):l.ResidualExitAt.HasValue)||
                    (l.FirstExitAt.HasValue&&l.ResidualExitAt.HasValue&&l.ResidualExitAt<=l.FirstExitAt))return false;
            }
            return true;
        }
        var rows=history.Where(Valid).OrderBy(s=>s.PhysicalIdentity,StringComparer.Ordinal).ToArray();
        if(rows.Select(s=>s.PhysicalIdentity).Distinct(StringComparer.Ordinal).Count()!=rows.Length)
            throw new ArgumentException("MATURE_HELD_DUPLICATE_PHYSICAL_IDENTITY");
        var days=rows.GroupBy(s=>s.Origin/86400000L).OrderBy(g=>g.Key).ToArray();
        if(days.Length<2)return null; // minimum to observe cross-day variation
        decimal Hours(NativeObservedRemainingLabel l)=>((l.FirstExitAt.GetValueOrDefault(l.DecisionAt)-l.DecisionAt)*l.ClosedUnits+
            (l.ResidualExitAt.GetValueOrDefault(l.DecisionAt)-l.DecisionAt)*l.ResidualUnits)/3600000m;
        decimal Mean(decimal residual,Func<NativeObservedRemainingLabel,decimal> measure)=>days.Average(day=>
            day.GroupBy(s=>s.Origin).Average(g=>g.Average(s=>measure(s.Labels.Single(l=>l.ResidualUnits==residual)))));
        decimal close=Mean(0m,l=>l.IncrementalNet!.Value),closeHours=Mean(0m,Hours);
        var values=roster.Select(residual=>{
            decimal net=Mean(residual,l=>l.IncrementalNet!.Value),hours=Mean(residual,Hours);
            decimal delta=net-close,extra=hours-closeHours;
            return new NativeMatureHeldValue(residual,residual==0m?"CLOSE":residual==units?"HOLD":"REDUCE",
                net,Mean(residual,l=>l.FutureSignedFunding!.Value),hours,
                Math.Max(0m,-rows.Min(s=>s.Labels.Single(l=>l.ResidualUnits==residual).IncrementalNet!.Value)),
                delta,extra,extra>0m?delta/extra:null);
        }).ToArray();
        return new(key,at,current,rows.Length,rows.Select(s=>s.Origin).Distinct().Count(),days.Length,
            rows.Max(s=>s.Labels.Max(l=>l.AvailableAt)),values);
    }

    // The funded ledger must be the authoritative current held state. This
    // produces monetary proposals, not an instruction to release capital.
    public static NativeMatureHeldReview? AssessLedger(NativeFundedLedger ledger,NativePortfolioLossBudget budget,
        string positionId,string sourceIdentity,int horizonHours,int cost,long origin,decimal minimum,decimal step,
        IEnumerable<NativeMatureHeldObservation> history)
    {
        var state=ledger.RemainingMoneyState(positionId,budget.At,minimum,step);
        if(state is null||!budget.LiquidationSupported||!budget.LiquidationEquity.HasValue||
            ledger.Summary(budget.At).LiquidationEquityEur!=budget.LiquidationEquity||!ledger.MatchesExposureRoster(budget))return null;
        var p=state.Position;
        if(p.EntryPrice is not decimal entry||horizonHours<=0||cost<0)return null;
        string comparisonKey=NativeActionTargets.Hash(new {Recipe="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1",p.Symbol,p.Side,
            Units=p.Units,Minimum=(decimal?)minimum,Step=(decimal?)step,HorizonHours=horizonHours,Cost=cost});
        if(NativeExecutableEconomics.LiquidationIncrementalOrUnknown(state.CurrentMark,p.Side,p.Units,entry) is not decimal current)
            return null;
        return Estimate(sourceIdentity,comparisonKey,origin,budget.At,p.Units,minimum,step,current,history);
    }
}
