using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Values are supplied by an official as-of observation. A scenario calendar
// collected later remains useful research evidence but is not known in the past.
public sealed record NativeExecutabilityEvidence(string Symbol,long KnownAt,long At,
    bool OpenNow,long? SessionClosesAt,long? ExitRequestBudgetMs,long ObservationCadenceMs,
    string SourceIdentity,bool HolidayExceptionsCovered,bool HistoricallyApplicable)
{
    public string EvidenceKind {get;init;}="OFFICIAL_CURRENT_SCHEDULE";

    public long? LastPlannedRequestAt=>SessionClosesAt is long close&&ExitRequestBudgetMs is long latency&&
        latency>=0&&ObservationCadenceMs>0 ? close-latency-ObservationCadenceMs:null;
}
public sealed record NativeExposureLoss(string Identity,string Symbol,bool Pending,decimal Units,
    decimal? StopAndCostLoss,decimal? EmpiricalAllInLoss,decimal? AdditionalInterruptionLoss,
    decimal? AdditionalResidualLoss,bool RetentionCrossesInterruption,long KnownAt)
{
    // Empirical loss is an all-in alternative to the bracket, never added twice.
    public decimal? Total=>StopAndCostLoss>=0m&&EmpiricalAllInLoss>=0m&&
        AdditionalResidualLoss is >=0m&&(!RetentionCrossesInterruption||AdditionalInterruptionLoss is >=0m)
        ?Math.Max(StopAndCostLoss.GetValueOrDefault(),EmpiricalAllInLoss.GetValueOrDefault())+AdditionalResidualLoss.GetValueOrDefault()+
            (RetentionCrossesInterruption?AdditionalInterruptionLoss!.Value:0m):null;
}
public sealed record NativePortfolioLossBudget(long At,decimal? LiquidationEquity,decimal? PeakEquity,
    NativeExposureLoss[] HeldAndPending,bool LiquidationSupported,bool PeakSupported)
{
    public decimal? Headroom=>LiquidationSupported&&PeakSupported&&LiquidationEquity is >0m&&
        PeakEquity is >0m&&PeakEquity>=LiquidationEquity
        ?LiquidationEquity-.70m*PeakEquity:null;
}
public sealed record NativeExposureVerdict(bool Eligible,string Reason,decimal? TotalLoss,decimal? Headroom,
    bool ContinuousDrawdownCertified=false);
public sealed record NativeResidualExposureAlternative(string Action,decimal ResidualUnits,
    NativeExposureLoss? ResidualRisk,decimal? RemainingExpectedNet,decimal? CompetingCapitalValue,
    decimal? FutureCost,decimal? FutureFundingDebit,long LatestMatureEvidenceAt)
{
    public string PositionIdentity {get;init;}="";
    public string ComparisonKey {get;init;}="";
    public decimal OriginalUnits {get;init;}
    public long DecisionAt {get;init;}
    public bool IndividualCounterfactualSupported {get;init;}
    public bool HistoricalPolicyContinuationOnly {get;init;}
}
public sealed record NativeExposureManagement(string Action,decimal ResidualUnits,string Reason,
    decimal? RemainingValue,bool EconomicDominanceDemonstrated,bool BrokerActionTransmitted=false);

