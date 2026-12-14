using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// Conditional historical branches, not real broker fills. Each branch must
// have the same continuous common book, window and independently matured
// source. OtherPortfolioNet excludes the managed fragment to avoid counting
// its settlement twice. Null is not a zero opportunity price.
public sealed record NativeRemainingJointBranch(NativeRemainingActionPath Path,
    string CommonInitialBookIdentity,string BranchReceiptIdentity,long PortfolioFrom,
    long PortfolioThrough,long PortfolioKnownAt,decimal? OtherPortfolioNet,
    bool CompleteMonetaryReconciliation,bool CausalCommonPortfolio,bool NoCapitalReset)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeRemainingCommonTrajectory? CommonTrajectory {get;init;}
}
public sealed record NativeRemainingJointScenario(string Identity,NativeRemainingJointBranch[] Branches);
public sealed record NativeRemainingJointTemplate(decimal ResidualUnits,NativeExposureLoss? ResidualRisk,
    bool? FinanciallyFeasible,bool? ExecutionFeasible,string EvidenceIdentity,long KnownAt,
    NativeTransitionRiskEvidence? Transition);
public sealed record NativeRemainingJointBatch(string SourceIdentity,NativeRemainingMoneyState State,
    NativePortfolioLossBudget Budget,string ComparisonKey,NativeRemainingJointScenario[] Scenarios,
    NativeRemainingJointTemplate[] Templates)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequireCommonTrajectoryAuthority {get;init;}
}
public sealed record NativeRemainingJointEvidenceFile(string Study,string SourceSha256,
    NativeRemainingJointBatch[] Batches);

public static class NativeRemainingJointEvidence
{
    // Match to the actual held state and complete common-book roster. Do not
    // reuse a shadow outcome after a prior action changed the cash/position path.
    static bool SameBudget(NativePortfolioLossBudget a,NativePortfolioLossBudget b)=>
        a.At==b.At&&a.LiquidationEquity==b.LiquidationEquity&&a.PeakEquity==b.PeakEquity&&
        a.LiquidationSupported==b.LiquidationSupported&&a.PeakSupported==b.PeakSupported&&
        a.RequiresContinuousPeakUpper==b.RequiresContinuousPeakUpper&&
        a.HeldAndPending.OrderBy(x=>x.Identity,StringComparer.Ordinal).SequenceEqual(
            b.HeldAndPending.OrderBy(x=>x.Identity,StringComparer.Ordinal));

