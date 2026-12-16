using Mxm.Core;
internal static partial class Program
{
    sealed partial class EnvironmentData
    {
        public int PathMode;
        public bool AnnualConsolidation;
        Dictionary<(string,long),NativeClosedMarketBar>? finePathBars;
        Dictionary<(string,long,int),NativePathStep[]?> pathCache=new();
        long projectionClock=-1;
        readonly Dictionary<(string,int,long,decimal,decimal),NativePathStep[][]?> projectionCache=new();
        readonly Dictionary<(string,int,long,decimal,decimal,int,decimal,decimal,decimal,bool),NativePathExit[]?> resolutionCache=new();
        public void EnableJointPath(string work,int mode,EnvironmentData? shared=null)
        {
            PathMode=mode;
            if(mode<=0)return;
            if(shared is not null){finePathBars=shared.finePathBars;pathCache=shared.pathCache;
                if(AnnualConsolidation&&shared.AnnualConsolidation)residualHistory=shared.residualHistory;
                return;}
            finePathBars=Read<Input>(Path.Combine(work,"m15.json")).Series.SelectMany(s=>s.Bars.Select(b=>(s.Symbol,Bar:b)))
                .ToDictionary(x=>(x.Symbol,x.Bar.CloseAt),x=>x.Bar);
        }
        NativePathStep[]? HistoricalPath(ResidualCell r,int h)
        {
            var state=r.State;var key=(state.Symbol,state.Origin,h);
            if(pathCache.TryGetValue(key,out var found))return found;
            const long quarter=900000L;
            var bars=Enumerable.Range(1,4*h).Select(i=>finePathBars!.GetValueOrDefault((state.Symbol,state.Origin+i*quarter))).ToArray();
            if(bars.Any(x=>x is null)||bars.Select((b,i)=>b!.OpenAt==state.Origin+i*quarter&&b.CloseAt==state.Origin+(i+1)*quarter).Any(x=>!x)||
                r.Label.Endpoint is not decimal endpoint||state.Scale<=0||
                (bars[^1]!.Close-state.Anchor)/state.Scale!=endpoint)
                return pathCache[key]=null;
            decimal N(decimal price)=>(price-state.Anchor)/state.Scale;
            return pathCache[key]=bars.Select(b=>new NativePathStep(N(b!.Open),N(b.High),N(b.Low),N(b.Close))).ToArray();
        }
        NativePathStep[][]? ProjectPaths(Offer offer,LedgerQuote q)
        {
            if(projectionClock!=q.At){projectionCache.Clear();resolutionCache.Clear();projectionClock=q.At;}
            var key=(offer.Symbol,offer.H,offer.At,q.Bid,q.Ask);
            if(projectionCache.TryGetValue(key,out var old))return old;
            if(offer.Distribution is not {} d)return null;
            var result=new NativePathStep[d.Length][];
            for(int i=0;i<d.Length;i++)
            {
                if(d[i].Mature>=offer.At||d[i].Steps is not {} raw||
                    NativeJointPathOpportunity.Project(raw,q.Bid,offer.Scale,d[i].ProjectedBid) is not {} p)
                    return projectionCache[key]=null;
                result[i]=p;
            }
            return projectionCache[key]=result;
        }
        NativePathExit[]? ResolvePaths(Offer offer,LedgerQuote q,NativePathStep[][] paths,bool targetAllowed)
        {
            var key=(offer.Symbol,offer.H,offer.At,q.Bid,q.Ask,offer.Side,offer.Stop,offer.MonetaryRiskStop,offer.Target,targetAllowed);
            if(resolutionCache.TryGetValue(key,out var old))return old;
            var result=new NativePathExit[paths.Length];
            for(int i=0;i<paths.Length;i++)
            {
                if(NativeJointPathOpportunity.Resolve(paths[i],offer.Side,q.Ask-q.Bid,offer.Stop,offer.MonetaryRiskStop,offer.Target,targetAllowed) is not {} e)
                    return resolutionCache[key]=null;
                result[i]=e;
            }
            return resolutionCache[key]=result;
        }
        public object? LastPathOperands;
        public decimal[] PathTargetCandidates(Offer offer,LedgerQuote q)
        {
            if(PathMode<2||offer.Distribution is not {} d)return new[]{offer.Target};
            var amplitudes=new List<(decimal Price,decimal Weight)>();
            if(ProjectPaths(offer,q) is not {} projected)return new[]{offer.Target};
            for(int i=0;i<d.Length;i++)
            {
                var path=projected[i];decimal price=offer.Side==1?path.Max(x=>x.High):path.Min(x=>x.Low)+(q.Ask-q.Bid);
                amplitudes.Add((price,d[i].Weight));
            }
            var ordered=amplitudes.OrderBy(x=>offer.Side*x.Price).ToArray();
            decimal total=ordered.Sum(x=>x.Weight);
            decimal Quantile(decimal probability)
            {
                decimal mass=0;
                foreach(var x in ordered){mass+=x.Weight;if(mass>=total*probability)return x.Price;}
                return ordered[^1].Price;
            }
            return new[]{offer.Target,Quantile(.35m),Quantile(.5m),Quantile(.75m)}
                .Where(x=>x>0&&offer.Side*(x-NativeExecutableEconomics.EntryPrice(q,offer.Side,0))>0)
                .Distinct().ToArray();
        }
        (decimal[] Nets,decimal[] Weights,long[] Days)? PathDistribution(Offer offer,LedgerQuote q,decimal units,long at,LedgerPosition? position)
        {
            if(offer.Distribution is not {} d||at>=offer.End)return null;
            decimal? funding=ProjectedFinance(offer.Symbol,at,offer.End,offer.Side,units,position?.EntryAt??at,q);
            if(funding is null)return null;
            // Do not assume credit on a modeled early exit. This is a
            // declared current-terms scenario, not an actual charge clock.
            decimal debit=Math.Min(0,funding.Value),spread=q.Ask-q.Bid;
            decimal entry=position?.EntryPrice??NativeExecutableEconomics.EntryPrice(q,offer.Side,0);
            decimal? currentValue=position is null?0m:NativeExecutableEconomics.LiquidationIncrementalOrUnknown(q,offer.Side,units,entry);
            if(currentValue is not decimal current)return null;
            decimal? Net(decimal bid,decimal finance)
            {
                if(bid<=0)return null;
                var projected=ProjectBid(q,bid);
                return position is null?NativeExecutableEconomics.EstimateNetOrUnknown(q,projected,offer.Side,units,entry,
                    offer.Side==1?projected.Bid:projected.Ask,0)+finance:
                    NativeExecutableEconomics.LiquidationIncrementalOrUnknown(projected,offer.Side,units,entry)+finance-current;
            }
            decimal? targetNet=Net(offer.Target-(offer.Side==1?0:spread),debit);
            bool targetAllowed=targetNet.HasValue&&targetNet.Value+(position is null?0:
                current+position.FinancingRemaining-position.EntryFeeRemaining-position.EntryConversionRemaining)>0m;
            var nets=new decimal[d.Length];var weights=d.Select(x=>x.Weight).ToArray();var days=d.Select(x=>x.Day).ToArray();
            if(ProjectPaths(offer,q) is not {} projectedPaths||ResolvePaths(offer,q,projectedPaths,targetAllowed) is not {} exits)return null;
            int stops=0,targets=0,ambiguous=0;
            for(int i=0;i<d.Length;i++)
            {
                var exit=exits[i];
                if(Net(exit.Bid,exit.Cause=="TERMINAL"?funding.Value:debit) is not decimal n)return null;
                nets[i]=n;if(exit.Cause=="STOP")stops++;if(exit.Cause=="TARGET")targets++;if(exit.Ambiguous)ambiguous++;
            }
            object? orderedShadow=null;
            // A matched-support diagnostic at actual revalidation only.
            // No change to the originally demonstrated decision rule.
            if(AnnualConsolidation&&position is null&&at>offer.At)
            {
                int openTarget=0,unknown=0,invalid=0,remainingInvalid=0;
                decimal mass=0,lower=0,upper=0,legacy=0,remainingLower=0,remainingMass=0;
                for(int i=0;i<d.Length;i++)
                {
                    decimal w=weights[i];
                    decimal? Pay(NativePathExit e)=>Net(e.Bid,e.Cause=="TERMINAL"?funding.Value:debit);
                    var b=NativeJointPathOpportunity.ResolveOrdered(projectedPaths[i],offer.Side,spread,offer.Stop,offer.MonetaryRiskStop,offer.Target,targetAllowed);
                    if(b is not null&&Pay(b.Lower) is decimal lo&&Pay(b.Upper) is decimal hi)
                    {
                        mass+=w;lower+=w*lo;upper+=w*hi;legacy+=w*nets[i];
                        if(b.Order=="OPEN_TARGET_CONDITION"&&exits[i].Cause=="STOP")openTarget++;
                        if(b.Order=="INTRABAR_UNKNOWN")unknown++;
                    }
                    else invalid++;
                    var suffix=d[i].Steps is {} raw?NativeJointPathOpportunity.ProjectRemaining(raw,q.Bid,offer.Scale,d[i].ProjectedBid,at-offer.At):null;
                    var rb=suffix is null?null:NativeJointPathOpportunity.ResolveOrdered(suffix,offer.Side,spread,offer.Stop,offer.MonetaryRiskStop,offer.Target,targetAllowed);
                    if(rb is not null&&Pay(rb.Lower) is decimal remaining){remainingMass+=w;remainingLower+=w*remaining;}
                    else remainingInvalid++;
                }
                orderedShadow=new{ElapsedMs=at-offer.At,RemainingMs=offer.End-at,OpenTargetPrecedenceChanges=openTarget,UnknownIntraBar=unknown,
                    InvalidOrdered=invalid,InvalidRemaining=remainingInvalid,MatchedMass=mass,RemainingMatchedMass=remainingMass,
                    LegacyMeanEur=mass>0?legacy/mass:(decimal?)null,OrderedLowerMeanEur=mass>0?lower/mass:(decimal?)null,
                    OrderedUpperMeanEur=mass>0?upper/mass:(decimal?)null,RemainingLowerMeanEur=remainingMass>0?remainingLower/remainingMass:(decimal?)null,
                    PartialFirstBarRetainsConservativeFullEnvelope=true,AdmissionAuthorityChanged=false,HistoricalFillCertified=false};
            }
            decimal correction=0;object? calibration=null;
            // Opening only: historical completed cycles do not establish the
            // remaining-payoff target of a partially held position.
            if(PathMode==3&&position is null&&offer.PathCalibration is {Length:>0} bank&&
                CompleteEntryRisk(offer,q,units,at) is decimal risk&&risk>0m)
            {
                var origins=d.Select((s,i)=>(s.Origin,i)).ToDictionary(x=>x.Origin,x=>x.i);
                var matched=bank.Where(s=>s.Outcome.OriginAt<offer.ForecastOrigin&&s.Outcome.AvailableAt<at&&
                    origins.ContainsKey(s.Outcome.OriginAt-15000)).ToArray();
                if(matched.Select(s=>s.Day).Distinct().Count()>=2)
                {
                    decimal cost=NativeExecutableEconomics.EstimateNet(q,q,offer.Side,units,entry,offer.Side==1?q.Bid:q.Ask,0);
                    var realized=NativeCausalMonetaryCalibration.RepriceCompleteCycleNet(matched,risk,cost,r=>
                    {
                        long through=at+r.ClosedAt-r.OpenedAt;
                        return through>=M.Until?null:ProjectedFinance(offer.Symbol,at,through,offer.Side,units,at,q);
                    });
                    if(realized is null)return null;
                    {
                        var differences=matched.Select((s,i)=>realized[i]-nets[origins[s.Outcome.OriginAt-15000]]).ToArray();
                        var w=matched.Select(s=>s.Weight).ToArray();var day=matched.Select(s=>s.Day).ToArray();
                        var c=NativeJointPathOpportunity.Calibrate(differences,w,day,300m);
                        if(c.HasValue)
                        {
                            correction=c.Value.Correction;
                            calibration=new{SourceIds=matched.Select(s=>s.Outcome.Id).ToArray(),Weights=w,
                                Origins=matched.Select(s=>s.Outcome.OriginAt).ToArray(),LatestAvailableAt=matched.Max(s=>s.Outcome.AvailableAt),
                                DifferencesEur=differences,c.Value.EffectiveDays,c.Value.Mean,c.Value.Lower,c.Value.Correction,
                                HistoricalManagedPolicyTransferCertified=false};
                        }
                    }
                }
            }
            LastPathOperands=new{Matched=d.Length,StopScenarios=stops,TargetScenarios=targets,AmbiguousScenarios=ambiguous,
                TerminalScenarios=d.Length-stops-targets,Calibration=calibration,CalibrationCorrectionEur=correction,
                ConditionalCurrentSpreadFxAndTerms=true,HistoricalExecutablePathCertified=false,ExactStopFillCertified=false,OrderedRemainingShadow=orderedShadow};
            return(nets.Select(x=>x+correction).ToArray(),weights,days);
        }
    }
    sealed partial class Book
    {
        // Shadow only. Cash already contains posted fees and financing; use
        // differences between current and stressed liquidation of the same
        // held fragment. Missing quote, FX, funding, or stress blocks proof.
        void RecordResidualStress(long at,LedgerSummary summary,decimal? peak)
        {
            if(env.PathMode<=0||at%Hour!=15000)return;
            var components=new List<NativeHeldStress>();var detail=new List<object>();
            foreach(var p in ledger.PositionSnapshot())
            {
                var h=held[p.Id];decimal? current=null,stress=null;
                if(FundingAllowsOpen&&env.Quote(p.Symbol,at) is {} q&&p.EntryPrice is decimal entry&&h.Source.End>at)
                {
                    // Existing modeled stop reserve, additionally adverse
                    // observed gap since inception; not a guaranteed bound.
                    decimal sidePrice=h.Source.MonetaryRiskStop-p.Side*env.Gap.GetValueOrDefault(p.Symbol);
                    decimal bid=sidePrice-(p.Side==1?0:q.Ask-q.Bid);
                    var finance=env.ProjectedFinance(p.Symbol,at,h.Source.End,p.Side,p.Units,p.EntryAt,q);
                    if(bid>0&&finance.HasValue)
                    {
                        current=NativeExecutableEconomics.LiquidationIncrementalOrUnknown(q,p.Side,p.Units,entry);
                        var projected=ProjectBid(q,bid);
                        var projectedNet=NativeExecutableEconomics.LiquidationIncrementalOrUnknown(projected,p.Side,p.Units,entry);
                        stress=projectedNet.HasValue?projectedNet.Value+Math.Min(0m,finance.Value):null;
                    }
                }
                components.Add(new(p.Id,current,stress));
                detail.Add(new{p.Id,p.Symbol,p.Units,CurrentLiquidationEur=current,StressLiquidationEur=stress,
                    LegacyReserveEur=p.Units*h.Source.RiskPerUnit,AdditionalGapIncluded=true});
            }
            var intents=pending.Values.Where(x=>!x.Close).Select(x=>new NativePendingStress(x.Id,
                FundingAllowsOpen&&env.Quote(x.Source.Symbol,at) is {} q?env.CompleteEntryRisk(x.Source,q,x.Units,at):null)).ToArray();
            var result=NativeResidualStressBudget.Evaluate(peak,summary.LiquidationEquityEur,components.ToArray(),intents);
            admissions.Add(new{At=at,Decision="SHADOW_JOINT_RESIDUAL_STRESS",Peak=peak,Equity=summary.LiquidationEquityEur,
                LegacyReservedRisk=ReservedRisk(),Held=detail,Pending=intents,Residual=result,
                ModeledStressOnly=true,CapitalReleased=0m,AdmissionAuthorityChanged=false});
        }
    }
}