public static class NativeExecutionExposureControl
{
    static bool CalendarKnown(NativeExecutabilityEvidence? e,long at,string symbol)=>e is not null&&
        e.Symbol==symbol&&e.At==at&&e.KnownAt>0&&e.KnownAt<=at&&e.HistoricallyApplicable&&
        (e.EvidenceKind=="CAUSAL_OBSERVED_SUPPORT_MODEL"||e.HolidayExceptionsCovered)&&!string.IsNullOrWhiteSpace(e.SourceIdentity);
    public static NativeExposureVerdict Underwrite(NativePortfolioLossBudget p,
        NativeExposureLoss candidate,NativeExecutabilityEvidence? execution,long commitmentUntil,
        string? replacingIdentity=null)
    {
        NativeExposureVerdict No(string reason,decimal? risk=null)=>new(false,reason,risk,p.Headroom);
        if(candidate.KnownAt>p.At||candidate.KnownAt<=0||candidate.Units<=0m||commitmentUntil<=p.At)
            return No("LOSS_IDENTITY_OR_CLOCK_INVALID");
        if(!CalendarKnown(execution,p.At,candidate.Symbol))return No("OFFICIAL_CALENDAR_NOT_KNOWN_ASOF");
        if(!execution!.OpenNow)return No("MARKET_NOT_EXECUTABLE_NOW");
        if(execution.LastPlannedRequestAt is not long safe)return No("EXECUTION_LATENCY_OR_SESSION_BOUND_UNKNOWN");
        bool crossing=commitmentUntil>=safe;
        if(crossing&&!candidate.RetentionCrossesInterruption)return No("RETENTION_INTERRUPTION_NOT_ACCOUNTED");
        if(candidate.RetentionCrossesInterruption&&candidate.AdditionalInterruptionLoss is null)
            return No("INTERRUPTION_DOWNSIDE_UNPRICED");
        if(candidate.Total is not decimal own)return No("CANDIDATE_LOSS_COMPONENT_UNPRICED");
        var existing=p.HeldAndPending.Where(x=>x.Identity!=replacingIdentity).ToArray();
        if(existing.Select(x=>x.Identity).Distinct(StringComparer.Ordinal).Count()!=existing.Length||
            existing.Any(x=>x.KnownAt>p.At||x.KnownAt<=0||x.Units<=0m||x.Total is null))
            return No("HELD_PENDING_AGGREGATE_UNPRICED");
        decimal total=existing.Sum(x=>x.Total!.Value)+own;
        if(p.Headroom is not decimal room||room<=0m)return No("COMMON_LIQUIDATION_OR_PEAK_UNSUPPORTED",total);
        // Strict inequality: exactly 30% is ineligible.
        return total<room?new(true,"SUPPORTED_CONDITIONAL_LOSS_BUDGET",total,room):
            No("STRICT_COMMON_DRAWDOWN_BUDGET_EXCEEDED",total);
    }
    public static NativeExposureManagement Manage(NativePortfolioLossBudget p,NativeExposureLoss held,
        NativeExecutabilityEvidence? execution,long commitmentUntil,decimal minimumUnits,decimal unitStep,
        NativeResidualExposureAlternative[] alternatives)
    {
        if(held.Pending||held.Units<=0m||minimumUnits<=0m||unitStep<=0m)
            throw new ArgumentException("MANAGEMENT_HELD_VOLUME_IDENTITY");
        bool supported=Underwrite(p,held,execution,commitmentUntil,held.Identity).Eligible;
        var valid=new List<(NativeResidualExposureAlternative A,decimal Value)>();
        foreach(var a in alternatives)
        {
            if(a.PositionIdentity!=held.Identity||a.OriginalUnits!=held.Units||a.DecisionAt!=p.At||
                string.IsNullOrWhiteSpace(a.ComparisonKey)||!a.IndividualCounterfactualSupported||a.HistoricalPolicyContinuationOnly)
                continue;
            if(a.LatestMatureEvidenceAt>=p.At||a.LatestMatureEvidenceAt<=0||
                a.RemainingExpectedNet is not decimal net||a.CompetingCapitalValue is not decimal competing||
                a.FutureCost is not decimal costs||a.FutureFundingDebit is not decimal funding||
                costs<0m||competing<0m||a.ResidualUnits<0m||a.ResidualUnits>held.Units)continue;
            bool volume=a.ResidualUnits==0m||a.ResidualUnits>=minimumUnits&&
                a.ResidualUnits/unitStep==decimal.Truncate(a.ResidualUnits/unitStep);
            if(!volume)continue;
            string action=a.ResidualUnits==0m?"CLOSE":a.ResidualUnits==held.Units?"HOLD":"REDUCE";
            if(a.Action!=action)continue;
            if(a.ResidualUnits>0m&&(a.ResidualRisk is not { } residual||residual.Units!=a.ResidualUnits||
                !Underwrite(p,residual,execution,commitmentUntil,held.Identity).Eligible))continue;
            // ExpectedRemainingNet already includes future costs and funding.
            // Those components are explicit for audit, not deducted a second time.
            valid.Add((a,net-competing));
        }
        if(valid.Select(x=>x.A.ComparisonKey).Distinct(StringComparer.Ordinal).Count()>1)
            valid.Clear(); // incompatible remaining-value targets cannot establish dominance
        if(valid.Count>0)
        {
            var best=valid.OrderByDescending(x=>x.Value).ThenBy(x=>x.A.ResidualUnits).First();
            return new(best.A.Action,best.A.ResidualUnits,"MATURE_COMPATIBLE_REMAINING_ACTION_VALUE",
                best.Value,true);
        }
        if(!supported)return new("CLOSE",0m,"UNSUPPORTED_RETENTION_OR_COMMON_LOSS_BUDGET",null,false);
        return new("HOLD",held.Units,"REMAINING_ECONOMIC_COMPARISON_UNSUPPORTED",null,false);
    }
}