    // Economic qualification is conjunctive over the matched population.
    // A risk veto is existential over independently bound, mature branches.
    // Never invent a competing opportunity price to carry a protective witness.
    static NativeRemainingActionProposal[] StrictRefusal(NativeRemainingMoneyState state,
        NativePortfolioLossBudget budget,NativeRemainingJointBatch batch)
    {
        NativeRemainingActionProposal Refused(decimal units,NativeRemainingActionPath[] paths,
            NativeRemainingCommonTrajectory[] trajectories,string identity)=>new(units,paths,null,null,null,
                identity,state.DecisionAt,false,false){CommonTrajectories=trajectories,StrictEconomicComparisonRefused=true};
        NativeRemainingActionProposal[] Unknown()=>new[]{Refused(state.Position.Units,Array.Empty<NativeRemainingActionPath>(),
            Array.Empty<NativeRemainingCommonTrajectory>(),"STRICT_COMMON_TRAJECTORY_REFUSED")};
        if(batch.State!=state||!SameBudget(batch.Budget,budget)||state.DecisionAt!=budget.At||
            !budget.LiquidationSupported||budget.LiquidationEquity is null||
            string.IsNullOrWhiteSpace(batch.SourceIdentity)||string.IsNullOrWhiteSpace(batch.ComparisonKey))return Unknown();
        var receipts=batch.Scenarios.SelectMany(s=>s.Branches).GroupBy(x=>x.BranchReceiptIdentity,StringComparer.Ordinal)
            .ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
        var vetoes=new List<(NativeRemainingActionPath Path,NativeRemainingCommonTrajectory Trajectory)>();
        foreach(var sc in batch.Scenarios.GroupBy(x=>x.Identity,StringComparer.Ordinal).Where(g=>g.Count()==1).Select(g=>g.Single()))
        foreach(var leg in sc.Branches.GroupBy(x=>x.Path.ResidualUnits).Where(g=>g.Count()==1).Select(g=>g.Single()))
        {
            var p=leg.Path;var tr=leg.CommonTrajectory;
            if(tr is null||string.IsNullOrWhiteSpace(sc.Identity)||p.PathIdentity!=sc.Identity||
                p.PositionIdentity!=state.Position.Id||p.ComparisonKey!=batch.ComparisonKey||
                string.IsNullOrWhiteSpace(leg.CommonInitialBookIdentity)||string.IsNullOrWhiteSpace(leg.BranchReceiptIdentity)||
                receipts[leg.BranchReceiptIdentity]!=1||tr.BranchReceiptIdentity!=leg.BranchReceiptIdentity||
                p.SourceOrigin<=0||p.SourceOrigin>leg.PortfolioFrom||leg.PortfolioFrom>=leg.PortfolioThrough||
                leg.PortfolioKnownAt<leg.PortfolioThrough||tr.KnownAt<leg.PortfolioKnownAt||
                tr.KnownAt>=state.DecisionAt||tr.Through-state.DecisionAt!=leg.PortfolioThrough-leg.PortfolioFrom||
                p.AvailableAt<=p.SourceOrigin||p.AvailableAt>=state.DecisionAt||p.CompetingCapitalValue.HasValue||
                !leg.CompleteMonetaryReconciliation||!leg.CausalCommonPortfolio||!leg.NoCapitalReset||
                leg.OtherPortfolioNet is null||tr.OtherPortfolioNet!=leg.OtherPortfolioNet)continue;
            if(NativeRemainingTrajectoryAuthority.Evaluate(state,budget,p,tr) is not {RiskPolicyAdmissible:false})continue;
            var bound=p with{AvailableAt=Math.Max(p.AvailableAt,tr.KnownAt),
                EvidenceIdentity=NativeActionTargets.Hash(new{batch.SourceIdentity,sc.Identity,
                    leg.CommonInitialBookIdentity,leg.PortfolioFrom,leg.PortfolioThrough,
                    leg.BranchReceiptIdentity,p.EvidenceIdentity,Trajectory=tr})};
            vetoes.Add((bound,tr));
        }
        if(vetoes.Count==0)return Unknown();
        return vetoes.GroupBy(v=>v.Path.ResidualUnits).OrderBy(g=>g.Key)
            .Select(g=>Refused(g.Key,g.Select(v=>v.Path).ToArray(),g.Select(v=>v.Trajectory).ToArray(),
                NativeActionTargets.Hash(new{batch.SourceIdentity,Status="STRICT_REFUSED_WITH_VETO",Residual=g.Key}))).ToArray();
    }

