using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Alternative feasibility and residual loss must come from the same
// portfolio clock. An execution recipe must include its transition downside
// until the close/reduction is filled; nothing is released on a request.
public sealed record NativeTransitionRiskEvidence(string PositionIdentity,string Symbol,decimal OriginalUnits,
    long KnownAt,long Through,decimal? AllInAdditionalLossEur,bool InterruptionIncluded,string EvidenceIdentity);

public sealed record NativeRemainingActionProposal(decimal ResidualUnits,
    NativeRemainingActionPath[] Paths,NativeExposureLoss? ResidualRisk,
    bool? FinanciallyFeasible,bool? ExecutionFeasible,string EvidenceIdentity,long KnownAt,
    bool ResidualRiskFromCurrentLiquidation,bool TransitionRiskIncluded)
{
    public NativeTransitionRiskEvidence? Transition {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeRemainingCommonTrajectory[]? CommonTrajectories {get;init;}
    // Strict producer refusal carries independently verified vetoes only.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StrictEconomicComparisonRefused {get;init;}
}
public sealed record NativeRemainingAuthorityDecision(NativeExposureManagement Decision,
    NativeRemainingValueDistribution[] Distributions,string MonetaryStatus,
    bool MatchedScenarioSupport,bool BrokerActionTransmitted=false)
{
    public NativeRemainingMonetaryAuditReceipt[] MonetaryAudits {get;init;}=Array.Empty<NativeRemainingMonetaryAuditReceipt>();
    public bool DependenceGuardApplied {get;init;}
    public NativePairedAdvantageSensitivity[] PairedComparisons {get;init;}=Array.Empty<NativePairedAdvantageSensitivity>();
}

public static class NativeRemainingActionAuthority
{
    public static NativeRemainingAuthorityDecision Decide(NativeFundedLedger ledger,
        NativePortfolioLossBudget budget,NativeExposureLoss held,NativeExecutabilityEvidence? execution,
        long commitmentUntil,decimal minimumUnits,decimal unitStep,NativeRemainingActionProposal[] proposals,
        bool allHeldLossesUseCurrentLiquidation,bool requireDependenceSupport=false)
    {
        var fallbackEvidence=new List<NativeResidualExposureAlternative>();
        NativeRemainingAuthorityDecision Fallback(string status)=>new(
            NativeExecutionExposureControl.Manage(budget,held,execution,commitmentUntil,minimumUnits,unitStep,
                fallbackEvidence.Select(a=>a with{IndividualCounterfactualSupported=false,RemainingExpectedNet=null,
                    CompetingCapitalValue=null,FutureCost=null,FutureFundingDebit=null}).ToArray()),
            Array.Empty<NativeRemainingValueDistribution>(),status,false);
        var state=ledger.RemainingMoneyState(held.Identity,budget.At,minimumUnits,unitStep);
        if(state is null||state.Position.Symbol!=held.Symbol||state.Position.Units!=held.Units||
            !budget.LiquidationSupported||budget.LiquidationEquity is not decimal reference||
            ledger.Summary(budget.At).LiquidationEquityEur!=reference||!ledger.MatchesRiskPeak(budget))
            return Fallback("LEDGER_LIQUIDATION_REFERENCE_UNSUPPORTED");
        if(!ledger.MatchesExposureRoster(budget))
            return new(new NativeExposureManagement("CLOSE",0m,"LEDGER_HELD_PENDING_ROSTER_MISMATCH",null,false)
                {ProtectiveActionRequired=true},Array.Empty<NativeRemainingValueDistribution>(),
                "LEDGER_HELD_PENDING_ROSTER_MISMATCH",false);
        // Validate each independently bound risk witness before economic roster matching.
        // Missing siblings or insufficient statistical support cannot erase a known veto.
        foreach(var p in proposals.Where(p=>p.CommonTrajectories is not null&&p.KnownAt>0&&p.KnownAt<=budget.At&&
            !string.IsNullOrWhiteSpace(p.EvidenceIdentity)&&proposals.Count(q=>q.ResidualUnits==p.ResidualUnits)==1))
        {
            bool veto=p.Paths.Any(path=>path.ResidualUnits==p.ResidualUnits&&
                p.Paths.Count(q=>q.PathIdentity==path.PathIdentity)==1&&
                p.CommonTrajectories!.Count(t=>t.PathIdentity==path.PathIdentity)==1&&
                p.CommonTrajectories!.Single(t=>t.PathIdentity==path.PathIdentity) is var t&&t.KnownAt<=path.AvailableAt&&
                NativeRemainingTrajectoryAuthority.Evaluate(state,budget,path,t) is {RiskPolicyAdmissible:false});
            if(!veto)continue;
            string action=p.ResidualUnits==0m?"CLOSE":p.ResidualUnits==held.Units?"HOLD":"REDUCE";
            fallbackEvidence.Add(new(action,p.ResidualUnits,p.ResidualRisk,null,null,null,null,0L){
                PositionIdentity=held.Identity,OriginalUnits=held.Units,ClosedUnits=held.Units-p.ResidualUnits,
                DecisionAt=budget.At,ReferenceLiquidationEquity=reference,FeasibilityEvidenceIdentity=p.EvidenceIdentity,
                FeasibilityKnownAt=p.KnownAt,CommonTrajectoryRiskAdmissible=false});
        }
        if(proposals.Any(p=>p.StrictEconomicComparisonRefused))return Fallback("STRICT_COMMON_TRAJECTORY_PRODUCER_REFUSED");
        if(!allHeldLossesUseCurrentLiquidation)return Fallback("PORTFOLIO_RESIDUAL_RISK_BASIS_UNSUPPORTED");
        if(proposals.Select(p=>p.ResidualUnits).Distinct().Count()!=proposals.Length)
            return Fallback("DUPLICATE_CONTRACT_ALTERNATIVE");
        var evaluated=new List<(NativeRemainingActionProposal Proposal,NativeRemainingValueDistribution Value)>();
        foreach(var proposal in proposals)
        {
            if(proposal.KnownAt<=0||proposal.KnownAt>budget.At||string.IsNullOrWhiteSpace(proposal.EvidenceIdentity))
                continue;
            var value=NativeRemainingActionEconomics.Evaluate(state,proposal.Paths);
            if(value is not null&&value.ResidualUnits==proposal.ResidualUnits)
                evaluated.Add((proposal,value));
        }
        // Match scenario identities and weights across alternatives; different
        // origin support is not evidence that one action is economically worse.
        var supported=evaluated.ToArray();
        bool matched=supported.Length>=2&&supported.Select(x=>x.Value.ComparisonKey).Distinct(StringComparer.Ordinal).Count()==1;
        if(matched)
        {
            var first=supported[0].Proposal.Paths.OrderBy(x=>x.PathIdentity,StringComparer.Ordinal)
                .Select(x=>(x.PathIdentity,x.SourceOrigin,x.EvidenceIdentity,x.Weight)).ToArray();
            matched=supported.All(x=>x.Proposal.Paths.OrderBy(y=>y.PathIdentity,StringComparer.Ordinal)
                .Select(y=>(y.PathIdentity,y.SourceOrigin,y.EvidenceIdentity,y.Weight)).SequenceEqual(first));
        }
        bool strict=proposals.Any(p=>p.CommonTrajectories is not null);
        var trajectoryAdmissibility=new Dictionary<decimal,bool>();
        if(strict)
        {
            if(!matched||supported.Length!=proposals.Length||proposals.Any(p=>p.CommonTrajectories is null||
                p.CommonTrajectories.Length!=p.Paths.Length||
                !p.CommonTrajectories.Select(t=>t.PathIdentity).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(p.Paths.Select(t=>t.PathIdentity).OrderBy(x=>x,StringComparer.Ordinal))))
                return Fallback("COMMON_TRAJECTORY_SUPPORT_INCOMPLETE");
            foreach(var p in proposals)
            {
                bool admissible=true;
                foreach(var path in p.Paths)
                {
                    var t=p.CommonTrajectories!.SingleOrDefault(x=>x.PathIdentity==path.PathIdentity);
                    if(t is null||t.KnownAt>path.AvailableAt)return Fallback("COMMON_TRAJECTORY_IDENTITY_OR_MATURITY");
                    var assessment=NativeRemainingTrajectoryAuthority.Evaluate(state,budget,path,t);
                    if(assessment is null)return Fallback("COMMON_TRAJECTORY_MONETARY_OR_INTERVAL_UNSUPPORTED");
                    decimal referenceOther=proposals.Max(x=>x.CommonTrajectories!.Single(y=>y.PathIdentity==path.PathIdentity).OtherPortfolioNet);
                    if(path.CompetingCapitalValue!=referenceOther-t.OtherPortfolioNet||
                        proposals.Any(x=>x.CommonTrajectories!.Single(y=>y.PathIdentity==path.PathIdentity).Through!=t.Through))
                        return Fallback("COMMON_TRAJECTORY_COMPARISON_UNRECONCILED");
                    admissible&=assessment.RiskPolicyAdmissible;
                }
                trajectoryAdmissibility.Add(p.ResidualUnits,admissible);
            }
        }
        var audits=supported.Select(x=>NativeRemainingMonetaryAudit.ProjectValidated(state,x.Proposal.Paths,x.Value)).ToArray();
        var alternatives=new List<NativeResidualExposureAlternative>();
        foreach(var p in proposals)
        {
            var item=supported.FirstOrDefault(x=>x.Proposal==p).Value;
            // Do not infer exclusion from absent path evidence. In particular
            // a CLOSE request still needs its execution/transition evidence.
            // A boolean alone is not a monetary price of the interval before
            // fill. Keep the entire original exposure in the common book
            // until confirmation; underwrite the transition at its own clock.
            var t=p.Transition;
            bool transition=false;
            if(p.TransitionRiskIncluded&&t is not null&&t.PositionIdentity==held.Identity&&
                t.Symbol==held.Symbol&&t.OriginalUnits==held.Units&&t.KnownAt>0&&t.KnownAt<=budget.At&&
                t.Through>budget.At&&!string.IsNullOrWhiteSpace(t.EvidenceIdentity)&&t.AllInAdditionalLossEur is >=0m&&
                (p.ResidualUnits==held.Units||p.Paths.All(x=>x.CloseProjection is { } q&&q.At<=t.Through)))
            {
                bool crosses=execution?.LastPlannedRequestAt is not long safe||t.Through>=safe;
                var transitionLoss=new NativeExposureLoss(held.Identity,held.Symbol,false,held.Units,
                    t.AllInAdditionalLossEur,t.AllInAdditionalLossEur,
                    crosses&&!t.InterruptionIncluded?null:0m,0m,crosses,t.KnownAt);
                transition=NativeExecutionExposureControl.Underwrite(budget,transitionLoss,execution,t.Through,held.Identity).Eligible&&
                    (p.ResidualUnits!=0m||item is null||t.AllInAdditionalLossEur.Value>=item.WorstProjectedIncrementalLoss);
            }
            var risk=p.ResidualRisk;
            bool riskSupported=p.ResidualUnits==0m?risk is null:
                risk is not null&&p.ResidualRiskFromCurrentLiquidation&&risk.Total.HasValue&&
                (item is null||risk.Total.Value>=item.WorstProjectedIncrementalLoss);
            bool evaluatedMoney=matched&&item is not null&&transition&&riskSupported;
            string action=p.ResidualUnits==0m?"CLOSE":p.ResidualUnits==held.Units?"HOLD":"REDUCE";
            alternatives.Add(new(action,p.ResidualUnits,risk,
                evaluatedMoney?item!.ExpectedIncrementalNet:null,
                evaluatedMoney?item!.ExpectedCompetingCapitalValue:null,
                evaluatedMoney?item!.ExpectedExitCommissions+item.ExpectedAdditionalDebit:null,
                evaluatedMoney?-item!.ExpectedFutureSignedFunding:null,item?.LatestAvailableAt??0L)
            {
                PositionIdentity=held.Identity,OriginalUnits=held.Units,ClosedUnits=held.Units-p.ResidualUnits,
                DecisionAt=budget.At,ReferenceLiquidationEquity=reference,
                ComparisonKey=item?.ComparisonKey??"",FeasibilityEvidenceIdentity=p.EvidenceIdentity,
                FeasibilityKnownAt=p.KnownAt,FinanciallyFeasible=p.FinanciallyFeasible,
                ExecutionFeasible=transition?p.ExecutionFeasible:null,ResidualRiskFromCurrentLiquidation=riskSupported,
                IndividualCounterfactualSupported=evaluatedMoney,
                CommonTrajectoryRiskAdmissible=strict?trajectoryAdmissibility[p.ResidualUnits]:null
            });
        }
        fallbackEvidence=alternatives;
        var result=NativeExecutionExposureControl.Manage(budget,held,execution,commitmentUntil,minimumUnits,unitStep,alternatives.ToArray());

        if(requireDependenceSupport&&matched)
        {
            var valid=result.Assessments.Where(x=>x.EconomicStatus=="SUPPORTED_CONDITIONAL_VALUE").Select(x=>x.ResidualUnits).ToHashSet();
            var winner=supported.FirstOrDefault(x=>x.Proposal.ResidualUnits==result.ResidualUnits);
            var comparisons=new List<NativePairedAdvantageSensitivity>();
            if(winner.Value is not null&&valid.Contains(winner.Proposal.ResidualUnits))
            {
                var money=winner.Value.Distribution.ToDictionary(x=>x.PathIdentity,StringComparer.Ordinal);
                var paths=winner.Proposal.Paths.ToDictionary(x=>x.PathIdentity,StringComparer.Ordinal);
                foreach(var other in supported.Where(x=>x.Proposal.ResidualUnits!=winner.Proposal.ResidualUnits&&valid.Contains(x.Proposal.ResidualUnits)))
                {
                    var others=other.Proposal.Paths.ToDictionary(x=>x.PathIdentity,StringComparer.Ordinal);
                    comparisons.Add(NativeDependenceSensitivity.PairedAdvantage(other.Value.Distribution.Select(x=>{
                        var w=money[x.PathIdentity];var p=paths[x.PathIdentity];
                        return new NativeDependenceObservation(p.SourceOrigin,Math.Max(p.AvailableAt,others[x.PathIdentity].AvailableAt),p.Weight,
                            w.IncrementalNet-w.CompetingCapitalValue-x.IncrementalNet+x.CompetingCapitalValue,held.Symbol);
                    }),budget.At));
                }
            }
            // Never replace a protective action with statistical retention.
            // Missing alternatives are not proven exclusions. Preserve the
            // original protection policy if the conditional comparison fails.
            bool qualified=result.ContractVolumeDomainComplete&&result.ComparableSubsetSuperiority&&comparisons.Count>0&&
                comparisons.Count==valid.Count-1&&comparisons.All(x=>x.Eligible);
            if(!qualified)
            {
                var fallback=Fallback("DEPENDENCE_ADJUSTED_COMPARISON_UNSUPPORTED");
                return fallback with {Distributions=supported.Select(x=>x.Value).ToArray(),
                    MatchedScenarioSupport=true,DependenceGuardApplied=true,PairedComparisons=comparisons.ToArray(),MonetaryAudits=audits};
            }
            return new(result,supported.Select(x=>x.Value).ToArray(),"MATCHED_DEPENDENCE_GUARDED_CONDITIONAL_MONEY",true)
                {DependenceGuardApplied=true,PairedComparisons=comparisons.ToArray(),MonetaryAudits=audits};
        }
        return new(result,supported.Select(x=>x.Value).ToArray(),
            matched?"MATCHED_CONDITIONAL_MONEY":"REMAINING_COMPARISON_UNSUPPORTED",matched){MonetaryAudits=audits};
    }
}
