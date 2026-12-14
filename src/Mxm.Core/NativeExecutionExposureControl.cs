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
    // Default remains explicitly conditional legacy for frozen experiments.
    // Continuous-upper authority must be bound to the ledger at every transition.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequiresContinuousPeakUpper {get;init;}
    public static decimal? ComputeHeadroom(decimal? liquidationEquity,decimal? peakEquity,
        bool liquidationSupported,bool peakSupported)
        =>liquidationSupported&&peakSupported&&liquidationEquity is >0m&&
            peakEquity is >0m&&peakEquity>=liquidationEquity
            ?liquidationEquity-.70m*peakEquity:null;
    public decimal? Headroom=>ComputeHeadroom(LiquidationEquity,PeakEquity,LiquidationSupported,PeakSupported);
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
    // Explicit, as-of evidence for the comparison; absent is unknown, not false.
    public decimal? ClosedUnits {get;init;}
    public decimal? ReferenceLiquidationEquity {get;init;}
    public bool? FinanciallyFeasible {get;init;}
    public bool? ExecutionFeasible {get;init;}
    public string FeasibilityEvidenceIdentity {get;init;}="";
    public long FeasibilityKnownAt {get;init;}
    public bool ResidualRiskFromCurrentLiquidation {get;init;}
    public bool? CommonTrajectoryRiskAdmissible {get;init;}
}
public sealed record NativeRemainingActionAssessment(decimal ResidualUnits,string Action,
    string ContractStatus,string FinancialStatus,string ExecutionStatus,string ProtectionStatus,
    string EconomicStatus,decimal? Value);