    public static NativeRemainingActionProposal[] Build(NativeRemainingMoneyState state,
        NativePortfolioLossBudget budget,NativeRemainingJointBatch batch,
        int minimumOrigins=24,int minimumDays=5)
    {
        bool strict=batch.RequireCommonTrajectoryAuthority||batch.Scenarios.Any(s=>s.Branches.Any(b=>b.CommonTrajectory is not null));
        NativeRemainingActionProposal[] No()=>strict?StrictRefusal(state,budget,batch):Array.Empty<NativeRemainingActionProposal>();
        if(minimumOrigins<2||minimumDays<1)throw new ArgumentException("JOINT_REMAINING_SUPPORT_POLICY");
        if(batch.State!=state||!SameBudget(batch.Budget,budget)||
            state.DecisionAt!=budget.At||!budget.LiquidationSupported||budget.LiquidationEquity is null||
            string.IsNullOrWhiteSpace(batch.SourceIdentity)||string.IsNullOrWhiteSpace(batch.ComparisonKey)||
            batch.Scenarios.Length==0||batch.Templates.Length<2||
            batch.Templates.Select(x=>x.ResidualUnits).Distinct().Count()!=batch.Templates.Length||
            batch.Scenarios.Select(x=>x.Identity).Distinct(StringComparer.Ordinal).Count()!=batch.Scenarios.Length)
            return No();
        decimal units=state.Position.Units;
        if(state.MinimumUnits<=0m||state.UnitStep<=0m)return No();
        bool Grid(decimal n)=>n==0m||n>=state.MinimumUnits&&n/state.UnitStep==decimal.Truncate(n/state.UnitStep);
        var templates=batch.Templates.OrderBy(x=>x.ResidualUnits).ToArray();
        if(templates[0].ResidualUnits!=0m||templates[^1].ResidualUnits!=units||
            templates.Any(t=>t.ResidualUnits<0m||t.ResidualUnits>units||!Grid(t.ResidualUnits)||
                !Grid(units-t.ResidualUnits)||t.KnownAt!=state.DecisionAt||
                string.IsNullOrWhiteSpace(t.EvidenceIdentity)||!t.FinanciallyFeasible.HasValue||
                !t.ExecutionFeasible.HasValue||t.Transition is null))return No();
        var paths=templates.ToDictionary(t=>t.ResidualUnits,_=>new List<NativeRemainingActionPath>());
        var trajectories=templates.ToDictionary(t=>t.ResidualUnits,_=>new List<NativeRemainingCommonTrajectory>());
        var physical=new HashSet<(long Origin,string Book,long From,long Through)>();
        var receipts=new HashSet<string>(StringComparer.Ordinal);
        foreach(var scenario in batch.Scenarios.OrderBy(x=>x.Identity,StringComparer.Ordinal))
        {
            if(string.IsNullOrWhiteSpace(scenario.Identity)||scenario.Branches.Length!=templates.Length)return No();
            var legs=scenario.Branches.OrderBy(x=>x.Path.ResidualUnits).ToArray();
            if(!legs.Select(x=>x.Path.ResidualUnits).SequenceEqual(templates.Select(t=>t.ResidualUnits)))return No();
            var first=legs[0];var common=first.Path;
            if(string.IsNullOrWhiteSpace(first.CommonInitialBookIdentity)||common.SourceOrigin<=0||
                common.SourceOrigin>first.PortfolioFrom||first.PortfolioFrom>=first.PortfolioThrough||
                common.PathIdentity!=scenario.Identity||common.Weight<=0m||
                !physical.Add((common.SourceOrigin,first.CommonInitialBookIdentity,first.PortfolioFrom,first.PortfolioThrough)))return No();
            foreach(var leg in legs)
            {
                var p=leg.Path;
                if(!receipts.Add(leg.BranchReceiptIdentity)||p.PathIdentity!=scenario.Identity||p.PositionIdentity!=state.Position.Id||
                    p.ComparisonKey!=batch.ComparisonKey||p.SourceOrigin!=common.SourceOrigin||
                    p.Weight!=common.Weight||string.IsNullOrWhiteSpace(p.EvidenceIdentity)||
                    p.AvailableAt<=p.SourceOrigin||p.AvailableAt>=state.DecisionAt||
                    p.ClosedUnits+p.ResidualUnits!=units||!p.IndividualActionSupported||
                    !p.ConditionalProjectionOnly||p.HistoricalPolicyContinuationOnly||
                    p.FutureSignedFunding is null||p.AdditionalUnembeddedDebit is not >=0m||
                    p.CompetingCapitalValue.HasValue||
                    leg.CommonInitialBookIdentity!=first.CommonInitialBookIdentity||
                    leg.PortfolioFrom!=first.PortfolioFrom||leg.PortfolioThrough!=first.PortfolioThrough||
                    leg.PortfolioKnownAt<leg.PortfolioThrough||leg.PortfolioKnownAt>=state.DecisionAt||
                    string.IsNullOrWhiteSpace(leg.BranchReceiptIdentity)||leg.OtherPortfolioNet is null||
                    !leg.CompleteMonetaryReconciliation||!leg.CausalCommonPortfolio||!leg.NoCapitalReset||
                    p.ClosedUnits>0m&&(p.CloseProjection is null||p.CloseProjection.At<=state.DecisionAt)||
                    p.ResidualUnits>0m&&(p.ResidualExitProjection is null||p.ResidualExitProjection.At<=state.DecisionAt))
                    return No();
            }
            if(strict)
            {
                foreach(var leg in legs)
                {
                    var tr=leg.CommonTrajectory;
                    if(tr is null||tr.BranchReceiptIdentity!=leg.BranchReceiptIdentity||
                        tr.OtherPortfolioNet!=leg.OtherPortfolioNet||tr.KnownAt<leg.PortfolioKnownAt||
                        tr.Through-state.DecisionAt!=leg.PortfolioThrough-leg.PortfolioFrom||
                        NativeRemainingTrajectoryAuthority.Evaluate(state,budget,leg.Path,tr) is null)return No();
                    trajectories[leg.Path.ResidualUnits].Add(tr);
                }
            }
            if(legs.Select(x=>x.BranchReceiptIdentity).Distinct(StringComparer.Ordinal).Count()!=legs.Length)return No();
            long mature=legs.Max(x=>Math.Max(Math.Max(x.Path.AvailableAt,x.PortfolioKnownAt),x.CommonTrajectory?.KnownAt??0L));
            // The best common competing book is the same reference for every
            // action. Its difference preserves relative *total* conditional
            // portfolio utility; never assume that CLOSE has zero cost.
            decimal reference=legs.Max(x=>x.OtherPortfolioNet!.Value);
            string identity=strict?NativeActionTargets.Hash(new{batch.SourceIdentity,scenario.Identity,
                first.CommonInitialBookIdentity,first.PortfolioFrom,first.PortfolioThrough,
                Receipts=legs.Select(x=>new{x.BranchReceiptIdentity,x.Path.EvidenceIdentity,x.CommonTrajectory}).ToArray()}):
                NativeActionTargets.Hash(new{batch.SourceIdentity,scenario.Identity,
                first.CommonInitialBookIdentity,first.PortfolioFrom,first.PortfolioThrough,
                Receipts=legs.Select(x=>new{x.BranchReceiptIdentity,x.Path.EvidenceIdentity}).ToArray()});
            foreach(var leg in legs)
                paths[leg.Path.ResidualUnits].Add(leg.Path with{AvailableAt=mature,EvidenceIdentity=identity,
                    CompetingCapitalValue=reference-leg.OtherPortfolioNet!.Value});
        }
        var support=paths[0m];
        if(support.Select(x=>x.SourceOrigin).Distinct().Count()<minimumOrigins||
            support.Select(x=>x.SourceOrigin/86400000L).Distinct().Count()<minimumDays)return No();
        // Equal physical-day and origin mass; scenario weights express only
        // relative importance within one origin. Maturity remains a strict gate.
        var weights=support.GroupBy(x=>x.SourceOrigin/86400000L).SelectMany(day=>
            day.GroupBy(x=>x.SourceOrigin).SelectMany(origin=>origin.Select(p=>
                (p.PathIdentity,Weight:p.Weight/origin.Sum(q=>q.Weight)/day.Select(q=>q.SourceOrigin).Distinct().Count()))))
            .ToDictionary(x=>x.PathIdentity,x=>x.Weight,StringComparer.Ordinal);
        var proposals=templates.Select(t=>new NativeRemainingActionProposal(t.ResidualUnits,
            paths[t.ResidualUnits].Select(p=>p with {Weight=weights[p.PathIdentity]}).ToArray(),t.ResidualRisk,t.FinanciallyFeasible,t.ExecutionFeasible,
            t.EvidenceIdentity,t.KnownAt,true,true){Transition=t.Transition,CommonTrajectories=strict?trajectories[t.ResidualUnits].ToArray():null}).ToArray();
        // Validate the actual native monetary calculation for every branch.
        return proposals.All(p=>NativeRemainingActionEconomics.Evaluate(state,p.Paths) is not null)?proposals:No();
    }
}

