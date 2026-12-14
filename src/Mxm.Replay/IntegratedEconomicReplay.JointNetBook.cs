using Mxm.Core;
using System.Text.Json;

internal static partial class IntegratedEconomicReplay
{
    static bool NPricePolicy(string mode)=>mode is "MATCHED_PRICE_CONTEXT" or "ENDPOINT_PRIOR" or "ENDPOINT_PRIOR_FUND_SEPARATED";
    static decimal NFactSlippage(string kind,decimal planned)
        =>kind=="MODEL_OPEN_INTENT_EXPIRED"?0m:planned;
    sealed class NPlan
    {
        public NRow Row=null!;
        public string Id="";
        public decimal Units;
        public decimal PlannedSlip;
        public decimal ReservedRisk;
        public decimal? HeldPriceCostFloor;
        public decimal LegacyExposureReserve=>Math.Max(ReservedRisk,HeldPriceCostFloor??0m);
        public decimal? CurrentLiquidationRiskReserve;
        public long CurrentRiskKnownAt;
        public decimal ExposureReserve=>Math.Max(LegacyExposureReserve,CurrentLiquidationRiskReserve??0m);
        public long OpenAt,FundingThrough,CloseRequestedAt,FundingSegmentFrom;
        public NativeEconomicReductionIntent? EconomicReduction;
        public NativeEconomicCloseIntent? EconomicClose;
        public NProtectionWitness? StrictProtection;
        public decimal? ResidualRiskReferenceNet,ResidualRiskReferenceReserve;
        public decimal BookedFunding;
        public decimal Stop,Target;
        public bool NativeStop,ProtectiveClose;
        public long NativeTriggerAt;
    }
    // A modeled obligation is not a modeled fill. Carry the original witness
    // through pending, refusal and expiry until a protective/qualified
    // reduction is actually settled. No broker transmission.
    sealed record NProtectionWitness(string PositionId,string Symbol,decimal Units,long At,string Reason,
        string MonetaryStatus,bool? CloseFeasible,string EvidenceHash);
    static void NObserveProtection(NPlan p,long at,NativeRemainingAuthorityDecision review,bool strict)
    {
        if(!strict||!review.Decision.ProtectiveActionRequired||p.StrictProtection is not null)return;
        p.StrictProtection=new(p.Id,p.Row.Symbol,p.Units,at,review.Decision.Reason,review.MonetaryStatus,
            review.Decision.ProtectiveCloseExecutionFeasible,
            NativeActionTargets.Hash(new{Position=p.Id,p.Row.Symbol,p.Units,At=at,Review=review}));
    }
    static bool? NPromoteProtection(NPlan h,long at,Action<bool> apply)
    {
        if(h.OpenAt==0||h.NativeStop||h.ProtectiveClose||
            h.CloseRequestedAt!=0&&h.EconomicReduction is null&&h.EconomicClose is null)return null;
        bool supersedes=h.EconomicReduction is not null||h.EconomicClose is not null;
        // Update the orchestration only after the actual common ledger
        // accepts the no-release request or supersession.
        apply(supersedes);
        h.EconomicReduction=null;h.EconomicClose=null;
        h.CloseRequestedAt=at;h.ProtectiveClose=true;
        return supersedes;
    }
    static bool NStrictProtectiveFillReady(NPlan p,long at,LedgerQuote? mark,
        NativeExecutabilityEvidence? execution,bool directionAllowed)
        =>p.StrictProtection is null||p.NativeStop||
            directionAllowed&&mark is not null&&mark.Symbol==p.Row.Symbol&&mark.At==at&&
            mark.LiquidationSlippagePerSide is >=0m&&execution is not null&&execution.Symbol==p.Row.Symbol&&
            execution.At==at&&execution.KnownAt>0&&execution.KnownAt<=at&&execution.OpenNow&&
            execution.HistoricallyApplicable&&
            (execution.EvidenceKind=="CAUSAL_OBSERVED_SUPPORT_MODEL"||execution.HolidayExceptionsCovered)&&
            !string.IsNullOrWhiteSpace(execution.SourceIdentity);
    static bool NFundingReady(IEnumerable<NPlan> plans,int closedDebts,long at)
        =>closedDebts==0&&plans.All(x=>x.OpenAt==0||x.FundingThrough==at);
    static NPlan[] NReadyCloses(IEnumerable<NPlan> plans,IReadOnlyDictionary<string,LedgerQuote> marks,long at)
        =>plans.Where(x=>x.OpenAt>0&&x.CloseRequestedAt>0&&x.CloseRequestedAt<at&&marks.ContainsKey(x.Row.Symbol)).ToArray();
    // A distinct, conditional alternative-policy experiment on the existing
    // authoritative native cash/held/pending ledger. No broker or Cloud call.
    static object NRunBooks(EerInput input,EerEvidence evidence,NRow[] rows,string outputDirectory,string[]? requestedModes=null,EerProtectionTape? nativeTape=null,EerEvidence? fundingEvidence=null,string? experimentDigest=null,bool executionControl=false,
        Func<NRow,LedgerQuote,decimal,decimal,decimal,int,decimal?>? additionalPriceCostFloor=null,long? registeredStartAt=null,
        Func<NativeRemainingMoneyState,decimal,int,decimal?>? additionalHeldPriceCostFloor=null,
        int? combinedSearchWidth=null,int[]? requestedCosts=null,Func<NRow,decimal>? diagnosticOrdering=null,bool currentLiquidationRisk=false,bool activeHeldProtection=false,
        Func<NativeRemainingMoneyState,NativePortfolioLossBudget,NativeRemainingActionProposal[]>? remainingProposalSource=null,
        Func<EerMarket,long,int,HeldRecoveryReceipt>? heldValuationRecovery=null,bool combinedRequireOccupancy=true,
        bool conditionalObservedPeak=false)
    {
        if(remainingProposalSource is not null&&(!executionControl||!currentLiquidationRisk||!activeHeldProtection||nativeTape is null))
            throw new InvalidDataException("ECONOMIC_REMAINING_COMMON_BOOK_SCOPE");
        if(activeHeldProtection&&(!currentLiquidationRisk||nativeTape is null))throw new InvalidDataException("ACTIVE_HELD_PROTECTION_SOURCE_REQUIRED");
        if(heldValuationRecovery is not null&&(!activeHeldProtection||!currentLiquidationRisk))
            throw new InvalidDataException("HELD_VALUATION_RECOVERY_SCOPE");
        if(conditionalObservedPeak&&(!activeHeldProtection||!currentLiquidationRisk||nativeTape is null||!executionControl||heldValuationRecovery is not null))
            throw new InvalidDataException("CONDITIONAL_OBSERVED_PEAK_SCOPE");
        // Monetary-only independent audit projection is opt-in. This version
        // covers the ordinary model fill/funding path, not uninstrumented
        // economic reduction/close authority. Fail closed if combined.
        bool moneyAudit=evidence.RecoveredFxPoints is not null;
        if(moneyAudit&&remainingProposalSource is not null)throw new InvalidDataException("MONEY_AUDIT_UNINSTRUMENTED_MANAGEMENT");
        var result=new List<object>();
        if(rows.Length==0&&registeredStartAt is null)return new{Policies=result,NoCausalMonetaryForecasts=true};
        long first=registeredStartAt??rows.Min(x=>x.At),last=input.End-1;
        if(first<input.Start||first>last||rows.Any(x=>x.At<first))throw new InvalidDataException("REGISTERED_BOOK_START_IDENTITY");
        var markets=input.Markets.ToDictionary(x=>x.Market.Name,StringComparer.Ordinal);
        var executionProfiles=new Dictionary<string,NativeCausalExecutabilityProfile>(StringComparer.Ordinal);
        if(executionControl)
            foreach(var market in input.Markets)
            {
                var history=new List<NativeExecutableClockObservation>();
                for(long clock=input.Start+EurOffset;clock<input.End;clock+=EurStep)
                    history.Add(new(clock,JFresh(SQuote(evidence,nativeTape,market.Market.Name,clock,out _),clock)));
                executionProfiles.Add(market.Market.Name,new(market.Market.Name,EurStep,history,input.EvidenceManifestSha256));
            }
        string digest=experimentDigest??input.EvidenceManifestSha256;
        var fundingSource=fundingEvidence??evidence;
        bool continuousUpperRequired=remainingProposalSource is not null||conditionalObservedPeak;
        var peakSource=continuousUpperRequired&&nativeTape is not null?new NPeakSource(input,nativeTape,conditionalObservedPeak):null;
        foreach(string mode in requestedModes??new[]{"ENDPOINT_PRIOR","MATCHED_PRICE_CONTEXT","NET_CONTEXT","NET_PRODUCTIVITY"})
        foreach(int cost in requestedCosts??new[]{0,2})
        {
            var ledger=new NativeFundedLedger(0,finalizeClockSampling:true,
                separateObservedPeakBoundFromMissingSamples:conditionalObservedPeak);
            var plans=new Dictionary<string,NPlan>(StringComparer.Ordinal);
            var fundingDebts=new Dictionary<string,(NPlan Plan,long ClosedAt)>(StringComparer.Ordinal);
            var fundingReceipts=new List<object>();
            var fills=new List<object>();
            var candidates=rows.Where(x=>x.Model==mode&&x.Selected&&(x.ScenarioCost is null||x.ScenarioCost==cost)).GroupBy(x=>x.At).ToDictionary(g=>g.Key,g=>g.ToArray());
            var clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At))
                .Where(t=>t>=first&&t<=last).Concat(candidates.Keys).Distinct().OrderBy(t=>t).ToArray();
            var gridClocks=clocks.ToHashSet();var agenda=new SortedSet<long>(clocks);
            var triggers=new Dictionary<long,List<(string Id,EerProtectionTape.ThresholdEvidence Evidence)>>();
            var nativeFills=new Dictionary<long,HashSet<string>>();
            var riskClocks=new Dictionary<long,HashSet<string>>();
            var nativeReceipts=new List<object>();
            var counts=new Dictionary<string,long>();
            void Count(string s)=>counts[s]=counts.GetValueOrDefault(s)+1;
            long sequence=0,previous=first;
            decimal marginHours=0m,riskHours=0m,pendingHours=0m;
            int unknownEquityClocks=0,unknownFundingClocks=0;
            var segmentReceipts=new List<NativeExposureSegmentReceipt>();
            var curve=new List<object>();
            var decisions=new List<object>();
            var managementReceipts=new List<object>();
            var allocationReceipts=new List<object>();
            var allocationAlternativeReceipts=new List<object>();
            int alternativeRoster=0;
            var valuationRecoveries=new List<object>();
            var moneyEvents=new List<object>();var moneyClocks=new List<object>();var moneyChecks=new List<object>();
            decimal auditCash=OwnerRiskAuthority.InitialCapitalEur;
            void ApplyAudited(LedgerEvent e)
            {
                if(!moneyAudit||e.Kind=="MARK"){ledger.Apply(e);return;}
                decimal converted=0m;
                if(e.Kind=="CLOSE_FILL")
                {
                    var held=ledger.PositionSnapshot().Single(p=>p.Id==e.PositionId);
                    var q=e.Quotes.Single(q=>q.Symbol==e.Symbol);
                    converted=NativeFundedLedger.ConvertQuote(q,held.Side*e.Units*(e.ExecutionPrice-held.EntryPrice!.Value));
                }
                decimal before=ledger.Summary().CashEur;
                ledger.Apply(e);
                decimal after=ledger.Summary().CashEur;
                decimal expected=e.Kind switch{
                    "OPEN_FILL"=>-e.FeeEur,"CLOSE_FILL"=>converted-e.FeeEur,
                    "FINANCING" or "CLOSED_FUNDING_SETTLEMENT"=>e.SignedFinancingEur,_=>0m};
                auditCash+=expected;
                if(Math.Abs(after-before-expected)>.000000001m||Math.Abs(after-auditCash)>.000000001m)
                    throw new InvalidDataException("MONEY_AUDIT_EVENT_CASH");
                moneyEvents.Add(new{Ordinal=moneyEvents.Count+1,e.At,e.Kind,ModelId=e.PositionId,e.Symbol,e.Side,e.Units,
                    e.AvailableAt,e.CalibratedThrough,e.LatencyMs,e.Reason,
                    FeeEur=e.FeeEur,ConvertedMovementEur=converted,SignedFundingEur=e.SignedFinancingEur,
                    e.FundingFromExclusive,CashBeforeEur=before,CashAfterEur=after,ExpectedDeltaEur=expected});
            }
            void Event(long at,string kind,NPlan? plan,LedgerQuote[] quotes,decimal price=0m,decimal fee=0m,
                decimal signedFunding=0m,string reason="CONDITIONAL_JOINT_NET_RESEARCH",decimal? exitSlip=null,string? evidenceHash=null)
            {
                var r=plan?.Row;
                ApplyAudited(new LedgerEvent(mode+"/S"+cost+"/"+(++sequence),at,kind,plan?.Id??"",r?.Symbol??"",
                    r?.Forecast.Geometry.Side??0,plan?.Units??0m,price,fee,
                    quotes.FirstOrDefault(q=>q.Symbol==r?.Symbol)?.MarginPerUnit??0m,NFactSlippage(kind,plan?.PlannedSlip??0m),
                    r?.Forecast.LatestEvidenceAt??at,r?.Forecast.LatestEvidenceAt??at,1,reason,evidenceHash??digest,quotes,signedFunding)
                    {ObservedExitSlippagePerSide=exitSlip,TracksLateFunding=kind=="REQUEST_OPEN"});
            }
            decimal PendingMargin(Dictionary<string,LedgerQuote> marks,string? except=null)
                =>plans.Values.Where(x=>x.OpenAt==0&&x.Id!=except)
                    .Sum(x=>marks.TryGetValue(x.Row.Symbol,out var q)?x.Units*q.MarginPerUnit:x.Row.Margin??0m);
            long NextGrid(long at)
            {
                int i=Array.BinarySearch(clocks,at);
                i=i>=0?i+1:~i;
                return i<clocks.Length?clocks[i]:last;
            }
            void ScheduleNativeFill(NPlan p,long from,long until)
            {
                foreach(long fillAt in nativeTape!.ObservedQuoteClocks(p.Row.Symbol,from,until))
                {
                    if(SCurrent(evidence,nativeTape,markets[p.Row.Symbol],fillAt,cost,p.Row.Forecast.Geometry.Side,out _,heldExit:true) is null)continue;
                    if(!nativeFills.TryGetValue(fillAt,out var ids))nativeFills.Add(fillAt,ids=new());
                    ids.Add(p.Id);agenda.Add(fillAt);break;
                }
            }
            while(agenda.Count>0)
            {
                long at=agenda.Min;agenda.Remove(at);bool onGrid=gridClocks.Contains(at);
                var triggered=triggers.GetValueOrDefault(at)??new();
                var monitored=riskClocks.GetValueOrDefault(at)??new();riskClocks.Remove(at);
                bool nativeClock=triggered.Any(t=>plans.TryGetValue(t.Id,out var p)&&p.OpenAt>0&&!p.NativeStop)||
                    (nativeFills.GetValueOrDefault(at)?.Any(id=>plans.ContainsKey(id))??false);
                bool riskClock=activeHeldProtection&&monitored.Any(id=>plans.TryGetValue(id,out var h)&&h.OpenAt>0);
                bool reductionClock=remainingProposalSource is not null&&plans.Values.Any(p=>
                    p.EconomicReduction is { } x&&at>x.ExpiresAt||p.EconomicClose is { } c&&at>c.ExpiresAt);
                if(!onGrid&&!nativeClock&&!riskClock&&!reductionClock)continue;
                if(riskClock)Count("ACTIVE_HELD_INTERGRID_MONITOR_CLOCK");
                long priorClock=previous;
                decimal dt=(at-previous)/3600000m;previous=at;
                var before=ledger.Summary();
                NativeModelPeakIntervalReceipt? intervalPeak=null;
                if(peakSource is not null&&before.OpenPositions>0)
                {
                    intervalPeak=peakSource.Bound(ledger,plans.Values,markets,evidence,fundingSource,fundingDebts.Count,priorClock,at);
                    Count(intervalPeak is null?"CONDITIONAL_PEAK_INTERVAL_UNSUPPORTED":"CONDITIONAL_PEAK_INTERVAL_BOUNDED");
                }
                if(before.UsedMarginEur is decimal used)marginHours+=used*dt;
                riskHours+=plans.Values.Sum(x=>x.ExposureReserve)*dt;
                pendingHours+=plans.Values.Where(x=>x.OpenAt==0).Sum(x=>x.Row.Margin??0m)*dt;
                var relevant=plans.Values.Select(x=>x.Row.Symbol)
                    .Concat(candidates.GetValueOrDefault(at)?.Select(x=>x.Symbol)??Array.Empty<string>()).Distinct().ToArray();
                bool RawClock(string name)=>!onGrid||
                    (nativeFills.GetValueOrDefault(at)?.Any(id=>plans.TryGetValue(id,out var p)&&p.Row.Symbol==name)??false);
                // Admission and untransmitted local pending fills require full
                // opening permission. Existing position exits have their own
                // authority; a close-side mark cannot populate the open map.
                var marks=relevant.Select(name=>RawClock(name)?
                    SCurrent(evidence,nativeTape,markets[name],at,cost,0,out _):
                    NCurrent(evidence,markets[name],at,cost))
                    .OfType<LedgerQuote>().ToDictionary(q=>q.Symbol,StringComparer.Ordinal);
                var exitMarks=new Dictionary<string,LedgerQuote>(StringComparer.Ordinal);
                foreach(var held in plans.Values.Where(p=>p.OpenAt>0))
                {
                    string name=held.Row.Symbol;int side=held.Row.Forecast.Geometry.Side;
                    var market=markets[name];
                    var q=RawClock(name)?SCurrent(evidence,nativeTape,market,at,cost,side,out _,heldExit:true):
                        NCurrent(evidence,market,at,cost,side,heldExit:true);
                    if(q is null&&(executionControl||activeHeldProtection))
                        q=SCurrent(evidence,nativeTape,market,at,cost,side,out _,heldExit:true);
                    if(q is not null)exitMarks.Add(name,q);
                }
                // Held exit quotes may value that position, but neither an exit
                // nor a valuation-only quote may authorize a new open.
                var valuationMarks=marks.Values.ToList();
                foreach(var q in exitMarks.Values)
                {
                    valuationMarks.RemoveAll(x=>x.Symbol==q.Symbol);
                    NAddHeldValuation(valuationMarks,q,at,q.Symbol);
                }
                if(executionControl||activeHeldProtection)
                    foreach(string name in plans.Values.Where(p=>p.OpenAt>0).Select(p=>p.Row.Symbol)
                         .Distinct(StringComparer.Ordinal).Where(name=>!valuationMarks.Any(q=>q.Symbol==name)))
                    {
                        var raw=SCurrent(evidence,nativeTape,markets[name],at,cost,0,out _,valuationOnly:true);
                        if(raw is not null)
                        {
                            NAddHeldValuation(valuationMarks,raw,at,name);
                            Count("SUPPORTED_HELD_MARK_RECOVERED_FROM_RAW_PREFIX");
                            valuationRecoveries.Add(new{At=at,Symbol=name,Quote=raw,NewAdmissionPermission=false,ExecutionPermission=false});
                        }
                    }
                if(heldValuationRecovery is not null)
                    foreach(string name in plans.Values.Where(p=>p.OpenAt>0).Select(p=>p.Row.Symbol)
                        .Distinct(StringComparer.Ordinal).Where(name=>!valuationMarks.Any(q=>q.Symbol==name)))
                    {
                        var witness=heldValuationRecovery(markets[name],at,cost);
                        if(witness.Quote is {} recovered&&recovered.At==at&&recovered.Symbol==name&&
                            witness.BidAt<=at&&witness.AskAt<=at&&!string.IsNullOrWhiteSpace(witness.EvidenceIdentity))
                        {
                            NAddHeldValuation(valuationMarks,recovered,at,name);Count("HELD_EXACT_COVERED_VALUATION_RECOVERED_NO_EXECUTION");
                            valuationRecoveries.Add(new{At=at,Symbol=name,witness.Status,witness.BidAt,witness.AskAt,
                                witness.EvidenceIdentity,NewAdmissionPermission=false,ExecutionPermission=false});
                        }
                        else Count("HELD_EXACT_COVERED_VALUATION_UNSUPPORTED/"+witness.Status);
                    }
                Event(at,"MARK",null,valuationMarks.ToArray());
                // Settle only demonstrable accrued funding. Unknown accrual
                // blocks new risk and monetary certification, never exposure reduction.
                foreach(var plan in plans.Values.Where(x=>x.OpenAt>0).ToArray())
                {
                    if(at<=plan.FundingThrough)continue;
                    var terms=markets[plan.Row.Symbol].Market.DatedDevelopment!;
                    decimal? funding=Financing(terms,plan.FundingThrough,at,plan.Row.Forecast.Geometry.Side,plan.Units,
                        t=>fundingSource.Charge(plan.Row.Symbol,terms.Contract.QuoteAsset,t),plan.OpenAt);
                    if(funding is not decimal amount){Count("FUNDING_UNRESOLVED");continue;}
                    if(amount<0m)amount*=1m+cost/2m;
                    Event(at,"FINANCING",plan,Array.Empty<LedgerQuote>(),signedFunding:amount);
                    plan.FundingThrough=at;plan.BookedFunding+=amount;
                }
                // A close can execute with known price/fee while a monetary
                // component remains unresolved. Preserve the debt and settle
                // only the supported delta, using the existing native late-funding path.
                foreach(var debt in fundingDebts.Values.ToArray())
                {
                    var plan=debt.Plan;var terms=markets[plan.Row.Symbol].Market.DatedDevelopment!;
                    long from=plan.FundingSegmentFrom>0?plan.FundingSegmentFrom:plan.OpenAt;
                    decimal? full=Financing(terms,from,debt.ClosedAt,plan.Row.Forecast.Geometry.Side,plan.Units,
                        t=>fundingSource.Charge(plan.Row.Symbol,terms.Contract.QuoteAsset,t),plan.OpenAt);
                    if(full is not decimal amount)continue;
                    if(amount<0m)amount*=1m+cost/2m;
                    decimal delta=amount-plan.BookedFunding;
                    if(delta!=0m)ApplyAudited(new LedgerEvent(mode+"/S"+cost+"/"+(++sequence),at,
                        "CLOSED_FUNDING_SETTLEMENT",plan.Id,plan.Row.Symbol,plan.Row.Forecast.Geometry.Side,plan.Units,
                        0m,0m,0m,0m,at,debt.ClosedAt,0,"CONDITIONAL_SCENARIO_FUNDING_MODEL_SETTLEMENT",
                        digest,Array.Empty<LedgerQuote>(),delta){FundingFromExclusive=from});
                    fundingReceipts.Add(new{plan.Id,plan.OpenAt,debt.ClosedAt,ResolvedAt=at,
                        PreviouslyBooked=plan.BookedFunding,FullSupportedFunding=amount,PostedDelta=delta,
                        ZeroDeltaSupported=delta==0m});
                    fundingDebts.Remove(plan.Id);Count("CLOSED_FUNDING_RECONCILED");
                }
                bool fundingKnown=NFundingReady(plans.Values,fundingDebts.Count,at);
                if(additionalHeldPriceCostFloor is not null)
                    foreach(var held in plans.Values.Where(x=>x.OpenAt>0))
                    {
                        var c=markets[held.Row.Symbol].Market.DatedDevelopment!.Contract;
                        var state=ledger.RemainingMoneyState(held.Id,at,c.MinimumUnits,c.VolumeStepUnits);
                        // Preserve the last supported floor on an unknown mark;
                        // this is not a new supported current valuation.
                        decimal? current=state is null?null:additionalHeldPriceCostFloor(state,held.Stop,cost);
                        if(current.HasValue){held.HeldPriceCostFloor=current;Count("HELD_CURRENT_LIQUIDATION_PRICE_COST_SUPPORTED");}
                        else Count("HELD_CURRENT_LIQUIDATION_PRICE_COST_UNKNOWN");
                    }
                void RefreshCurrentRisk(NPlan plan)
                {
                    if(!currentLiquidationRisk||plan.OpenAt==0)return;
                    var contract=markets[plan.Row.Symbol].Market.DatedDevelopment!.Contract;
                    var state=ledger.RemainingMoneyState(plan.Id,at,contract.MinimumUnits,contract.VolumeStepUnits);
                    decimal? reserve=state is not null&&plan.FundingThrough==at&&plan.ResidualRiskReferenceNet is decimal reference&&
                        plan.ResidualRiskReferenceReserve is decimal floor
                        ?Math.Max(floor,NativeRemainingActionEconomics.RebaseLifetimeDifference(
                            NativeRemainingActionEconomics.CurrentLifetimeNet(state),reference-floor).AdditionalDownsideEur)
                        :NativeRemainingActionEconomics.ConservativeCurrentReserve(state,plan.ReservedRisk,plan.FundingThrough==at);
                    if(reserve is decimal known)
                    {
                        plan.CurrentLiquidationRiskReserve=known;plan.CurrentRiskKnownAt=at;
                        Count("CURRENT_LIQUIDATION_RISK_SUPPORTED");
                        if(known>plan.LegacyExposureReserve)Count("CURRENT_LIQUIDATION_RESERVE_INCREASE");
                    }
                    else
                    {
                        // Do not release the previously supported reserve on an
                        // unknown mark. The current gate blocks new exposure.
                        plan.CurrentRiskKnownAt=0;Count("CURRENT_LIQUIDATION_RISK_UNKNOWN");
                    }
                }
                if(currentLiquidationRisk)foreach(var plan in plans.Values.Where(p=>p.OpenAt>0))RefreshCurrentRisk(plan);
                bool RiskReady()=>!currentLiquidationRisk||plans.Values.All(p=>p.OpenAt==0||p.CurrentRiskKnownAt==at);
                bool VolumeSupported(NRow row,LedgerQuote q,decimal units)
                {
                    if(row.ProposedUnits is null)return true;
                    var terms=markets[row.Symbol].Market.DatedDevelopment!;
                    return row.ProposedUnits==units&&row.ScenarioCost==cost&&row.VolumeEvidenceIdentity==terms.Digest&&
                        NativeAdaptiveVolumeDomain.Find(terms.Contract,terms.Margin,q,row.Forecast.Geometry.Side,units,terms.Digest) is not null;
                }
                decimal Units(NRow row)=>row.ProposedUnits??markets[row.Symbol].Market.DatedDevelopment!.Contract.MinimumUnits;
                long Commitment(NPlan p)=>Math.Max(at+EurStep,p.Row.State.Origin+p.Row.H*InfoHour+EurOffset);
                NativeExecutabilityEvidence Execution(NPlan p)=>executionProfiles[p.Row.Symbol].At(at,Commitment(p),(p.OpenAt>0?exitMarks:marks).ContainsKey(p.Row.Symbol));
                NativeExposureLoss Loss(NPlan p,decimal? revalidatedReserve=null)
                {
                    var e=Execution(p);bool crosses=e.LastPlannedRequestAt is not long request||Commitment(p)>=request;
                    decimal? currentBasis=remainingProposalSource is not null&&p.OpenAt>0
                        ?p.CurrentRiskKnownAt==at?p.ExposureReserve:null:null;
                    return new(p.Id,p.Row.Symbol,p.OpenAt==0,p.Units,
                        remainingProposalSource is not null&&p.OpenAt>0?currentBasis:revalidatedReserve??p.ExposureReserve,
                        remainingProposalSource is not null&&p.OpenAt>0?currentBasis:p.Row.Forecast.ObservedWorstLoss,
                        crosses?null:0m,0m,crosses,at);
                }
                decimal? BudgetPeak()=>ledger.ModelRiskBudgetPeak(at,fundingKnown,continuousUpperRequired);
                NativePortfolioLossBudget Budget()
                {
                    var s=ledger.Summary(at);
                    decimal? peak=BudgetPeak();
                    return new(at,fundingKnown&&RiskReady()?s.LiquidationEquityEur:null,peak,
                        plans.Values.Select(x=>Loss(x)).ToArray(),fundingKnown&&RiskReady()&&s.LiquidationEquityEur.HasValue,peak.HasValue)
                        {RequiresContinuousPeakUpper=continuousUpperRequired};
                }
                NativeExposureVerdict Control(NPlan p,bool replacing,decimal? revalidatedReserve=null)=>
                    NativeExecutionExposureControl.Underwrite(Budget(),Loss(p,revalidatedReserve),Execution(p),Commitment(p),replacing?p.Id:null);
                NativeRemainingActionProposal[] Proposals(NPlan p,NativePortfolioLossBudget budget)
                {
                    if(remainingProposalSource is null||!fundingKnown||!RiskReady())return Array.Empty<NativeRemainingActionProposal>();
                    var c=markets[p.Row.Symbol].Market.DatedDevelopment!.Contract;
                    var state=ledger.RemainingMoneyState(p.Id,at,c.MinimumUnits,c.VolumeStepUnits);
                    return state is null?Array.Empty<NativeRemainingActionProposal>():remainingProposalSource(state,budget);
                }
                decimal? ExactPendingCapital()
                {
                    decimal total=0m;
                    foreach(var pending in plans.Values.Where(x=>x.OpenAt==0))
                    {
                        if(!marks.TryGetValue(pending.Row.Symbol,out var mark))return null;
                        var terms=markets[pending.Row.Symbol].Market.DatedDevelopment!;
                        var witness=NativeAdaptiveVolumeDomain.Find(terms.Contract,terms.Margin,mark,
                            pending.Row.Forecast.Geometry.Side,pending.Units,terms.Digest);
                        if(witness is null)return null;
                        total+=witness.ConservativeMarginEur+NativeFundedLedger.Fee(mark,pending.Units,
                            pending.Row.Forecast.Geometry.Side);
                    }
                    return total;
                }
                bool CurrentBasis()=>remainingProposalSource is not null&&RiskReady()&&fundingKnown;
                if(!fundingKnown)unknownFundingClocks++;
                // The raw quote event simulator schedules execution evidence only.
                // No future tick/price/cost is passed into forecasts or admission.
                foreach(var t in triggered)
                {
                    if(!plans.TryGetValue(t.Id,out var protectedPlan)||protectedPlan.OpenAt==0||protectedPlan.NativeStop)continue;
                    Event(at,"MODEL_NATIVE_STOP_TRIGGER",protectedPlan,Array.Empty<LedgerQuote>(),
                        reason:NativeUnifiedPortfolioEngine.NativeStopModelReason);
                    protectedPlan.EconomicReduction=null;
                    protectedPlan.EconomicClose=null;
                    protectedPlan.NativeStop=true;protectedPlan.NativeTriggerAt=at;protectedPlan.CloseRequestedAt=at;
                    Count("OBSERVED_NATIVE_STOP_TRIGGER");
                    if(!t.Evidence.CoverageComplete)Count("NATIVE_STOP_EARLIER_SIDE_COVERAGE_INCOMPLETE");
                    if(t.Evidence.AmbiguousTimestamp)Count("NATIVE_STOP_TIMESTAMP_ORDER_UNKNOWN");
                    nativeReceipts.Add(new{protectedPlan.Id,Kind="NATIVE_STOP_TRIGGER",At=at,t.Evidence.Low,t.Evidence.High,
                        t.Evidence.CoverageComplete,t.Evidence.AmbiguousTimestamp,protectedPlan.Stop,
                        ExactStopFillAssumed=false});
                    ScheduleNativeFill(protectedPlan,at+1,NextGrid(at));
                }
                void Protective(NPlan h,string reason,decimal? room=null)
                {
                    var q=exitMarks.GetValueOrDefault(h.Row.Symbol);
                    if(h.OpenAt==0||h.NativeStop||h.ProtectiveClose)return;
                    bool strict=h.StrictProtection is not null||h.EconomicReduction?.RequiresCommonTrajectoryAuthority==true||
                        h.EconomicClose?.RequiresCommonTrajectoryAuthority==true;
                    NativeStrictProtectionReceipt? persisted=null;
                    if(strict)
                    {
                        var c=markets[h.Row.Symbol].Market.DatedDevelopment!.Contract;
                        var b=Budget();
                        persisted=ledger.TryPersistStrictProtection(b,Loss(h),Execution(h),Commitment(h),
                            c.MinimumUnits,c.VolumeStepUnits,Proposals(h,b),CurrentBasis(),mode+"/S"+cost+"/"+(++sequence),
                            independentGlobalProtection:reason is "UNKNOWN_HELD_PROTECTION" or "LIQUIDATION_BUDGET_PROTECTION");
                        if(persisted is null){Count("STRICT_PROTECTIVE_REVIEW_UNSUPPORTED");return;}
                    }
                    var supersedes=NPromoteProtection(h,at,sup=>{
                        if(persisted is not null)return; // native ledger already committed the exact receipt
                        if(sup)Event(at,"MODEL_GLOBAL_PROTECTION_SUPERSEDE",h,Array.Empty<LedgerQuote>(),
                            reason:NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason);
                        else Event(at,"REQUEST_CLOSE",h,q is null?Array.Empty<LedgerQuote>():new[]{q},
                            reason:NativeSimulatedCloseLifecycle.PersistentPortfolioCloseReason);
                    });
                    if(supersedes is null)return;
                    if(supersedes.Value)Count("GLOBAL_PROTECTION_SUPERSEDES_ECONOMIC_INTENT_NO_RELEASE");
                    Count("ACTIVE_HELD_"+reason);
                    managementReceipts.Add(new{h.Id,At=at,Action="CLOSE",Reason=reason,
                        EconomicDominanceDemonstrated=false,RetainedRisk=h.ExposureReserve,Headroom=room,
                        CurrentMarkKnown=q is not null,InterGrid=!onGrid,FillConfirmed=false,SupersedesReduction=supersedes.Value});
                    if(persisted is not null)
                        managementReceipts.Add(new{h.Id,At=at,Kind="STRICT_PROTECTIVE_OBLIGATION",Witness=persisted,
                            HeldUnits=h.Units,FillConfirmed=false,BrokerActionTransmitted=false});
                    ScheduleNativeFill(h,at+1,NextGrid(at));
                }
                if(activeHeldProtection)
                {
                    var current=ledger.Summary(at);
                    decimal? peak=BudgetPeak();
                    bool commonKnown=fundingKnown&&RiskReady()&&current.LiquidationEquityEur.HasValue&&peak.HasValue;
                    decimal? room=commonKnown?current.LiquidationEquityEur!.Value-.70m*peak!.Value:null;
                    var eligible=plans.Values.Where(x=>x.OpenAt>0&&(x.CloseRequestedAt==0||
                        x.EconomicReduction is not null||x.EconomicClose is not null)).ToArray();
                    if(!commonKnown)
                    {
                        foreach(var h in eligible)
                            if(!peak.HasValue||h.FundingThrough!=at||fundingDebts.Count>0||
                                h.CurrentRiskKnownAt!=at&&(onGrid||monitored.Contains(h.Id)))
                                Protective(h,"UNKNOWN_HELD_PROTECTION",room);
                    }
                    else if(plans.Values.Sum(x=>x.ExposureReserve)>=room!.Value||
                        current.MaximumSampledDrawdown>=.30m)
                    {
                        // Select a sufficient conditional risk reduction, not a
                        // single maximum position. Costs/latency may change the
                        // result, so no projected reduction is released or
                        // claimed sufficient before confirmed fills.
                        decimal projected=plans.Values.Sum(x=>x.ExposureReserve);
                        foreach(var h in eligible.OrderByDescending(x=>x.ExposureReserve).ThenBy(x=>x.Id,StringComparer.Ordinal))
                        {
                            Protective(h,"LIQUIDATION_BUDGET_PROTECTION",room);
                            projected-=h.ExposureReserve;
                            if(room.Value>0m&&projected<room.Value&&current.MaximumSampledDrawdown<.30m)break;
                        }
                    }
                }
                // Economic reductions use the same common funded ledger.
                // Expiry removes only the local instruction, never held exposure.
                foreach(var plan in plans.Values.Where(p=>p.EconomicReduction is not null).ToArray())
                {
                    var intent=plan.EconomicReduction!;
                    // A strict pending intent is reviewed before expiry and
                    // before execution/geometry gates. A new HOLD veto is not
                    // lost merely because the requested reduction cannot fill.
                    NativePortfolioLossBudget? strictBudget=null;
                    NativeRemainingActionProposal[]? strictProposals=null;
                    if(intent.RequiresCommonTrajectoryAuthority&&at>intent.RequestedAt)
                    {
                        strictBudget=Budget();strictProposals=Proposals(plan,strictBudget);
                        var cc=markets[plan.Row.Symbol].Market.DatedDevelopment!.Contract;
                        var review=NativeRemainingActionAuthority.Decide(ledger,strictBudget,Loss(plan),Execution(plan),
                            Commitment(plan),cc.MinimumUnits,cc.VolumeStepUnits,strictProposals,CurrentBasis(),requireDependenceSupport:true);
                        NObserveProtection(plan,at,review,true);
                        if(plan.StrictProtection is not null&&(at>intent.ExpiresAt||
                            review.Decision.Action!="REDUCE"||review.Decision.ResidualUnits!=intent.ResidualUnits||
                            !review.MatchedScenarioSupport||!review.Decision.ComparableSubsetSuperiority))
                        {Protective(plan,"STRICT_PENDING_REDUCTION_PROTECTION");continue;}
                    }
                    if(at>intent.ExpiresAt)
                    {
                        if(NativeRemainingReductionExecution.Expire(ledger,intent,at,mode+"/S"+cost+"/"+(++sequence)))
                        {plan.EconomicReduction=null;plan.CloseRequestedAt=0;Count("ECONOMIC_REDUCTION_EXPIRED_NO_RELEASE");}
                        continue;
                    }
                    if(at<=intent.RequestedAt)continue;
                    if(!exitMarks.TryGetValue(plan.Row.Symbol,out var reductionMark))
                    {if(plan.StrictProtection is not null)Protective(plan,"STRICT_REDUCTION_QUOTE_UNAVAILABLE");continue;}
                    var terms=markets[plan.Row.Symbol].Market.DatedDevelopment!;
                    var c=terms.Contract;
                    if(!NativeDirectionalEligibility.AllowsReduction(terms.TradingMode,
                        markets[plan.Row.Symbol].Market.EnabledAtCapture,plan.Row.Forecast.Geometry.Side,
                        plan.Units,intent.ClosedUnits))
                    {if(plan.StrictProtection is not null)Protective(plan,"STRICT_REDUCTION_EXECUTION_UNAVAILABLE");continue;}
                    // Revalidate exact residual contract and original protection
                    // geometry against the actual later source quote.
                    decimal side=plan.Row.Forecast.Geometry.Side;
                    decimal exit=side>0m?reductionMark.Bid:reductionMark.Ask;
                    if(side*(exit-plan.Stop)<=0m||side*(plan.Target-exit)<=0m||
                        NativeAdaptiveVolumeDomain.Find(c,terms.Margin,reductionMark,(int)side,intent.ResidualUnits,terms.Digest) is null)
                    {Count("ECONOMIC_REDUCTION_FILL_GEOMETRY_OR_VOLUME_UNSUPPORTED");
                        if(plan.StrictProtection is not null)Protective(plan,"STRICT_REDUCTION_GEOMETRY_UNAVAILABLE");continue;}
                    var budget=strictBudget??Budget();var proposals=strictProposals??Proposals(plan,budget);
                    var filled=NativeRemainingReductionExecution.Fill(ledger,intent,budget,Loss(plan),Execution(plan),
                        Commitment(plan),c.MinimumUnits,c.VolumeStepUnits,proposals,CurrentBasis(),fundingKnown,
                        ExactPendingCapital(),mode+"/S"+cost+"/"+(++sequence),
                        additionalHeldPriceCostFloor is null?null:s=>additionalHeldPriceCostFloor(s,plan.Stop,cost),requireDependenceSupport:true);
                    if(filled is null){Count("ECONOMIC_REDUCTION_FILL_REVALIDATION_DECLINED");
                        if(plan.StrictProtection is not null)Protective(plan,"STRICT_REDUCTION_REVALIDATION_PROTECTION");continue;}
                    // Only the confirmed conditional model fill changes held
                    // units and starts a new funding segment. Already-booked
                    // fees/funding remain allocated by the authoritative ledger.
                    segmentReceipts.Add(new(plan.Id,plan.FundingSegmentFrom>0?plan.FundingSegmentFrom:plan.OpenAt,at,
                        plan.Units,intent.ClosedUnits,plan.ResidualRiskReferenceNet??0m,plan.ResidualRiskReferenceReserve??plan.ReservedRisk,
                        filled.Fragment.NetEur,NativeRemainingActionEconomics.CurrentLifetimeNet(filled.ResidualState),true,
                        plan.ResidualRiskReferenceNet.HasValue?"RESIDUAL_LIQUIDATION":"ENTRY_LIFETIME"));
                    plan.Units=filled.ResidualState.Position.Units;
                    plan.FundingSegmentFrom=at;plan.BookedFunding=0m;plan.FundingThrough=at;
                    plan.ReservedRisk=filled.ResidualRisk.Total!.Value;
                    plan.ResidualRiskReferenceReserve=plan.ReservedRisk;
                    plan.ResidualRiskReferenceNet=NativeRemainingActionEconomics.CurrentLifetimeNet(filled.ResidualState);
                    // This exact floor was included in the pre-commit risk revalidation.
                    plan.HeldPriceCostFloor=filled.ResidualRisk.StopAndCostLoss;
                    plan.CurrentLiquidationRiskReserve=plan.ReservedRisk;plan.CurrentRiskKnownAt=at;
                    plan.CloseRequestedAt=0;plan.EconomicReduction=null;plan.StrictProtection=null;
                    Count("ECONOMIC_REDUCTION_FILL_CONFIRMED");
                    fills.Add(new{plan.Id,Kind="REDUCE_FILL",At=at,Price=NativeExecutableEconomics.ExitPrice(
                        side>0m?reductionMark.Bid:reductionMark.Ask,(int)side,reductionMark.LiquidationSlippagePerSide!.Value),
                        Side=(int)side,Units=intent.ClosedUnits,ResidualUnits=plan.Units,plan.Stop,plan.Target,
                        plan.ReservedRisk,RequestedAt=intent.RequestedAt,Quote=reductionMark,FundingReconciled=true,
                        plan.NativeStop,plan.NativeTriggerAt,FragmentNet=filled.Fragment.NetEur});
                    managementReceipts.Add(new{plan.Id,At=at,Action="REDUCE_FILL",ClosedUnits=intent.ClosedUnits,
                        ResidualUnits=plan.Units,CurrentResidualRisk=filled.ResidualRisk.Total,
                        filled.Summary.FreeMarginEur,filled.Summary.LiquidationEquityEur,
                        BrokerActionTransmitted=false});
                }
                // The economic CLOSE helper rejects protective decisions.
                // Route the actual reviewed obligation before it can expire
                // or be lost behind an unavailable execution quote.
                foreach(var plan in plans.Values.Where(p=>p.EconomicClose is {RequiresCommonTrajectoryAuthority:true} c&&at>c.RequestedAt).ToArray())
                {
                    var c=markets[plan.Row.Symbol].Market.DatedDevelopment!.Contract;
                    var budget=Budget();var proposals=Proposals(plan,budget);
                    var review=NativeRemainingActionAuthority.Decide(ledger,budget,Loss(plan),Execution(plan),
                        Commitment(plan),c.MinimumUnits,c.VolumeStepUnits,proposals,CurrentBasis(),requireDependenceSupport:true);
                    NObserveProtection(plan,at,review,true);
                    if(plan.StrictProtection is not null)Protective(plan,"STRICT_PENDING_CLOSE_PROTECTION");
                }
                foreach(var plan in plans.Values.Where(p=>p.EconomicClose is { } c&&at>c.ExpiresAt).ToArray())
                    if(NativeRemainingCloseExecution.Expire(ledger,plan.EconomicClose!,at,mode+"/S"+cost+"/"+(++sequence)))
                    {plan.EconomicClose=null;plan.CloseRequestedAt=0;Count("ECONOMIC_CLOSE_EXPIRED_NO_RELEASE");}
                // Existing close requests remain held and consume risk/margin.
                foreach(var plan in NReadyCloses(plans.Values,exitMarks,at).Where(x=>x.EconomicReduction is null&&
                    (onGrid||x.NativeStop||activeHeldProtection&&(x.ProtectiveClose||x.EconomicClose is not null)&&
                    (nativeFills.GetValueOrDefault(at)?.Contains(x.Id)??false))))
                {
                    if(!exitMarks.TryGetValue(plan.Row.Symbol,out var q))continue;
                    int side=plan.Row.Forecast.Geometry.Side;
                    var persisted=ledger.PendingStrictProtection(plan.Id);
                    if(persisted is null&&plan.StrictProtection is not null&&!plan.NativeStop)
                    {Count("STRICT_PROTECTIVE_RECEIPT_UNAVAILABLE_NO_RELEASE");continue;}
                    decimal slip=q.LiquidationSlippagePerSide??0m;
                    decimal px=NativeExecutableEconomics.ExitPrice(side>0?q.Bid:q.Ask,side,slip);
                    if(plan.EconomicClose is { } economicClose)
                    {
                        var terms=markets[plan.Row.Symbol].Market.DatedDevelopment!;
                        if(!NativeDirectionalEligibility.AllowsHeldClose(terms.TradingMode,
                            markets[plan.Row.Symbol].Market.EnabledAtCapture,side))continue;
                        var budget=Budget();var proposals=Proposals(plan,budget);
                        var economicFill=NativeRemainingCloseExecution.Fill(ledger,economicClose,budget,Loss(plan),Execution(plan),
                            Commitment(plan),terms.Contract.MinimumUnits,terms.Contract.VolumeStepUnits,proposals,
                            CurrentBasis(),fundingKnown,mode+"/S"+cost+"/"+(++sequence));
                        if(economicFill is null){Count("ECONOMIC_CLOSE_FILL_REVALIDATION_DECLINED");continue;}
                        Count("ECONOMIC_CLOSE_FILL_CONFIRMED");
                    }
                    else if(persisted is not null&&!plan.NativeStop)
                    {
                        var terms=markets[plan.Row.Symbol].Market.DatedDevelopment!;
                        var fragment=ledger.TrySettleStrictProtection(plan.Id,at,q,Execution(plan),
                            NativeDirectionalEligibility.AllowsHeldClose(terms.TradingMode,
                                markets[plan.Row.Symbol].Market.EnabledAtCapture,side),mode+"/S"+cost+"/"+(++sequence));
                        if(fragment is null){Count("STRICT_PROTECTIVE_FILL_EXECUTION_UNSUPPORTED_NO_RELEASE");continue;}
                    }
                    else Event(at,"CLOSE_FILL",plan,new[]{q},px,NativeFundedLedger.Fee(q,plan.Units,-side),
                        reason:plan.NativeStop?NativeUnifiedPortfolioEngine.NativeStopModelReason:"LATER_AUTHENTIC_QUOTE_CONDITIONAL_CLOSE",exitSlip:slip);
                    if(plan.FundingThrough!=at)
                    {
                        fundingDebts.Add(plan.Id,(plan,at));Count("CLOSE_EXECUTED_WITH_FUNDING_UNRECONCILED");
                    }
                    fills.Add(new{plan.Id,Kind="CLOSE_FILL",At=at,Price=px,Side=side,plan.Units,
                        plan.Stop,plan.Target,plan.ReservedRisk,RequestedAt=plan.CloseRequestedAt,
                        Quote=q,FundingReconciled=plan.FundingThrough==at,plan.NativeStop,plan.NativeTriggerAt});
                    var closed=ledger.ClosedFragments().Last(x=>x.PositionId==plan.Id);
                    segmentReceipts.Add(new(plan.Id,plan.FundingSegmentFrom>0?plan.FundingSegmentFrom:plan.OpenAt,at,
                        plan.Units,plan.Units,plan.ResidualRiskReferenceNet??0m,plan.ResidualRiskReferenceReserve??plan.ReservedRisk,
                        closed.NetEur,0m,plan.FundingThrough==at,plan.ResidualRiskReferenceNet.HasValue?"RESIDUAL_LIQUIDATION":"ENTRY_LIFETIME"));
                    if(plan.ProtectiveClose)Count("ACTIVE_HELD_PROTECTIVE_FILL_CONFIRMED");
                    plans.Remove(plan.Id);Count("CLOSE_FILL");
                }

                // A protective request never releases held risk or margin.
                // This new registered variant isolates the current-liquidation
                // reserve gate; it does not pretend to be economic dominance.
                if(currentLiquidationRisk&&!activeHeldProtection&&onGrid&&fundingKnown&&RiskReady())
                {
                    var current=ledger.Summary(at);
                    if(current.LiquidationEquityEur is decimal equity&&
                        BudgetPeak() is decimal protectionPeak&&plans.Values.Sum(p=>p.ExposureReserve)>=equity-.70m*protectionPeak)
                    {
                        var chosen=plans.Values.Where(p=>p.OpenAt>0&&p.CloseRequestedAt==0&&exitMarks.ContainsKey(p.Row.Symbol))
                            .OrderByDescending(p=>p.ExposureReserve).ThenBy(p=>p.Id,StringComparer.Ordinal).FirstOrDefault();
                        if(chosen is not null)
                        {
                            Event(at,"REQUEST_CLOSE",chosen,new[]{exitMarks[chosen.Row.Symbol]},reason:"MODEL_UNTRANSMITTED_INTEGRATED_CURRENT_LIQUIDATION_BUDGET_PROTECTION");
                            chosen.CloseRequestedAt=at;Count("CURRENT_LIQUIDATION_PROTECTIVE_CLOSE_REQUEST");
                            managementReceipts.Add(new{chosen.Id,At=at,Action="CLOSE",Reason="CURRENT_LIQUIDATION_BUDGET_PROTECTION",
                                EconomicDominanceDemonstrated=false,RetainedRisk=chosen.ExposureReserve,Headroom=equity-.70m*protectionPeak});
                        }
                    }
                }
                var economicHoldThisClock=new HashSet<string>(StringComparer.Ordinal);
                if(executionControl&&onGrid)
                    foreach(var plan in plans.Values.Where(p=>p.OpenAt>0&&p.CloseRequestedAt==0).ToArray())
                    {
                        if(!exitMarks.ContainsKey(plan.Row.Symbol))continue;
                        var contract=markets[plan.Row.Symbol].Market.DatedDevelopment!.Contract;
                        // Previous registered studies preserve their original
                        // protective behavior. The distinct economic variant
                        // supplies matched, fully priced mature branch evidence.
                        var budget=Budget();var proposals=Proposals(plan,budget);
                        var review=NativeRemainingActionAuthority.Decide(ledger,budget,Loss(plan),Execution(plan),Commitment(plan),
                            contract.MinimumUnits,contract.VolumeStepUnits,proposals,CurrentBasis(),requireDependenceSupport:remainingProposalSource is not null);
                        var action=review.Decision;
                        NObserveProtection(plan,at,review,proposals.Any(p=>p.CommonTrajectories is not null||p.StrictEconomicComparisonRefused));
                        if(remainingProposalSource is not null)
                        {
                            Count(proposals.Any(p=>p.StrictEconomicComparisonRefused)?"ECONOMIC_REMAINING_STRICT_PRODUCER_REFUSED":
                                proposals.Length>0?"ECONOMIC_REMAINING_PROPOSALS_SUPPORTED":"ECONOMIC_REMAINING_PROPOSALS_UNSUPPORTED");
                            managementReceipts.Add(new{plan.Id,At=at,action.Action,action.Reason,action.ResidualUnits,
                                action.EconomicDominanceDemonstrated,action.ComparableSubsetSuperiority,action.ContractVolumeDomainComplete,
                                ProposalCount=proposals.Length,review.MonetaryStatus,review.MatchedScenarioSupport,review.DependenceGuardApplied,review.PairedComparisons});
                        }
                        if(remainingProposalSource is not null&&action.Action=="HOLD"&&review.MatchedScenarioSupport&&
                            action.ComparableSubsetSuperiority&&!action.ProtectiveActionRequired)
                            economicHoldThisClock.Add(plan.Id);
                        if(action.Action=="REDUCE")
                        {
                            var intent=NativeRemainingReductionExecution.Request(ledger,budget,Loss(plan),Execution(plan),
                                Commitment(plan),contract.MinimumUnits,contract.VolumeStepUnits,proposals,CurrentBasis(),fundingKnown,
                                mode+"/S"+cost+"/"+(++sequence),digest,requireDependenceSupport:true);
                            if(intent is null){Count("ECONOMIC_REDUCTION_REQUEST_UNSUPPORTED");
                                if(plan.StrictProtection is not null)Protective(plan,"STRICT_REDUCTION_REQUEST_PROTECTION");continue;}
                            plan.EconomicReduction=intent;plan.CloseRequestedAt=at;
                            Count("ECONOMIC_REDUCTION_REQUEST_NO_RELEASE");
                            ScheduleNativeFill(plan,at+1,Math.Min(intent.ExpiresAt,NextGrid(at)));
                            if(intent.ExpiresAt<last)agenda.Add(intent.ExpiresAt+1);
                            continue;
                        }
                        if(plan.StrictProtection is not null&&action.Action!="REDUCE")
                        {Protective(plan,"STRICT_REMAINING_PROTECTION");continue;}
                        if(action.Action!="CLOSE")continue;
                        bool economic=remainingProposalSource is not null&&action.ComparableSubsetSuperiority&&!action.ProtectiveActionRequired;
                        if(economic)
                        {
                            var intent=NativeRemainingCloseExecution.Request(ledger,budget,Loss(plan),Execution(plan),Commitment(plan),
                                contract.MinimumUnits,contract.VolumeStepUnits,proposals,CurrentBasis(),fundingKnown,
                                mode+"/S"+cost+"/"+(++sequence),digest);
                            if(intent is null){Count("ECONOMIC_CLOSE_REQUEST_UNSUPPORTED");
                                if(plan.StrictProtection is not null)Protective(plan,"STRICT_CLOSE_REQUEST_PROTECTION");continue;}
                            plan.EconomicClose=intent;
                            ScheduleNativeFill(plan,at+1,Math.Min(intent.ExpiresAt,NextGrid(at)));
                            if(intent.ExpiresAt<last)agenda.Add(intent.ExpiresAt+1);
                        }
                        else Event(at,"REQUEST_CLOSE",plan,new[]{exitMarks[plan.Row.Symbol]},reason:NativeActionTargets.ModelCloseRequestReason(action.Reason,nativeTape is not null));
                        plan.CloseRequestedAt=at;
                        Count(economic
                            ?"ECONOMIC_REMAINING_CLOSE_REQUEST":"EXECUTABILITY_PROTECTIVE_CLOSE_REQUEST");
                        managementReceipts.Add(new{plan.Id,At=at,action.Action,action.Reason,action.EconomicDominanceDemonstrated,
                            Execution=Execution(plan),Loss=Loss(plan),Budget=Budget().Headroom,plan.HeldPriceCostFloor});
                    }
                // Quote sampling and instruction latency are explicit. A
                // threshold crossing is not an intrabar SL/TP execution.
                foreach(var plan in plans.Values.Where(x=>onGrid&&x.OpenAt>0&&x.CloseRequestedAt==0).ToArray())
                {
                    if(!exitMarks.TryGetValue(plan.Row.Symbol,out var q))continue;
                    int side=plan.Row.Forecast.Geometry.Side;
                    decimal px=side>0?q.Bid:q.Ask;
                    string? closeReason=NativeActionTargets.CloseReason(side,px,plan.Stop,plan.Target,
                        plan.Row.Forecast.EndpointOnly,at,plan.Row.State.Origin+plan.Row.H*InfoHour+EurOffset);
                    if(closeReason is null||closeReason=="REGISTERED_DIAGNOSTIC_HORIZON"&&economicHoldThisClock.Contains(plan.Id))continue;
                    bool stop=closeReason=="OBSERVED_QUOTE_ADVERSE",target=closeReason=="OBSERVED_QUOTE_FAVORABLE";
                    closeReason=NativeActionTargets.ModelCloseRequestReason(closeReason,nativeTape is not null);
                    Event(at,"REQUEST_CLOSE",plan,new[]{q},reason:closeReason);
                    plan.CloseRequestedAt=at;Count(stop?"STOP_REQUEST":target?"TARGET_REQUEST":"DIAGNOSTIC_HORIZON_REQUEST");
                }
                // Revalidate all physical resources at a later actual source
                // quote. No use of future support when creating an open intent.
                foreach(var plan in plans.Values.Where(x=>onGrid&&x.OpenAt==0&&x.Row.At<at).OrderBy(x=>x.Row.At).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray())
                {
                    var r=plan.Row;long expires=r.State.Origin+r.H*InfoHour+EurOffset;
                    bool cancel=at>=expires;
                    string reason=cancel?"STALE_UNTRANSMITTED_OPEN":"";
                    if(!cancel&&marks.TryGetValue(r.Symbol,out var q))
                    {
                        var s=ledger.Summary(at);
                        decimal px=NativeExecutableEconomics.EntryPrice(q,r.Forecast.Geometry.Side,plan.PlannedSlip);
                        decimal immediate=-NativeExecutableEconomics.EstimateNet(q,q,r.Forecast.Geometry.Side,plan.Units,px,
                            r.Forecast.Geometry.Side>0?q.Bid:q.Ask,q.LiquidationSlippagePerSide??0m);
                        decimal adjusted=r.Forecast.DecisionValue-Math.Max(0m,immediate-(r.ImmediateCost??immediate));
                        decimal? equity=fundingKnown?s.LiquidationEquityEur:null;
                        decimal? fillPeak=BudgetPeak();
                        decimal? headroom=NativePortfolioLossBudget.ComputeHeadroom(equity,fillPeak,equity.HasValue,fillPeak.HasValue);
                        var fillBracket=NativeExecutableEconomics.Bracket(q,r.Forecast.Geometry.Side,plan.Units,plan.Stop,plan.Target,
                            plan.PlannedSlip,q.LiquidationSlippagePerSide??0m);
                        decimal fillReserve=Math.Max(r.Forecast.ObservedWorstLoss,fillBracket.RiskEur);
                        if(additionalPriceCostFloor is not null)
                            fillReserve=Math.Max(Math.Max(fillReserve,plan.ReservedRisk),additionalPriceCostFloor(r,q,plan.PlannedSlip,plan.Units,plan.Stop,cost)??0m);
                        bool geometryValid=r.Forecast.Geometry.Side*(px-plan.Stop)>0m&&
                            r.Forecast.Geometry.Side*(plan.Target-px)>0m&&fillBracket.RiskEur>0m;
                        decimal risk=plans.Values.Where(x=>x.Id!=plan.Id).Sum(x=>x.ExposureReserve)+fillReserve;
                        decimal pending=PendingMargin(marks,plan.Id),fee=NativeFundedLedger.Fee(q,plan.Units,r.Forecast.Geometry.Side);
                        if(currentLiquidationRisk&&RiskReady()&&risk>=headroom&&
                            plans.Values.Where(x=>x.Id!=plan.Id).Sum(x=>x.LegacyExposureReserve)+fillReserve<headroom)
                            Count("CURRENT_LIQUIDATION_RESERVE_FILL_PREVENTED");
                        if(currentLiquidationRisk&&!RiskReady())Count("CURRENT_LIQUIDATION_UNKNOWN_FILL_BLOCKED");
                        if(!headroom.HasValue)Count("COMMON_LIQUIDATION_OR_HISTORICAL_PEAK_UNKNOWN_FILL_BLOCKED");
                        bool feasible=RiskReady()&&VolumeSupported(r,q,plan.Units)&&NEligible(markets[r.Symbol],r.Forecast.Geometry.Side)&&geometryValid&&equity is >0m&&s.FreeMarginEur.HasValue&&s.MaximumSampledDrawdown<.30m&&
                            risk<headroom&&plan.Units*q.MarginPerUnit+fee<s.FreeMarginEur.Value-pending&&
                            (NPricePolicy(mode)||adjusted>0m)&&(!executionControl||Control(plan,true,fillReserve).Eligible);
                        if(moneyAudit)moneyChecks.Add(new{Kind="FILL",At=at,ModelId=plan.Id,r.Symbol,Side=r.Forecast.Geometry.Side,
                            Origin=r.State.Origin,DecisionAt=r.At,Horizon=r.H,plan.Units,Accepted=feasible,
                            EquityEur=equity,PeakEur=fillPeak,HeadroomEur=headroom,FreeMarginEur=s.FreeMarginEur,PendingMarginEur=pending,
                            TotalRiskEur=risk,ReserveEur=fillReserve,PriorReserveEur=plan.ReservedRisk,MarginEur=plan.Units*q.MarginPerUnit,
                            ImmediateCostEur=immediate,FeeEur=fee,AdjustedUtilityEur=adjusted,s.MaximumSampledDrawdown,
                            GeometryValid=geometryValid,FundingKnown=fundingKnown,CurrentRiskKnown=RiskReady(),
                            NativeControlPassedIfAccepted=feasible});
                        if(feasible)
                        {
                            Event(at,"OPEN_FILL",plan,new[]{q},px,fee,reason:"LATER_AUTHENTIC_QUOTE_CONDITIONAL_MODEL_FILL");
                            plan.ReservedRisk=fillReserve;plan.OpenAt=at;plan.FundingThrough=at;Count("OPEN_FILL_REVALIDATED");
                            RefreshCurrentRisk(plan);

                            fills.Add(new{plan.Id,Kind="OPEN_FILL",At=at,Price=px,Side=r.Forecast.Geometry.Side,plan.Units,
                                plan.Stop,plan.Target,plan.ReservedRisk,RequestedAt=r.At,Quote=q});
                        }
                        else{cancel=true;reason="FILL_REVALIDATION_DECLINED";}
                    }
                    if(cancel)
                    {
                        Event(at,"MODEL_OPEN_INTENT_EXPIRED",plan,Array.Empty<LedgerQuote>(),
                            reason:"MODEL_UNTRANSMITTED_OPEN_FUNDED_FILL_REJECTED");
                        plans.Remove(plan.Id);Count(reason);
                    }
                }
                var summary=ledger.Summary(at);
                if(!fundingKnown||summary.LiquidationEquityEur is null)unknownEquityClocks++;
                if(candidates.TryGetValue(at,out var offered))
                {
                    var ordered=offered.OrderByDescending(r=>diagnosticOrdering is not null?diagnosticOrdering(r):NPricePolicy(mode)?r.Forecast.Geometry.PredictedMean/r.Forecast.Geometry.ExpectedBars:
                        mode.Contains("_UTILITY_RISK",StringComparison.Ordinal)?r.Forecast.DecisionValue/r.Forecast.ExpectedCapitalHours!.Value:
                        mode.StartsWith("NET_PRODUCTIVITY",StringComparison.Ordinal)?r.Forecast.DecisionValue/((r.Margin!.Value+r.Forecast.ObservedWorstLoss)*r.Forecast.Geometry.ExpectedBars):r.Forecast.DecisionValue)
                        .ThenBy(r=>r.Symbol,StringComparer.Ordinal).ThenBy(r=>r.H).ThenBy(r=>r.ProposedUnits).ThenBy(r=>r.Forecast.Geometry.Risk).ThenBy(r=>r.Forecast.Geometry.Target).ToArray();
                    Count("CLOCK_WITH_COMPETING_OPPORTUNITIES");
                    HashSet<NRow>? jointSelected=null;
                    Dictionary<NRow,string>? preflight=null;
                    string AlternativeId(NRow x)=>NativeActionTargets.Hash(new {x.At,x.Symbol,x.H,x.Model,x.Phase,x.ProposedUnits,
                        x.ScenarioCost,x.VolumeEvidenceIdentity,x.Forecast,x.State.Origin,x.State.Anchor,x.State.Scale});
                    if(combinedSearchWidth is int width)
                    {
                        if(!executionControl||width<1)throw new InvalidDataException("COMBINED_ALLOCATION_SCOPE");
                        var choices=new List<(NRow Row,NPlan Plan,decimal MarginCost)>();
                        preflight=new Dictionary<NRow,string>();
                        if(ordered.Select(AlternativeId).Distinct(StringComparer.Ordinal).Count()!=ordered.Length)
                            throw new InvalidDataException("COMBINED_ALTERNATIVE_IDENTITY_COLLISION");
                        alternativeRoster+=ordered.Length;
                        decimal pendingBase=PendingMargin(marks);
                        var budget=Budget();
                        decimal? free=summary.FreeMarginEur is decimal fm?fm-pendingBase:null;
                        decimal? headroom=budget.Headroom;
                        if(fundingKnown&&RiskReady()&&free is >0m&&headroom>0m&&summary.MaximumSampledDrawdown<.30m)
                        {
                            foreach(var r in ordered)
                            {
                                string? refusal=r.Forecast.DecisionValue<=0m?"NONPOSITIVE_DECISION_VALUE":
                                    combinedRequireOccupancy&&r.Forecast.ExpectedCapitalHours is not >0m?"OCCUPANCY_UNSUPPORTED":
                                    !NEligible(markets[r.Symbol],r.Forecast.Geometry.Side)?"DIRECTION_NOT_ELIGIBLE":
                                    plans.Values.Any(p=>p.Row.Symbol==r.Symbol)?"HELD_OR_PENDING_SYMBOL_ALREADY_EXPOSED":null;
                                if(refusal is not null){preflight.Add(r,refusal);continue;}
                                if(!marks.TryGetValue(r.Symbol,out var mark)){preflight.Add(r,"CURRENT_MONETARY_FRAME_UNKNOWN");continue;}
                                if(!VolumeSupported(r,mark,Units(r))){preflight.Add(r,"EXACT_VOLUME_MARGIN_UNSUPPORTED");continue;}
                                if(r.Margin is not >0m){preflight.Add(r,"MARGIN_UNSUPPORTED");continue;}
                                decimal reserve=r.ReservedRisk;
                                if(additionalPriceCostFloor is not null)
                                {
                                    var g=r.Forecast.Geometry;
                                    decimal stop=r.State.Anchor-g.Side*g.Risk*r.State.Scale;
                                    reserve=Math.Max(reserve,additionalPriceCostFloor(r,mark,mark.LiquidationSlippagePerSide??0m,Units(r),stop,cost)??0m);
                                }
                                decimal mc=r.Margin.Value+Math.Max(0m,r.ImmediateCost??0m);
                                var p=new NPlan{Row=r,Id=mode+"/S"+cost+"/"+r.At+"/"+r.Symbol+"/H"+r.H,
                                    Units=Units(r),ReservedRisk=reserve};
                                string? denied=reserve<=0m?"NONPOSITIVE_RESERVE":mc>=free.Value?"MARGIN_CAPACITY":
                                    plans.Values.Sum(x=>x.ExposureReserve)+reserve>=headroom?"RISK_HEADROOM":null;
                                if(denied is null){var guard=Control(p,false);if(!guard.Eligible)denied=guard.Reason;}
                                if(denied is not null){preflight.Add(r,denied);continue;}
                                preflight.Add(r,"INDIVIDUALLY_FEASIBLE");
                                choices.Add((r,p,mc));
                            }
                        }
                        else
                        {
                            string denied=!fundingKnown?"FUNDING_UNKNOWN":!RiskReady()?"CURRENT_LIQUIDATION_RISK_UNKNOWN":
                                !budget.PeakSupported?"COMMON_HISTORICAL_PEAK_UNKNOWN":
                                !headroom.HasValue?"COMMON_LIQUIDATION_RISK_BUDGET_UNKNOWN":
                                free is not >0m?"FREE_MARGIN_UNAVAILABLE":headroom<=0m?"RISK_HEADROOM_UNAVAILABLE":"SAMPLED_DRAWDOWN_LIMIT";
                            foreach(var r in ordered)preflight.Add(r,denied);
                        }
                        if(preflight.Count!=ordered.Length||preflight.Values.Count(x=>x=="INDIVIDUALLY_FEASIBLE")!=choices.Count)
                            throw new InvalidDataException("COMBINED_ALTERNATIVE_PREFLIGHT_ROSTER");
                        bool Fits((NRow Row,NPlan Plan,decimal MarginCost) item,IReadOnlyList<(NRow Row,NPlan Plan,decimal MarginCost)> prefix)
                        {
                            if(free is not decimal capacity||headroom is not decimal room||prefix.Sum(x=>x.MarginCost)+item.MarginCost>=capacity||
                                plans.Values.Sum(x=>x.ExposureReserve)+prefix.Sum(x=>x.Plan.ExposureReserve)+item.Plan.ExposureReserve>=room)return false;
                            var preview=budget with {HeldAndPending=budget.HeldAndPending.Concat(prefix.Select(x=>Loss(x.Plan))).ToArray()};
                            return NativeExecutionExposureControl.Underwrite(preview,Loss(item.Plan),Execution(item.Plan),Commitment(item.Plan)).Eligible;
                        }
                        var choice=NativeResourceFrontier.Search(choices,x=>x.Row.Symbol,x=>x.Row.Forecast.DecisionValue,
                            x=>x.MarginCost,x=>x.Plan.ExposureReserve,Fits,width,capitalHours:combinedRequireOccupancy?x=>x.Row.Forecast.ExpectedCapitalHours!.Value:null);
                        var frontierBounds=NativeResourceFrontier.Certify(choices,x=>x.Row.Symbol,x=>x.Row.Forecast.DecisionValue,Fits,choice,128);
                        jointSelected=choice.Items.Select(x=>x.Row).ToHashSet();
                        allocationReceipts.Add(new{At=at,Offered=ordered.Length,IndividuallyFeasible=choices.Count,
                            Selected=choice.Items.Select(x=>new{x.Row.Symbol,x.Row.H,x.Row.ProposedUnits,x.Row.Forecast.DecisionValue,
                                x.Row.Forecast.ExpectedCapitalHours,x.Plan.ReservedRisk,x.MarginCost,
                                AlternativeWithoutSymbolEur=choice.AlternativeWithoutSymbolEur[x.Row.Symbol],
                                MarginalRetainedFrontierValueEur=choice.ValueEur-choice.AlternativeWithoutSymbolEur[x.Row.Symbol],
                                ConditionalAdditiveBounds=frontierBounds.Exclusions[x.Row.Symbol]}),
                            choice.ValueEur,choice.MarginEur,choice.RiskProxyEur,choice.ExploredStates,SearchWidth=width,
                            CommonConditionalAdditiveBounds=frontierBounds.Common,frontierBounds.OracleStateBudget,
                            ConditionalAdditiveValueProxy=true,DependenceValueCertified=false,GlobalOptimumCertified=false});
                        ordered=choice.Items.Select(x=>x.Row).Concat(ordered.Where(x=>!jointSelected.Contains(x))).ToArray();
                    }
                    int rank=0;
                    foreach(var r in ordered)
                    {
                        rank++;
                        var allocationBefore=ledger.Summary(at);
                        decimal pendingBefore=PendingMargin(marks),riskBefore=plans.Values.Sum(x=>x.ExposureReserve);
                        decimal? admissionPeak=BudgetPeak();
                        var peakEvidenceBefore=ledger.ModelPeakEvidence(at,fundingKnown);
                        decimal? admissionHeadroom=NativePortfolioLossBudget.ComputeHeadroom(
                            fundingKnown?allocationBefore.LiquidationEquityEur:null,admissionPeak,
                            fundingKnown&&allocationBefore.LiquidationEquityEur.HasValue,admissionPeak.HasValue);
                        string why="CONDITIONAL_ADMITTED";bool admit=true;
                        decimal proposedReserve=r.ReservedRisk;
                        if(additionalPriceCostFloor is not null&&marks.TryGetValue(r.Symbol,out var reserveMark)&&
                            (r.ProposedUnits is null||!plans.Values.Any(x=>x.Row.Symbol==r.Symbol)&&VolumeSupported(r,reserveMark,Units(r))))
                        {
                            var geometry=r.Forecast.Geometry;
                            decimal units=Units(r);
                            decimal stop=r.State.Anchor-geometry.Side*geometry.Risk*r.State.Scale;
                            proposedReserve=Math.Max(proposedReserve,additionalPriceCostFloor(r,reserveMark,reserveMark.LiquidationSlippagePerSide??0m,units,stop,cost)??0m);
                        }
                        if(!NEligible(markets[r.Symbol],r.Forecast.Geometry.Side)){admit=false;why="DIRECTION_NOT_ELIGIBLE";}
                        else if(plans.Values.Any(x=>x.Row.Symbol==r.Symbol)){admit=false;why="HELD_OR_PENDING_SYMBOL_ALREADY_EXPOSED";}
                        else if(!fundingKnown||summary.LiquidationEquityEur is null||summary.FreeMarginEur is null)
                        {admit=false;why="COMMON_CURRENT_EQUITY_OR_FUNDING_UNKNOWN";}
                        else if(!RiskReady()){admit=false;why="CURRENT_LIQUIDATION_RISK_UNKNOWN_BLOCKED";}
                        else if(!marks.TryGetValue(r.Symbol,out var ignored)){admit=false;why="CURRENT_MONETARY_FRAME_UNKNOWN";}
                        else if(!VolumeSupported(r,ignored,Units(r))){admit=false;why="EXACT_VOLUME_MARGIN_UNSUPPORTED";}
                        else
                        {
                            decimal pending=PendingMargin(marks);
                            if(admissionHeadroom is not decimal headroom)
                            {admit=false;why=admissionPeak.HasValue?"COMMON_LIQUIDATION_RISK_BUDGET_UNKNOWN":"COMMON_HISTORICAL_PEAK_UNKNOWN";}
                            else if(summary.MaximumSampledDrawdown>=.30m||plans.Values.Sum(x=>x.ExposureReserve)+proposedReserve>=headroom)
                            {
                                admit=false;why="COMMON_SAMPLED_DRAWDOWN_OR_EMPIRICAL_RISK_BUFFER";
                                if(currentLiquidationRisk&&summary.MaximumSampledDrawdown<.30m&&
                                    plans.Values.Sum(x=>x.LegacyExposureReserve)+proposedReserve<headroom)
                                    Count("CURRENT_LIQUIDATION_RESERVE_ADMISSION_PREVENTED");
                            }
                            else if(r.Margin!.Value+(r.ImmediateCost??0m)>=summary.FreeMarginEur.Value-pending)
                            {admit=false;why="COMMON_FREE_MARGIN_WITH_PENDING_INSUFFICIENT";}
                        }

                        if(admit&&jointSelected is not null&&!jointSelected.Contains(r))
                        {admit=false;why="WAIT_COMBINED_ALLOCATION_ALTERNATIVE";}

                        if(admit&&executionControl)
                        {
                            var planned=new NPlan{Row=r,Id=mode+"/S"+cost+"/"+r.At+"/"+r.Symbol+"/H"+r.H,
                                Units=Units(r),
                                ReservedRisk=proposedReserve};
                            var guarded=Control(planned,false);
                            if(!guarded.Eligible){admit=false;why=guarded.Reason;}
                        }
                        if(admit)
                        {
                            var q=marks[r.Symbol];var g=r.Forecast.Geometry;
                            var plan=new NPlan{Row=r,Id=mode+"/S"+cost+"/"+r.At+"/"+r.Symbol+"/H"+r.H,
                                Units=Units(r),
                                PlannedSlip=q.LiquidationSlippagePerSide??0m,ReservedRisk=proposedReserve,
                                Stop=r.State.Anchor-g.Side*g.Risk*r.State.Scale,Target=r.State.Anchor+g.Side*g.Target*r.State.Scale};
                            Event(at,"REQUEST_OPEN",plan,new[]{q},reason:"NATIVE_CONDITIONAL_SELECTION");
                            plans.Add(plan.Id,plan);Count("REQUEST_OPEN");
                        }
                        else Count(why);
                        if(preflight is not null)
                        {
                            var g=r.Forecast.Geometry;
                            allocationAlternativeReceipts.Add(new{Identity=AlternativeId(r),r.At,r.Symbol,r.H,r.Model,r.Phase,
                                g.Side,g.Risk,g.Target,r.State.Anchor,r.State.Scale,Units=Units(r),r.ProposedUnits,r.ScenarioCost,
                                r.VolumeEvidenceIdentity,r.Forecast.ConditionalDistributionIdentity,r.Forecast.LatestEvidenceAt,
                                r.Forecast.DecisionValue,r.Forecast.Gross,r.Forecast.Net,r.Forecast.ExpectedCapitalHours,r.Margin,
                                OriginalReserve=r.ReservedRisk,AdmissionReserve=proposedReserve,Preflight=preflight[r],
                                FrontierSelected=jointSelected!.Contains(r),AdmissionRank=rank,Admitted=admit,AdmissionReason=why,
                                FreeMarginBefore=allocationBefore.FreeMarginEur,PendingMarginBefore=pendingBefore,RiskBefore=riskBefore});
                        }
                        if(moneyAudit)moneyChecks.Add(new{Kind="ADMISSION",At=at,
                            ModelId=mode+"/S"+cost+"/"+r.At+"/"+r.Symbol+"/H"+r.H,r.Symbol,Side=r.Forecast.Geometry.Side,
                            Origin=r.State.Origin,DecisionAt=r.At,Horizon=r.H,Units=Units(r),Accepted=admit,Reason=why,
                            EquityEur=fundingKnown?allocationBefore.LiquidationEquityEur:null,PeakEur=admissionPeak,HeadroomEur=admissionHeadroom,
                            FreeMarginEur=allocationBefore.FreeMarginEur,PendingMarginEur=pendingBefore,TotalRiskEur=riskBefore+proposedReserve,
                            ReserveEur=proposedReserve,MarginEur=r.Margin,ImmediateCostEur=r.ImmediateCost??0m,
                            AdjustedUtilityEur=r.Forecast.DecisionValue,allocationBefore.MaximumSampledDrawdown,FundingKnown=fundingKnown,
                            Rank=rank,ConcurrentOffered=ordered.Length,NativeControlPassedIfAccepted=admit});
                        decisions.Add(new{r.At,r.Symbol,r.H,Admitted=admit,Reason=why,ExpectedNet=r.Forecast.Net,
                            r.Margin,ReservedRisk=proposedReserve,Rank=rank,ConcurrentOffered=ordered.Length,
                            ProposedUnits=r.ProposedUnits,ScenarioCost=r.ScenarioCost,VolumeEvidenceIdentity=r.VolumeEvidenceIdentity,
                            FreeMarginBefore=allocationBefore.FreeMarginEur,ConditionalEquityBefore=fundingKnown?allocationBefore.LiquidationEquityEur:null,
                            PendingMarginBefore=pendingBefore,RiskBefore=riskBefore,RiskBudgetPeakBefore=admissionPeak,
                            RiskHeadroomBefore=admissionHeadroom,PeakEvidenceBefore=peakEvidenceBefore,
                            ExistingHeld=plans.Values.Count(x=>x.OpenAt>0),ExistingPending=plans.Values.Count(x=>x.OpenAt==0)});
                    }
                }
                if(nativeTape is not null&&onGrid)
                {
                    long next=NextGrid(at);
                    foreach(var p in plans.Values.Where(p=>p.OpenAt>0&&!p.Row.Forecast.EndpointOnly))
                    {
                        if(activeHeldProtection)
                        {
                            if(p.ProtectiveClose)ScheduleNativeFill(p,at+1,next);
                            foreach(long stamp in nativeTape.RiskSurveillanceClocks(p.Row.Symbol,at+1,next-1))
                            {
                                if(!riskClocks.TryGetValue(stamp,out var ids))riskClocks.Add(stamp,ids=new());
                                ids.Add(p.Id);agenda.Add(stamp);
                            }
                        }
                        if(p.NativeStop){ScheduleNativeFill(p,at+1,next);continue;}
                        var observed=nativeTape.FirstSideThreshold(p.Row.Symbol,p.Row.Forecast.Geometry.Side>0,
                            p.Row.Forecast.Geometry.Side>0,p.Stop,at+1,next);
                        if(observed is null)continue;
                        if(!triggers.TryGetValue(observed.At,out var list))triggers.Add(observed.At,list=new());
                        list.Add((p.Id,observed));agenda.Add(observed.At);
                    }
                }
                fundingKnown=NFundingReady(plans.Values,fundingDebts.Count,at);
                ledger.FinalizeModelClock(at,fundingKnown);
                summary=ledger.Summary(at);
                var peakReceipt=ledger.ModelPeakEvidence(at,fundingKnown);
                if(conditionalObservedPeak&&summary.LiquidationEquityEur is null&&!peakReceipt.UnboundedExposedInterval)
                    Count("MISSING_POINT_PRESERVED_WITH_OBSERVED_QUOTE_ENVELOPE");
                if(conditionalObservedPeak&&peakReceipt.MissingSampledHistory&&peakReceipt.DemonstrableContinuousUpperEur.HasValue)
                    Count("OBSERVED_PEAK_UPPER_SUPPORTED_WITH_INCOMPLETE_SAMPLES");
                if(moneyAudit)
                {
                    if(Math.Abs(summary.CashEur-auditCash)>.000000001m)throw new InvalidDataException("MONEY_AUDIT_UNRECORDED_CASH");
                    var auditHeld=ledger.PositionSnapshot().Select(p=>
                    {
                        var plan=plans[p.Id];var c=markets[p.Symbol].Market.DatedDevelopment!.Contract;
                        var m=ledger.RemainingMoneyState(p.Id,at,c.MinimumUnits,c.VolumeStepUnits);
                        decimal? movement=null,fee=null,margin=null;
                        string status="SUPPORTED";
                        if(m is not null)
                        {
                            var q=m.CurrentMark;
                            decimal exit=NativeExecutableEconomics.ExitPrice(p.Side>0?q.Bid:q.Ask,p.Side,q.LiquidationSlippagePerSide??p.SlippagePerSide);
                            movement=NativeFundedLedger.ConvertQuote(q,p.Side*p.Units*(exit-p.EntryPrice!.Value));
                            fee=NativeFundedLedger.Fee(q,p.Units,-p.Side);
                            margin=p.Units*Math.Max(p.MarginPerUnit,q.MarginPerUnit);
                        }
                        else
                        {
                            _=SCurrent(evidence,nativeTape,markets[p.Symbol],at,cost,p.Side,out status,valuationOnly:true);
                            if(status=="SUPPORTED")status="LEDGER_MARK_NOT_COMMITTED";
                        }
                        return new{ModelId=p.Id,p.Symbol,p.Side,p.Units,p.EntryAt,Origin=plan.Row.State.Origin,
                            DecisionAt=plan.Row.At,Horizon=plan.Row.H,plan.CloseRequestedAt,plan.FundingThrough,
                            p.EntryFeeRemaining,p.EntryConversionRemaining,p.FinancingRemaining,
                            BookedLateFundingAllocatedToHeld=m?.BookedLateFundingAllocatedToHeld,
                            ConvertedFloatingMovementEur=movement,ExitFeeEur=fee,MarginEur=margin,MarkStatus=status,
                            RiskReservedEur=plan.ExposureReserve,OriginalReserveEur=plan.ReservedRisk};
                    }).ToArray();
                    var auditPending=plans.Values.Where(p=>p.OpenAt==0).Select(p=>new{ModelId=p.Id,p.Row.Symbol,
                        Side=p.Row.Forecast.Geometry.Side,p.Units,Origin=p.Row.State.Origin,DecisionAt=p.Row.At,Horizon=p.Row.H,
                        MarginEur=marks.TryGetValue(p.Row.Symbol,out var q)?p.Units*q.MarginPerUnit:p.Row.Margin??0m,
                        RiskReservedEur=p.ExposureReserve,OriginalReserveEur=p.ReservedRisk}).ToArray();
                    if(auditHeld.Length!=summary.OpenPositions||
                        !auditPending.Select(x=>x.ModelId).Order(StringComparer.Ordinal).SequenceEqual(
                            ledger.PendingSnapshot().Where(x=>x.Kind=="REQUEST_OPEN").Select(x=>x.PositionId).Order(StringComparer.Ordinal)))
                        throw new InvalidDataException("MONEY_AUDIT_EXPOSURE_ROSTER");
                    if(summary.LiquidationEquityEur is decimal eq&&
                        (auditHeld.Any(x=>x.ConvertedFloatingMovementEur is null||x.ExitFeeEur is null)||
                         Math.Abs(eq-summary.CashEur-auditHeld.Sum(x=>x.ConvertedFloatingMovementEur!.Value-x.ExitFeeEur!.Value))>.000000001m))
                        throw new InvalidDataException("MONEY_AUDIT_EQUITY_IDENTITY");
                    if(summary.UsedMarginEur is decimal usedMargin&&
                        (auditHeld.Any(x=>x.MarginEur is null)||Math.Abs(usedMargin-auditHeld.Sum(x=>x.MarginEur!.Value))>.000000001m))
                        throw new InvalidDataException("MONEY_AUDIT_MARGIN_IDENTITY");
                    var bound=intervalPeak is null?null:new{intervalPeak.From,intervalPeak.Through,intervalPeak.PreviousBookHash,
                        intervalPeak.CashAtStartEur,intervalPeak.PositiveFundingUpperEur,intervalPeak.PositiveFloatingUpperEur,
                        intervalPeak.EquityUpperEur,intervalPeak.EvidenceIdentity,
                        Positions=intervalPeak.Positions.Select(w=>new{ModelId=w.PositionId,w.Symbol,w.Side,w.Units,
                            PositiveFloatingUpperEur=Math.Max(0m,w.Side*w.Units*(w.FavorableQuotePrice-w.EntryPrice))*w.PositiveQuoteToEurUpper,
                            w.PositiveFundingUpperEur,w.SourceIdentity}).ToArray()};
                    moneyClocks.Add(new{At=at,summary.CashEur,summary.ClosedNetEur,ConditionalEquityEur=fundingKnown?summary.LiquidationEquityEur:null,
                        LedgerEquityBeforeFundingGateEur=summary.LiquidationEquityEur,summary.UsedMarginEur,summary.FreeMarginEur,
                        PendingMarginEur=PendingMargin(marks),RiskReservedEur=plans.Values.Sum(x=>x.ExposureReserve),
                        Held=auditHeld,Pending=auditPending,FundingDebts=fundingDebts.Values.Select(d=>new{ModelId=d.Plan.Id,d.Plan.OpenAt,d.ClosedAt,d.Plan.FundingThrough,d.Plan.BookedFunding}).ToArray(),
                        FundingKnown=fundingKnown,summary.ObservedPeakEur,summary.MaximumSampledDrawdown,
                        PeakEvidence=peakReceipt,ConditionalIntervalPeak=bound,summary.EventChainHash,
                        RetainedUnderwritingPeakFloorEur=ledger.RetainedUnderwritingPeakFloorEur,
                        RiskBudgetPeakEur=ledger.ModelRiskBudgetPeak(at,fundingKnown,continuousUpperRequired)});
                }
                curve.Add(new{At=at,summary.CashEur,ConditionalEquityEur=fundingKnown?summary.LiquidationEquityEur:null,
                    summary.UsedMarginEur,PendingMargin=PendingMargin(marks),RiskReserved=plans.Values.Sum(x=>x.ExposureReserve),
                    Held=plans.Values.Count(x=>x.OpenAt>0),Pending=plans.Values.Count(x=>x.OpenAt==0),
                    FundingKnown=fundingKnown,summary.MaximumSampledDrawdown,PeakEvidence=peakReceipt,ConditionalIntervalPeak=intervalPeak,
                    RetainedUnderwritingPeakFloorEur=ledger.RetainedUnderwritingPeakFloorEur,
                    RiskBudgetPeakEur=ledger.ModelRiskBudgetPeak(at,fundingKnown,continuousUpperRequired)});
            }
            var end=ledger.Summary(last);
            bool finalFundingKnown=fundingDebts.Count==0&&plans.Values.All(x=>x.OpenAt==0||x.FundingThrough==last);
            if(!finalFundingKnown)end=end with {LiquidationEquityEur=null,FreeMarginEur=null};
            var fragments=ledger.ClosedFragments().Select(f=>{
                var reconciled=ledger.ReconciledFragments(f.PositionId,last).Single(r=>r.Original==f);
                return f with {FinancingEur=f.FinancingEur-reconciled.SignedLateFundingEur,NetEur=reconciled.NetEur};
            }).ToArray();