public sealed record NativeExposureManagement(string Action,decimal ResidualUnits,string Reason,
    decimal? RemainingValue,bool EconomicDominanceDemonstrated,bool BrokerActionTransmitted=false)
{
    public bool ProtectiveActionRequired {get;init;}
    // Obligation is not evidence that a close can execute at this clock.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? ProtectiveCloseExecutionFeasible {get;init;}
    public bool ComparableSubsetSuperiority {get;init;}
    public bool ContractVolumeDomainComplete {get;init;}
    public decimal? ContractVolumeAlternatives {get;init;}
    public int SupportedAlternatives {get;init;}
    public int ProvenExcludedAlternatives {get;init;}
    public NativeRemainingActionAssessment[] Assessments {get;init;}=Array.Empty<NativeRemainingActionAssessment>();
}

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
        // Validate identity before replacing anything; filtering first could
        // hide duplicated commitments and artificially reduce aggregate risk.
        if(string.IsNullOrWhiteSpace(candidate.Identity)||p.HeldAndPending.Any(x=>string.IsNullOrWhiteSpace(x.Identity))||
            p.HeldAndPending.Select(x=>x.Identity).Distinct(StringComparer.Ordinal).Count()!=p.HeldAndPending.Length)
            return No("HELD_PENDING_IDENTITY_AMBIGUOUS");
        var matching=p.HeldAndPending.Where(x=>x.Identity==candidate.Identity).ToArray();
        if(replacingIdentity is null?matching.Length!=0:
            replacingIdentity!=candidate.Identity||matching.Length!=1||
            matching[0].Symbol!=candidate.Symbol||matching[0].Pending!=candidate.Pending)
            return No("HELD_PENDING_REPLACEMENT_IDENTITY_INVALID");
        var existing=p.HeldAndPending.Where(x=>x.Identity!=replacingIdentity).ToArray();
        if(existing.Any(x=>x.KnownAt>p.At||x.KnownAt<=0||x.Units<=0m||x.Total is null))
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
        var assessments=new List<NativeRemainingActionAssessment>();
        var excluded=new HashSet<decimal>();
        var duplicateVolumes=alternatives.GroupBy(a=>a.ResidualUnits).Where(g=>g.Count()!=1)
            .Select(g=>g.Key).ToHashSet();
        bool OnGrid(decimal units)=>units>=minimumUnits&&units/unitStep==decimal.Truncate(units/unitStep);
        bool originalContract=OnGrid(held.Units);
        decimal minSteps=decimal.Ceiling(minimumUnits/unitStep);
        decimal? domain=originalContract?2m+Math.Max(0m,held.Units/unitStep-2m*minSteps+1m):null;
        bool portfolioIdentity=p.HeldAndPending.Count(x=>x.Identity==held.Identity)==1&&
            p.HeldAndPending.Any(x=>x==held);
        bool referenceKnown=portfolioIdentity&&p.LiquidationSupported&&p.LiquidationEquity.HasValue;
        bool calendar=CalendarKnown(execution,p.At,held.Symbol);
        foreach(var a in alternatives)
        {
            string action=a.ResidualUnits==0m?"CLOSE":a.ResidualUnits==held.Units?"HOLD":"REDUCE";
            string contract="UNKNOWN",financial="UNKNOWN",executable="UNKNOWN",protection="UNKNOWN",economic="UNKNOWN";
            decimal? value=null;
            bool identity=a.PositionIdentity==held.Identity&&a.OriginalUnits==held.Units&&a.DecisionAt==p.At&&
                a.ClosedUnits==held.Units-a.ResidualUnits&&a.Action==action;
            bool volume=originalContract&&a.ResidualUnits>=0m&&a.ResidualUnits<=held.Units&&
                (a.ResidualUnits==0m||OnGrid(a.ResidualUnits))&&
                (a.ClosedUnits==0m||a.ClosedUnits is decimal closed&&OnGrid(closed));
            if(!identity)contract="IDENTITY_UNSUPPORTED";
            else if(!volume)contract="INFEASIBLE";
            else
            {
                contract="FEASIBLE";
                bool evidence=referenceKnown&&a.ReferenceLiquidationEquity==p.LiquidationEquity&&
                    !string.IsNullOrWhiteSpace(a.FeasibilityEvidenceIdentity)&&a.FeasibilityKnownAt>0&&a.FeasibilityKnownAt<=p.At;
                if(evidence&&!duplicateVolumes.Contains(a.ResidualUnits))
                {
                    if(a.FinanciallyFeasible.HasValue)financial=a.FinanciallyFeasible.Value?"FEASIBLE":"INFEASIBLE";
                    if(calendar&&(!execution!.OpenNow||a.ExecutionFeasible==false))executable="INFEASIBLE";
                    else if(calendar&&a.ExecutionFeasible==true)executable="FEASIBLE";
                    if(a.ResidualUnits==0m&&a.ResidualRisk is null)
                        protection="NO_RESIDUAL_AFTER_SUPPORTED_CLOSE";
                    else if(a.ResidualUnits>0m&&a.ResidualRisk is { } residual&&
                        residual.Identity==held.Identity&&residual.Symbol==held.Symbol&&!residual.Pending&&
                        residual.Units==a.ResidualUnits&&a.ResidualRiskFromCurrentLiquidation)
                    {
                        var risk=Underwrite(p,residual,execution,commitmentUntil,held.Identity);
                        protection=risk.Eligible?"ADMISSIBLE":
                            risk.Reason=="STRICT_COMMON_DRAWDOWN_BUDGET_EXCEEDED"?"INADMISSIBLE":"UNKNOWN";
                    }
                    // A conservative whole-trajectory bound is a risk-policy veto, not a realized breach.
                    if(a.CommonTrajectoryRiskAdmissible==false)protection="INADMISSIBLE";
                    // Unknown support is not exclusion. A proven constraint can exclude
                    // this action without pretending to know its economic outcome.
                    if(financial=="INFEASIBLE"||executable=="INFEASIBLE"||protection=="INADMISSIBLE")
                    {
                        excluded.Add(a.ResidualUnits);
                        economic="EXCLUDED_BY_SUPPORTED_CONSTRAINT";
                    }
                    else if(financial=="FEASIBLE"&&executable=="FEASIBLE"&&
                        (protection=="ADMISSIBLE"||protection=="NO_RESIDUAL_AFTER_SUPPORTED_CLOSE")&&
                        !string.IsNullOrWhiteSpace(a.ComparisonKey)&&a.IndividualCounterfactualSupported&&
                        !a.HistoricalPolicyContinuationOnly&&a.LatestMatureEvidenceAt>0&&a.LatestMatureEvidenceAt<p.At&&
                        a.RemainingExpectedNet is decimal net&&a.CompetingCapitalValue is decimal competing&&
                        a.FutureCost is >=0m&&a.FutureFundingDebit.HasValue&&competing>=0m)
                    {
                        // RemainingExpectedNet already includes future costs and funding.
                        value=net-competing;
                        valid.Add((a,value.Value));
                        economic="SUPPORTED_CONDITIONAL_VALUE";
                    }
                }
            }
            assessments.Add(new(a.ResidualUnits,a.Action,contract,financial,executable,protection,economic,value));
        }
        // A proven HOLD veto survives loss of economic comparison support.
        bool holdVeto=assessments.Any(x=>x.ResidualUnits==held.Units&&x.Action=="HOLD"&&x.ProtectionStatus=="INADMISSIBLE");
        supported &= !holdVeto;
        var closeAssessment=assessments.SingleOrDefault(x=>x.ResidualUnits==0m&&x.ContractStatus=="FEASIBLE"&& !duplicateVolumes.Contains(0m));
        bool? closeFeasible=closeAssessment is null?null:
            closeAssessment.ExecutionStatus=="INFEASIBLE"||closeAssessment.FinancialStatus=="INFEASIBLE"?false:
            closeAssessment.ExecutionStatus=="FEASIBLE"&&closeAssessment.FinancialStatus=="FEASIBLE"?true:null;
        bool compatible=valid.Select(x=>x.A.ComparisonKey).Distinct(StringComparer.Ordinal).Count()<=1;
        if(!compatible)valid.Clear();
        bool complete=compatible&&domain.HasValue&&valid.Count+excluded.Count==domain.Value;
        NativeExposureManagement Describe(NativeExposureManagement result,bool superior=false)=>result with {
            ProtectiveActionRequired=!supported,ProtectiveCloseExecutionFeasible=!supported&&holdVeto?closeFeasible:null,ComparableSubsetSuperiority=superior,
            ContractVolumeDomainComplete=complete,ContractVolumeAlternatives=domain,
            SupportedAlternatives=valid.Count,ProvenExcludedAlternatives=excluded.Count,Assessments=assessments.ToArray()};
        if(valid.Count>0)
        {
            var ordered=valid.OrderByDescending(x=>x.Value).ThenBy(x=>x.A.ResidualUnits).ToArray();
            var best=ordered[0];
            bool superior=ordered.Length>1&&best.Value>ordered[1].Value;
            // Do not allow an unproven retention decision to displace protection.
            if(!supported&&best.A.Action=="HOLD")
                return Describe(new("CLOSE",0m,"UNSUPPORTED_RETENTION_OR_COMMON_LOSS_BUDGET",null,false));
            return Describe(new(best.A.Action,best.A.ResidualUnits,
                complete&&superior?"MATURE_COMPLETE_CONTRACT_VOLUME_COMPARISON":
                valid.Count==1?"SINGLE_SUPPORTED_REMAINING_ACTION":"MATURE_SUPPORTED_SUBSET_REMAINING_ACTION",
                best.Value,complete&&superior),superior);
        }
        if(!supported)return Describe(new("CLOSE",0m,"UNSUPPORTED_RETENTION_OR_COMMON_LOSS_BUDGET",null,false));
        return Describe(new("HOLD",held.Units,"REMAINING_ECONOMIC_COMPARISON_UNSUPPORTED",null,false));
    }
}