public sealed record NativeEconomicReductionIntent(string PositionId,string Symbol,int Side,decimal OriginalUnits,
    decimal ClosedUnits,decimal ResidualUnits,long RequestedAt,long ExpiresAt,string EvidenceHash)
{
    public bool RequiresCommonTrajectoryAuthority {get;init;}
}
public sealed record NativeEconomicReductionFill(NativeRemainingMoneyState ResidualState,
    NativeExposureLoss ResidualRisk,LedgerClosedFragment Fragment,LedgerSummary Summary);

public sealed record NativeEconomicCloseIntent(string PositionId,string Symbol,int Side,decimal Units,
    long RequestedAt,long ExpiresAt,string EvidenceHash)
{
    public bool RequiresCommonTrajectoryAuthority {get;init;}
}
public sealed record NativeEconomicCloseFill(LedgerClosedFragment Fragment,LedgerSummary Summary);

// Local, untransmitted economic intent only. Protective and provider-accepted
// closes do not use this economic veto. The ledger remains authoritative.
public static class NativeRemainingCloseExecution
{
    public const string Reason="MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE";
    static bool Authorized(NativeRemainingAuthorityDecision review)=>
        review.MatchedScenarioSupport&&review.Decision.Action=="CLOSE"&&review.Decision.ResidualUnits==0m&&
        !review.Decision.ProtectiveActionRequired&&review.Decision.ComparableSubsetSuperiority&&
        review.Decision.SupportedAlternatives>1&&review.Distributions.Any(x=>x.ResidualUnits==0m);