            var segmentResults=segmentReceipts.Select(s=>{
                var f=ledger.ReconciledFragments(s.PositionId,last).Single(x=>x.Original.ClosedAt==s.Through&&x.Original.Units==s.ClosedUnits);
                return NativeExposureSegmentAccounting.Reconcile(s,f,s.FundingKnownAtFill||!fundingDebts.ContainsKey(s.PositionId));
            }).ToArray();
            if(segmentResults.Length!=fragments.Length)throw new InvalidDataException("SEGMENT_FRAGMENT_ROSTER");
            string details="book-"+mode+"-S"+cost+".json";
            File.WriteAllBytes(Path.Combine(outputDirectory,details),JsonSerializer.SerializeToUtf8Bytes(new{
                Policy=mode,Cost=cost,Curve=curve,Decisions=decisions,Closed=fragments,Fills=fills,NativeProtectionReceipts=nativeReceipts,NativeManagementReceipts=managementReceipts,HeldValuationRecoveries=valuationRecoveries,ExecutionControlEnabled=executionControl,
                FundingDebts=fundingDebts.Values.Select(d=>new{d.Plan.Id,d.Plan.OpenAt,d.ClosedAt,d.Plan.FundingThrough,d.Plan.BookedFunding}),
                FundingReconciliationReceipts=fundingReceipts,ExposureSegments=segmentResults,
                ConditionalObservedPeakBoundEnabled=conditionalObservedPeak,
                Unresolved=plans.Values.Select(x=>new{x.Id,x.Row.Symbol,x.Row.H,x.OpenAt,x.CloseRequestedAt,x.FundingThrough})},Json));
            if(combinedSearchWidth.HasValue)File.WriteAllBytes(Path.Combine(outputDirectory,"allocation-"+mode+"-S"+cost+".json"),
                JsonSerializer.SerializeToUtf8Bytes(allocationReceipts,Json));
            if(combinedSearchWidth.HasValue)
            {
                if(alternativeRoster!=allocationAlternativeReceipts.Count)throw new InvalidDataException("COMBINED_ALTERNATIVE_FINAL_ROSTER");
                XWriteShards(outputDirectory,"allocation-alternatives-"+mode+"-S"+cost,allocationAlternativeReceipts);
            }
            var policyReceipt=new{Policy=mode,Cost=cost,InitialCapitalEur=OwnerRiskAuthority.InitialCapitalEur,Summary=end,DetailsFile=details,
                ClosedGross=fragments.Sum(x=>x.GrossEur),ClosedSpread=fragments.Sum(x=>x.SpreadEur??0m),
                ClosedSlippage=fragments.Sum(x=>x.SlippageEur??0m),ClosedConversion=fragments.Sum(x=>x.ConversionEur??0m),
                ClosedCommission=fragments.Sum(x=>x.CommissionsEur),ClosedFundingDebit=fragments.Sum(x=>x.FinancingEur),
                ClosedNet=fragments.Sum(x=>x.NetEur),
                FullyReconciledClosedNet=finalFundingKnown?(decimal?)fragments.Sum(x=>x.NetEur):null,
                FullyReconciledCash=finalFundingKnown?(decimal?)end.CashEur:null,
                CashAndClosedNetArePartialWhenFundingUnknown=true,FinalFundingKnown=finalFundingKnown,
                UnresolvedClosedFunding=fundingDebts.Count,GlobalFundingBlocksExposureReduction=false,SeparateAuthenticFundingEvidence=fundingEvidence is not null,
                ObservedIsoWeeks=clocks.GroupBy(t=>Week(t)).Select(g=>new{Week=g.Key,
                    CompleteCalendarSpan=g.Max()-g.Min()>=6*InfoDay,
                    RoundTrips=fragments.Count(f=>f.CompletesRoundTrip&&Week(f.ClosedAt)==g.Key),
                    Gross=fragments.Where(f=>Week(f.ClosedAt)==g.Key).Sum(f=>f.GrossEur),
                    Net=fragments.Where(f=>Week(f.ClosedAt)==g.Key).Sum(f=>f.NetEur),
                    Meets21WithoutForcing=fragments.Count(f=>f.CompletesRoundTrip&&Week(f.ClosedAt)==g.Key)>=OwnerRiskAuthority.MinimumSystemRoundTripsPerEligibleWeek,
                    CoverageAndIndependentQualificationCertified=false}),
                MarginEurHours=marginHours,RiskEurHours=riskHours,PendingMarginEurHours=pendingHours,
                NetPerMarginEurHour=marginHours==0m||unknownEquityClocks>0||end.OpenPositions>0||end.PendingIntents>0?
                    (decimal?)null:fragments.Sum(x=>x.NetEur)/marginHours,
                ObservedClosedNetPerKnownMarginEurHour=marginHours==0m?(decimal?)null:fragments.Sum(x=>x.NetEur)/marginHours,
                CapitalTimeDenominatorComplete=unknownEquityClocks==0&&end.OpenPositions==0&&end.PendingIntents==0,
                UnknownEquityClocks=unknownEquityClocks,UnknownFundingClocks=unknownFundingClocks,
                RiskOverrunCount=segmentResults.Count(x=>x.FinalOverrunEur>0m),RiskOverrunEur=segmentResults.Sum(x=>x.FinalOverrunEur??0m),
                RiskOverrunAtFillCount=segmentResults.Count(x=>x.OverrunAtFillEur>0m),RiskOverrunAtFillEur=segmentResults.Sum(x=>x.OverrunAtFillEur??0m),
                RiskOverrunFinalUnknownSegments=segmentResults.Count(x=>x.FinalOverrunEur is null),RiskOverrunAtFillUnknownSegments=segmentResults.Count(x=>x.OverrunAtFillEur is null),
                RiskOverrunFinalPopulationComplete=segmentResults.All(x=>x.FinalOverrunEur.HasValue),Counts=counts,
                Unresolved=plans.Values.Select(x=>new{x.Id,x.Row.Symbol,x.Row.H,x.OpenAt,x.CloseRequestedAt,x.FundingThrough}),
                SingleCashHeldPendingLedger=true,FutureSupportUsedForAdmission=false,FinancingUnknownNeverZero=true,
                DiagnosticQuotePolicyOnly=true,ConservedNativeStopEventsEnabled=nativeTape is not null,
                NativeStopDoesNotAssumeExactFill=true,InformationFrequencyUnchanged=true,RealStopOrTargetExecutionCertified=false,
                EmpiricalLossReserveNotGuaranteedBound=true,CurrentLiquidationReserveGuardEnabled=currentLiquidationRisk,
                CurrentLiquidationReserveUsesObservedPeakOnly=!continuousUpperRequired,FinalizedClockSampling=true,
                ConditionalObservedPeakBoundEnabled=conditionalObservedPeak,
                ContinuousPeakUpperRequiredForRiskBudget=continuousUpperRequired,
                PeakUpperScope=continuousUpperRequired?"CONDITIONAL_SOURCE_OBSERVED_QUOTE_PROCESS_MODEL_ONLY":null,
                ContinuousPeakUpperRequiredForEconomicRemaining=remainingProposalSource is not null,FullFutureFundingRiskCertified=false,
                ActiveHeldProtectionEnabled=activeHeldProtection,InterGridObservedExtremaAndMinuteClocks=activeHeldProtection,ContinuousTickRiskCertified=false,
                ExecutionControlEnabled=executionControl,ExecutionProfileUsesOnlyPastRawQuoteSupport=executionControl,OfficialHistoricalCalendarCertified=false,ContinuousDrawdownCertified=false,
                EconomicRemainingEvidenceEnabled=remainingProposalSource is not null,
                Hard21Forced=false,IndependentConfirmation=false,Orders=0,CloudActivated=false};
            result.Add(policyReceipt);
            if(moneyAudit)
            {
                string key=mode+"-S"+cost;
                XWriteShards(outputDirectory,"money-audit-events-"+key,moneyEvents);
                XWriteShards(outputDirectory,"money-audit-clocks-"+key,moneyClocks);
                XWriteShards(outputDirectory,"money-audit-checks-"+key,moneyChecks);
                File.WriteAllBytes(Path.Combine(outputDirectory,"money-audit-binding-"+key+".json"),
                    JsonSerializer.SerializeToUtf8Bytes(new{Version="MXM_MODEL_MONETARY_AUDIT_V1",Policy=mode,Cost=cost,
                        DetailsSha256=FactorialFileSha(Path.Combine(outputDirectory,details)),ProtocolDigest=digest,
                        Events=moneyEvents.Count,Clocks=moneyClocks.Count,Checks=moneyChecks.Count,
                        ChecksIndexSha256=FactorialFileSha(Path.Combine(outputDirectory,"money-audit-checks-"+key+"-index.json")),
                        EventsIndexSha256=FactorialFileSha(Path.Combine(outputDirectory,"money-audit-events-"+key+"-index.json")),
                        ClocksIndexSha256=FactorialFileSha(Path.Combine(outputDirectory,"money-audit-clocks-"+key+"-index.json")),
                        RawPricesIncluded=false,BrokerIdentifiersIncluded=false,IndependentConfirmation=false},Json));
            }
            if(executionControl)File.WriteAllBytes(Path.Combine(outputDirectory,"policy-complete-"+mode+"-S"+cost+".json"),
                JsonSerializer.SerializeToUtf8Bytes(new{Policy=policyReceipt,DetailsSha256=FactorialFileSha(Path.Combine(outputDirectory,details)),
                    ProtocolDigest=digest,CompletedWithoutError=true},Json));
        }
        return new{Policies=result,AlternativePoliciesNotAdditive=true,NoCapitalResetBetweenExposedPhases=true};
    }
}