    public static NativeEconomicCloseIntent? Request(NativeFundedLedger ledger,
        NativePortfolioLossBudget budget,NativeExposureLoss held,NativeExecutabilityEvidence? execution,
        long commitmentUntil,decimal minimumUnits,decimal unitStep,NativeRemainingActionProposal[] proposals,
        bool currentRiskBasis,bool fundingKnown,string eventId,string evidenceHash,bool requireDependenceSupport=true)
    {
        if(!fundingKnown||!currentRiskBasis)return null;
        var state=ledger.RemainingMoneyState(held.Identity,budget.At,minimumUnits,unitStep);
        if(state is null)return null;
        var review=NativeRemainingActionAuthority.Decide(ledger,budget,held,execution,commitmentUntil,
            minimumUnits,unitStep,proposals,currentRiskBasis,requireDependenceSupport);
        if(!Authorized(review))return null;
        long at=budget.At;
        var intent=new NativeEconomicCloseIntent(held.Identity,held.Symbol,state.Position.Side,held.Units,
            at,checked(at+NativeSimulatedCloseLifecycle.ModelCloseResponseWindowMs),evidenceHash)
            {RequiresCommonTrajectoryAuthority=proposals.Any(p=>p.CommonTrajectories is not null)};
        var request=new LedgerEvent(eventId,at,"REQUEST_CLOSE",held.Identity,held.Symbol,intent.Side,
            held.Units,0m,0m,0m,0m,at,review.Distributions.Max(x=>x.LatestAvailableAt),1,Reason,evidenceHash,
            Array.Empty<LedgerQuote>()){RequiresCommonTrajectoryAuthority=intent.RequiresCommonTrajectoryAuthority};
        if(intent.RequiresCommonTrajectoryAuthority)ledger.ApplyTrajectoryAuthorized(request,review,proposals);
        else ledger.Apply(request);
        return intent;
    }

    public static NativeEconomicCloseFill? Fill(NativeFundedLedger ledger,NativeEconomicCloseIntent intent,
        NativePortfolioLossBudget budget,NativeExposureLoss held,NativeExecutabilityEvidence? execution,
        long commitmentUntil,decimal minimumUnits,decimal unitStep,NativeRemainingActionProposal[] proposals,
        bool currentRiskBasis,bool fundingKnown,string eventId,bool requireDependenceSupport=true)
    {
        long at=budget.At;
        if(!ledger.MatchesPendingTrajectoryAuthority(intent.PositionId,intent.RequiresCommonTrajectoryAuthority)||
            (intent.RequiresCommonTrajectoryAuthority&&proposals.Any(p=>p.CommonTrajectories is null)))return null;
        if(!fundingKnown||!currentRiskBasis||at<=intent.RequestedAt||at>intent.ExpiresAt||
            held.Identity!=intent.PositionId||held.Symbol!=intent.Symbol||held.Units!=intent.Units)return null;
        var state=ledger.RemainingMoneyState(held.Identity,at,minimumUnits,unitStep);
        if(state is null||state.Position.Side!=intent.Side||state.Position.Units!=intent.Units||
            state.CurrentMark.LiquidationSlippagePerSide is not decimal slip)return null;
        var review=NativeRemainingActionAuthority.Decide(ledger,budget,held,execution,commitmentUntil,
            minimumUnits,unitStep,proposals,currentRiskBasis,requireDependenceSupport);
        if(!Authorized(review))return null;
        var q=state.CurrentMark;
        if(NativeExecutableEconomics.ExecutableExitPriceOrUnknown(intent.Side>0?q.Bid:q.Ask,intent.Side,slip) is not decimal px)
            return null;
        var fact=new LedgerEvent(eventId,at,"CLOSE_FILL",held.Identity,held.Symbol,intent.Side,intent.Units,
            px,NativeFundedLedger.Fee(q,intent.Units,-intent.Side),0m,0m,at,
            review.Distributions.Max(x=>x.LatestAvailableAt),1,Reason,intent.EvidenceHash,new[]{q})
            {ObservedExitSlippagePerSide=slip,RequiresCommonTrajectoryAuthority=intent.RequiresCommonTrajectoryAuthority};
        var preview=NativeFundedLedger.Restore(ledger.Checkpoint());
        try{if(intent.RequiresCommonTrajectoryAuthority)preview.ApplyTrajectoryAuthorized(fact,review,proposals);else preview.Apply(fact);}
        catch(ArgumentException){return null;}
        catch(InvalidOperationException){return null;}
        var post=preview.RebaseRiskAfterSettlement(budget,budget.HeldAndPending.Where(x=>x.Identity!=held.Identity).ToArray());
        if(post is null)return null;
        preview.RetainSettledRiskPeak(post);
        if(intent.RequiresCommonTrajectoryAuthority)ledger.ApplyTrajectoryAuthorized(fact,review,proposals);
        else ledger.Apply(fact);
        var committed=ledger.RebaseRiskAfterSettlement(budget,post.HeldAndPending);
        if(ledger.Summary(at)!=preview.Summary(at)||committed is null||committed.PeakEquity!=post.PeakEquity||
            committed.Headroom!=post.Headroom||committed.RequiresContinuousPeakUpper!=post.RequiresContinuousPeakUpper)
            throw new InvalidOperationException("ECONOMIC_CLOSE_PREVIEW_COMMIT_DIVERGENCE");
        ledger.RetainSettledRiskPeak(committed);
        return new(ledger.ClosedFragments().Last(x=>x.PositionId==held.Identity),ledger.Summary(at));
    }

    public static bool Expire(NativeFundedLedger ledger,NativeEconomicCloseIntent intent,long at,string eventId)
    {
        if(at<=intent.ExpiresAt)return false;
        ledger.Apply(new LedgerEvent(eventId,at,"MODEL_CLOSE_INTENT_EXPIRED",intent.PositionId,intent.Symbol,intent.Side,
            intent.Units,0m,0m,0m,0m,at,at,0,"MODEL_UNTRANSMITTED_CLOSE_RESPONSE_WINDOW_EXPIRED",
            intent.EvidenceHash,Array.Empty<LedgerQuote>()));
        return true;
    }
}

// Actual MODEL_REPLAY lifecycle on the common ledger. No broker transmission.
// No request changes held units; an unsupported fill never mutates the book.
public static class NativeRemainingReductionExecution
{
    public const string Reason="MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_REDUCE";
    public const long ResponseWindowMs=NativeSimulatedCloseLifecycle.ModelCloseResponseWindowMs;
    static bool Authorized(NativeRemainingAuthorityDecision review,decimal residual)=>
        review.MatchedScenarioSupport&&review.Decision.Action=="REDUCE"&&
        review.Decision.ResidualUnits==residual&&review.Decision.ComparableSubsetSuperiority&&
        review.Decision.SupportedAlternatives>1&&review.Distributions.Any(x=>x.ResidualUnits==residual);

    public static NativeEconomicReductionIntent? Request(NativeFundedLedger ledger,
        NativePortfolioLossBudget budget,NativeExposureLoss held,NativeExecutabilityEvidence? execution,
        long commitmentUntil,decimal minimumUnits,decimal unitStep,NativeRemainingActionProposal[] proposals,
        bool currentRiskBasis,bool fundingKnown,string eventId,string evidenceHash,bool requireDependenceSupport=false)
    {
        if(!fundingKnown||!currentRiskBasis)return null;
        var state=ledger.RemainingMoneyState(held.Identity,budget.At,minimumUnits,unitStep);
        if(state is null)return null;
        var review=NativeRemainingActionAuthority.Decide(ledger,budget,held,execution,commitmentUntil,
            minimumUnits,unitStep,proposals,currentRiskBasis,requireDependenceSupport);
        decimal residual=review.Decision.ResidualUnits;
        if(residual<=0m||residual>=held.Units||!Authorized(review,residual))return null;
        decimal close=held.Units-residual;
        long at=budget.At;
        var intent=new NativeEconomicReductionIntent(held.Identity,held.Symbol,state.Position.Side,held.Units,
            close,residual,at,checked(at+ResponseWindowMs),evidenceHash)
            {RequiresCommonTrajectoryAuthority=proposals.Any(p=>p.CommonTrajectories is not null)};
        var request=new LedgerEvent(eventId,at,"REQUEST_CLOSE",held.Identity,held.Symbol,intent.Side,
            close,0m,0m,0m,0m,at,review.Distributions.Max(x=>x.LatestAvailableAt),1,Reason,evidenceHash,
            Array.Empty<LedgerQuote>()){RequiresCommonTrajectoryAuthority=intent.RequiresCommonTrajectoryAuthority};
        if(intent.RequiresCommonTrajectoryAuthority)ledger.ApplyTrajectoryAuthorized(request,review,proposals);
        else ledger.Apply(request);
        return intent;
    }

    public static NativeEconomicReductionFill? Fill(NativeFundedLedger ledger,NativeEconomicReductionIntent intent,
        NativePortfolioLossBudget budget,NativeExposureLoss held,NativeExecutabilityEvidence? execution,
        long commitmentUntil,decimal minimumUnits,decimal unitStep,NativeRemainingActionProposal[] proposals,
        bool currentRiskBasis,bool fundingKnown,decimal? pendingOpenMargin,string eventId,
        Func<NativeRemainingMoneyState,decimal?>? residualPriceCostFloor=null,bool requireDependenceSupport=false)
    {
        long at=budget.At;
        if(!ledger.MatchesPendingTrajectoryAuthority(intent.PositionId,intent.RequiresCommonTrajectoryAuthority)||
            (intent.RequiresCommonTrajectoryAuthority&&proposals.Any(p=>p.CommonTrajectories is null)))return null;
        if(!fundingKnown||!currentRiskBasis||pendingOpenMargin is not >=0m||
            at<=intent.RequestedAt||at>intent.ExpiresAt||held.Identity!=intent.PositionId||
            held.Symbol!=intent.Symbol||held.Units!=intent.OriginalUnits||
            intent.ClosedUnits+intent.ResidualUnits!=intent.OriginalUnits)return null;
        var state=ledger.RemainingMoneyState(held.Identity,at,minimumUnits,unitStep);
        if(state is null||state.Position.Side!=intent.Side||state.Position.Units!=intent.OriginalUnits||
            state.CurrentMark.LiquidationSlippagePerSide is not decimal slip)return null;
        var review=NativeRemainingActionAuthority.Decide(ledger,budget,held,execution,commitmentUntil,
            minimumUnits,unitStep,proposals,currentRiskBasis,requireDependenceSupport);
        if(!Authorized(review,intent.ResidualUnits))return null;
        var selected=proposals.SingleOrDefault(p=>p.ResidualUnits==intent.ResidualUnits);
        var residual=selected?.ResidualRisk;
        if(residual is null||residual.Identity!=held.Identity||residual.Symbol!=held.Symbol||residual.Pending||
            residual.Units!=intent.ResidualUnits||residual.KnownAt!=at||residual.Total is null)return null;
        var q=state.CurrentMark;
        if(NativeExecutableEconomics.ExecutableExitPriceOrUnknown(intent.Side>0?q.Bid:q.Ask,intent.Side,slip) is not decimal px)
            return null;
        var fact=new LedgerEvent(eventId,at,"CLOSE_FILL",held.Identity,held.Symbol,intent.Side,
            intent.ClosedUnits,px,NativeFundedLedger.Fee(q,intent.ClosedUnits,-intent.Side),0m,0m,
            at,review.Distributions.Max(x=>x.LatestAvailableAt),1,Reason,intent.EvidenceHash,new[]{q})
            {ObservedExitSlippagePerSide=slip,RequiresCommonTrajectoryAuthority=intent.RequiresCommonTrajectoryAuthority};
        // Preview the precise same attributable settlement, including the two
        // fee floors and actual new liquidation reference, before committing.
        // Cloning is only used for an authorized reduction, never every clock.
        var preview=NativeFundedLedger.Restore(ledger.Checkpoint());
        try{if(intent.RequiresCommonTrajectoryAuthority)preview.ApplyTrajectoryAuthorized(fact,review,proposals);else preview.Apply(fact);}
        catch(ArgumentException){return null;}
        catch(InvalidOperationException){return null;}
        var after=preview.Summary(at);
        if(after.LiquidationEquityEur is not decimal eq||after.FreeMarginEur is not decimal free||
            free<=pendingOpenMargin.Value||after.MaximumSampledDrawdown>=.30m)return null;
        var residualState=preview.RemainingMoneyState(held.Identity,at,minimumUnits,unitStep);
        if(residualState is null||residualState.Position.Units!=intent.ResidualUnits)return null;
        // The current residual price/cost floor must be priced on the actual
        // previewed residual, not the pre-reduction full volume.
        if(residualPriceCostFloor is not null)
        {
            if(residualPriceCostFloor(residualState) is not decimal floor||floor<0m||
                residual.StopAndCostLoss is not decimal priorFloor)return null;
            residual=residual with{StopAndCostLoss=Math.Max(priorFloor,floor)};
        }
        var post=preview.RebaseRiskAfterSettlement(budget,
            budget.HeldAndPending.Select(x=>x.Identity==held.Identity?residual:x).ToArray());
        if(post is null||
            !NativeExecutionExposureControl.Underwrite(post,residual,execution,commitmentUntil,held.Identity).Eligible)
            return null;
        preview.RetainSettledRiskPeak(post);
        if(intent.RequiresCommonTrajectoryAuthority)ledger.ApplyTrajectoryAuthorized(fact,review,proposals);
        else ledger.Apply(fact);
        var settled=ledger.Summary(at);
        var committed=ledger.RebaseRiskAfterSettlement(budget,post.HeldAndPending);
        if(settled!=after||committed is null||committed.PeakEquity!=post.PeakEquity||
            committed.Headroom!=post.Headroom||committed.RequiresContinuousPeakUpper!=post.RequiresContinuousPeakUpper)
            throw new InvalidOperationException("REDUCE_PREVIEW_COMMIT_DIVERGENCE");
        ledger.RetainSettledRiskPeak(committed);
        if(ledger.RetainedUnderwritingPeakFloorEur!=preview.RetainedUnderwritingPeakFloorEur)
            throw new InvalidOperationException("REDUCE_RETAINED_RISK_REFERENCE_DIVERGENCE");
        return new(residualState,residual,ledger.ClosedFragments().Last(x=>x.PositionId==held.Identity),settled);
    }

    public static bool Expire(NativeFundedLedger ledger,NativeEconomicReductionIntent intent,long at,string eventId)
    {
        if(at<=intent.ExpiresAt)return false;
        ledger.Apply(new LedgerEvent(eventId,at,"MODEL_CLOSE_INTENT_EXPIRED",intent.PositionId,intent.Symbol,intent.Side,
            intent.OriginalUnits,0m,0m,0m,0m,at,at,0,"MODEL_UNTRANSMITTED_CLOSE_RESPONSE_WINDOW_EXPIRED",
            intent.EvidenceHash,Array.Empty<LedgerQuote>()));
        return true;
    }
}
