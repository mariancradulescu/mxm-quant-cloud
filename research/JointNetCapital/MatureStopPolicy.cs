using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string MatureStopStudy="OWNER_V3_MATURE_STOP_SUPPORT_COMMON_BOOK_1";
    const string MatureStopMode="V3_JOINT_MATURE_STOP_RESERVE";
    sealed record MatureStopManifest(V3Manifest Source,string OriginalResultDirectory,string OriginalSummarySha256);
    sealed record MatureDistribution(decimal Gross,decimal Net,decimal AggregateDebitCorrection,decimal MeanLoss,
        decimal ConservativeLossProxy,decimal Uncertainty,long LatestAvailableAt,string EvidenceIdentity);
    sealed record MatureCalibration(XScored Original,bool AdjustmentAuthorized,decimal Gross,decimal Lower,
        MatureDistribution? Distribution);
    sealed record MatureOffer(string ForecastIdentity,long At,string Symbol,int H,string Model,int Side,decimal Risk,
        decimal Target,string Role,bool Selected,string SelectionStatus,bool RetainedForExpertRanking,decimal Gross,decimal Lower);

    // Operational suffix extension is based only on available clocks/days.
    // Keep the original fit whenever supported. Never reduce its 24/5 minima.
    internal static NativeStopQuoteSupport? MatureStopFit(NativeStopQuoteWitness[] bank,string source,
        string symbol,int side,int cost,long at)
    {
        var fit=NativeStopQuoteScenarioRisk.Fit(bank,source,symbol,side,cost,at,true);
        if(fit is not null)return fit;
        var full=NativeStopQuoteScenarioRisk.Fit(bank,source,symbol,side,cost,at,true,maximumEvents:int.MaxValue);
        if(full is null)return null;
        var groups=full.Witnesses.GroupBy(w=>w.TriggerAt).OrderBy(g=>g.Key).ToArray();
        int count=0;var days=new HashSet<long>();
        foreach(var group in groups.Reverse())
        {
            count++;days.Add(group.Max(w=>w.FillAt)/InfoDay);
            if(count>=168&&days.Count>=5)
                return NativeStopQuoteScenarioRisk.Fit(bank,source,symbol,side,cost,at,true,maximumEvents:count);
        }
        throw new InvalidDataException("MATURE_STOP_PREFIX_SUPPORT_INCONSISTENT");
    }

    // A fit depends on which witnesses have FillAt < at, not on elapsed CPU
    // clocks between two maturities. Retain native validation and witness order;
    // only the decision-clock binding changes when this exact set is unchanged.
    internal sealed class MatureStopFitCache
    {
        readonly string source;
        readonly Dictionary<(string,int),NativeStopQuoteWitness[]> bank;
        readonly Dictionary<(string,int),long[]> clocks;
        readonly Dictionary<(string,int,int),(int Count,NativeStopQuoteSupport? Fit)> cache=new();
        public long Evaluations {get;private set;}
        public long ExactSetReuses {get;private set;}
        public MatureStopFitCache(Dictionary<(string,int),NativeStopQuoteWitness[]> rows,string identity)
        {
            source=identity;
            bank=rows.ToDictionary(p=>p.Key,p=>p.Value.ToArray());
            clocks=bank.ToDictionary(p=>p.Key,p=>p.Value.Select(w=>w.FillAt).OrderBy(x=>x).ToArray());
        }
        public NativeStopQuoteSupport? Fit(string symbol,int side,int cost,long at)
        {
            var key=(symbol,side,cost);var times=clocks.GetValueOrDefault((symbol,side))??Array.Empty<long>();
            int low=0,high=times.Length;
            while(low<high){int mid=low+(high-low)/2;if(times[mid]<at)low=mid+1;else high=mid;}
            NativeStopQuoteSupport? fit;
            if(at>0&&cache.TryGetValue(key,out var prior)&&prior.Count==low)
            {ExactSetReuses++;fit=prior.Fit;}
            else
            {
                Evaluations++;fit=MatureStopFit(bank.GetValueOrDefault((symbol,side))??Array.Empty<NativeStopQuoteWitness>(),
                    source,symbol,side,cost,at);cache[key]=(low,fit);
            }
            return fit is null?null:fit with{At=at};
        }
    }

    sealed class MatureStopEvidence
    {
        readonly string source;readonly MatureStopFitCache mature;
        readonly Dictionary<(string,int,int),NativeStopQuoteSupport?> cache=new();
        long clock,entryCalls,entrySupported,heldCalls,heldSupported,expandedFits,unsupportedFits;
        int maximumTriggers;long latestWitness;
        public MatureStopEvidence(string root,Dictionary<string,string> indices,string label,string source)
        {
            // Reuse the original loader's full source/index/model validation.
            _=V3StopReserveEvidence.Load(root,indices,label,source);
            this.source=source;
            var bank=XFrozenRows(Path.Combine(root,label),"stop-witnesses")
                .Select(x=>x.Deserialize<NativeStopQuoteWitness>(Json)!).GroupBy(w=>(w.Symbol,w.Side))
                .ToDictionary(g=>g.Key,g=>g.ToArray());
            mature=new(bank,source);
        }
        NativeStopQuoteSupport? Fit(string symbol,int side,int cost,long at)
        {
            if(clock!=at){cache.Clear();clock=at;}
            var key=(symbol,side,cost);
            if(!cache.TryGetValue(key,out var fit))
            {
                fit=mature.Fit(symbol,side,cost,at);cache.Add(key,fit);
                if(fit is null)unsupportedFits++;
                else {if(fit.Triggers>168)expandedFits++;maximumTriggers=Math.Max(maximumTriggers,fit.Triggers);
                    latestWitness=Math.Max(latestWitness,fit.LatestAvailableAt);}
            }
            return fit;
        }
        public decimal? Held(NativeRemainingMoneyState state,decimal stop,int cost)
        {
            heldCalls++;var p=state.Position;var fit=Fit(p.Symbol,p.Side,cost,state.DecisionAt);
            var value=fit is null?null:NativeStopQuoteScenarioRisk.Project(state with{EvidenceIdentity=source},stop,fit,null,null)?.PriceCostDownside;
            if(value.HasValue)heldSupported++;return value;
        }
        public decimal? Entry(NRow row,LedgerQuote q,decimal slip,decimal units,decimal stop,int cost)
        {
            entryCalls++;int side=row.Forecast.Geometry.Side;
            if(side*((side>0?q.Bid:q.Ask)-stop)<=0m)return null;
            var fit=Fit(row.Symbol,side,cost,q.At);if(fit is null)return null;
            decimal ep=NativeExecutableEconomics.EntryPrice(q,side,slip);
            var position=new LedgerPosition("PROJECTION",row.Symbol,side,units,ep,q.At,0m,q.MarginPerUnit,slip,q,0m);
            var state=new NativeRemainingMoneyState(position,q,q.At,q.At,source,units,units);
            var projection=NativeStopQuoteScenarioRisk.Project(state,stop,fit,null,null);
            if(projection is null)return null;
            entrySupported++;return Math.Max(0m,-NativeExecutableEconomics.EstimateNet(q,q,side,units,ep,
                side>0?q.Bid:q.Ask,q.LiquidationSlippagePerSide??0m)+projection.PriceCostDownside);
        }
        public object Receipt()=>new{SourceSha256=source,EntryCalls=entryCalls,EntrySupported=entrySupported,
            HeldCalls=heldCalls,HeldSupported=heldSupported,ExpandedFits=expandedFits,UnsupportedFits=unsupportedFits,
            MaximumRetainedTriggers=maximumTriggers,LatestMatureWitnessAt=latestWitness,
            MatureFitEvaluations=mature.Evaluations,ExactMatureSetReuses=mature.ExactSetReuses,
            CountsAreCallsNotIndependentEvents=true,GuaranteedStopBound=false,FundingDebitCeilingCertified=false};
    }

    public static int MatureStopBudgetProof()
    {
        long day=InfoDay,start=10*day,at=start+8*day;const string source="S";
        var rows=Enumerable.Range(0,200).Select(i=>new NativeStopQuoteWitness(source,"X",1,0,
            start+2*day+i/50*day+(i%50+1)*1000,start+2*day+i/50*day+(i%50+1)*1000+200,
            10m,10m,10.1m,9.98m,10.08m,0m,0m,true,true)).ToArray();
        rows=rows.Append(rows[0] with{TriggerAt=start+1000,FillAt=start+1200}).ToArray();
        var fit=MatureStopFit(rows,source,"X",1,0,at);
        if(NativeStopQuoteScenarioRisk.Fit(rows,source,"X",1,0,at,true) is not null||fit is null||
            fit.Triggers!=201||fit.Days!=5||fit.LatestAvailableAt>=at||
            MatureStopFit(rows.Reverse().ToArray(),source,"X",1,0,at)?.Witnesses.Length!=fit.Witnesses.Length||
            MatureStopFit(rows.Select(w=>w with{FillAt=at}).ToArray(),source,"X",1,0,at) is not null||
            MatureStopFit(rows.Append(rows[0] with{ExitBid=9.99m,ExitAsk=10.09m}).ToArray(),source,"X",1,0,at) is not null)
            throw new InvalidDataException("MATURE_STOP_BUDGET_CAUSAL_SUPPORT_PROOF");
        var cached=new MatureStopFitCache(new(){[("X",1)]=rows},source);
        long[] clocks={at,at+1,rows[0].FillAt,rows[0].FillAt+1,at,at-1,at+2,at+3,at+3};
        foreach(long clock in clocks)
        foreach(int cost in new[]{0,2})
        {
            var expected=MatureStopFit(rows,source,"X",1,cost,clock);
            var actual=cached.Fit("X",1,cost,clock);
            if(JsonSerializer.Serialize(actual,Json)!=JsonSerializer.Serialize(expected,Json))
                throw new InvalidDataException("MATURE_STOP_CACHE_EXACT_CLOCK_OR_COST_PARITY");
        }
        var conflict=rows.Append(rows[0] with{ExitBid=9.99m,ExitAsk=10.09m}).ToArray();
        var conflicts=new MatureStopFitCache(new(){[("X",1)]=conflict},source);
        if(conflicts.Fit("X",1,0,at) is not null||conflicts.Fit("X",1,0,at+1) is not null||cached.ExactSetReuses<4)
            throw new InvalidDataException("MATURE_STOP_CACHE_CONFLICT_OR_REUSE_PROOF");
        Console.WriteLine("MATURE_STOP_EXACT_MATURE_SET_CACHE_PARITY_SUCCESS_NO_ECONOMIC_RERUN");
        Console.WriteLine("MATURE_STOP_BUDGET_SYNTHETIC_PROOF_SUCCESS_NO_ECONOMIC_QUALIFICATION");return 0;
    }

    public static int RunMatureStopPolicy(string manifestPath,string label,int cost,string output)
    {
        if(cost is not (0 or 2))throw new InvalidDataException("MATURE_STOP_COST");
        var manifest=JsonSerializer.Deserialize<MatureStopManifest>(File.ReadAllBytes(manifestPath),Json)!;var m=manifest.Source;
        if(m.Study!=V3StopReserveStudy||m.Sources.Length!=2||!m.RecoverHeldCoveredValuations||!m.RecoverClosedCoveredValuations||
            m.RecoveryAffectedBooks is not null||m.JointSearchWidth is not >0||m.StopWitnessDirectory is null||m.StopWitnessIndexSha256 is null||
            FactorialFileSha(Path.Combine(manifest.OriginalResultDirectory,"summary.json"))!=manifest.OriginalSummarySha256)
            throw new InvalidDataException("MATURE_STOP_REGISTERED_SOURCE");
        var spec=m.Sources.Single(x=>x.Label==label);
        using var original=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(manifest.OriginalResultDirectory,"summary.json")));
        var old=original.RootElement.GetProperty("Sources").EnumerateArray().Single(x=>x.GetProperty("Source").GetString()==label);
        if(old.GetProperty("SourceSha256").GetString()!=spec.SourceSha256||FactorialFileSha(spec.Source)!=spec.SourceSha256)
            throw new InvalidDataException("MATURE_STOP_IDENTICAL_INPUT");
        var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
        var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
        if(plan.Start!=input.Start||plan.End!=input.End||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
            plan.SourceProtocolSha256!=input.ProtocolSha256)throw new InvalidDataException("MATURE_STOP_INPUT_PROTOCOL");
        var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
        var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
        var registry=V3RecoveryRegistry(m);
        var recovery=new EerEvidence(input){ValuationTape=tape,RecoverClosedCoveredHeldMarks=true,
            HeldRegistry=registry,RecoveryRegistryIdentity=m.RecoveryRegistrySha256};
        var panel=new NativePartialPricePanel(input.Markets.Select(x=>new NativeSourceSeries(x.Market.Name,x.Market.OfficialAssetClass,x.Market.H1)));
        string root=Path.Combine(manifest.OriginalResultDirectory,label);
        var calibrated=XFrozenRows(root,"calibration").Select(x=>x.Deserialize<MatureCalibration>(Json)!).ToArray();
        var offers=XFrozenRows(root,"forecast-offer-identity").Select(x=>x.Deserialize<MatureOffer>(Json)!)
            .ToDictionary(x=>x.ForecastIdentity,StringComparer.Ordinal);
        if(calibrated.Length!=offers.Count||calibrated.Length!=old.GetProperty("FrozenForecasts").GetInt32())
            throw new InvalidDataException("MATURE_STOP_COMPLETE_FROZEN_ROSTER");
        string Id(XScored x)=>NativeActionTargets.Hash(new{x.Source,x.Model,x.Symbol,x.H,x.At,x.Role,x.Side});
        var candidates=new List<NRow>();
        foreach(var group in calibrated.GroupBy(x=>(x.Original.Symbol,x.Original.H)))
        {
            var market=input.Markets.Single(x=>x.Market.Name==group.Key.Symbol);int h=group.Key.H;
            var bars=market.Market.H1.ToDictionary(x=>x.CloseAt);
            var states=market.Market.H1.Select(b=>panel.State(group.Key.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();var byAt=states.ToDictionary(x=>x.Origin+EurOffset);
            var paths=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
            foreach(var origin in group.GroupBy(x=>x.Original.At).OrderBy(x=>x.Key))
            {
                long at=origin.Key;var state=byAt[at];
                var raw=paths.Where(x=>x.AvailableAt+EurOffset<at&&x.State.Origin<state.Origin).TakeLast(168).ToArray();
                if(raw.Length<24||raw.Select(x=>x.AvailableAt/InfoDay).Distinct().Count()<5)
                    throw new InvalidDataException("MATURE_STOP_FROZEN_GEOMETRY_SUPPORT");
                var grid=XGrid(JWeights(raw,state,false)).Where(x=>NEligible(market,x.Geometry.Side)).ToArray();
                var retained=new List<(MatureCalibration Calibration,NRow Row)>();
                foreach(var a in origin)
                {
                    var x=a.Original;var f=x.Forecast;var saved=offers[Id(x)];
                    if(x.Source!=label||f.DecisionAt!=at||f.LatestAvailableAt>=at||saved.At!=at||saved.Symbol!=x.Symbol||
                        saved.H!=h||saved.Model!=x.Model||saved.Side!=x.Side||saved.Risk!=x.Risk||saved.Target!=x.Target||saved.Role!=x.Role)
                        throw new InvalidDataException("MATURE_STOP_FROZEN_FORECAST_IDENTITY");
                    var shape=grid.Single(g=>g.Role==x.Role&&g.Geometry.Side==x.Side&&g.Geometry.Target==x.Target&&g.Geometry.Risk==x.Risk);
                    var g=shape.Geometry with{ExpectedBars=f.MeanHeldHours};
                    var nf=new NForecast(g,f.Gross,f.Spread,f.Slippage,f.Conversion,f.Commission,f.Funding,f.Net,
                        f.MeanUncertainty,f.MeanLoss,f.ObservedWorstLoss,f.Rows,f.Days,f.LatestAvailableAt);
                    if(TRow(evidence,market,state,h,x.Phase,"V3_GUARDED_"+x.Model.Substring(7),nf,0m,null,null).Selected!=x.Selected)
                        throw new InvalidDataException("MATURE_STOP_ORIGINAL_SELECTION_PARITY");
                    if(a.AdjustmentAuthorized)
                    {
                        var d=a.Distribution??throw new InvalidDataException("MATURE_STOP_COMPACT_DISTRIBUTION_MISSING");
                        nf=nf with{Gross=d.Gross,Net=d.Net,Uncertainty=d.Uncertainty,MeanLoss=d.MeanLoss,
                            ObservedWorstLoss=d.ConservativeLossProxy,LatestEvidenceAt=Math.Max(f.LatestAvailableAt,d.LatestAvailableAt),
                            AggregateDebitCorrection=d.AggregateDebitCorrection,ConditionalDistributionIdentity=d.EvidenceIdentity};
                        if(nf.Lower!=a.Lower||Math.Abs(nf.Gross-nf.Net-(f.Gross-f.Net+d.AggregateDebitCorrection))>1e-18m||nf.LatestEvidenceAt>=at)
                            throw new InvalidDataException("MATURE_STOP_EXACT_MONETARY_FORECAST");
                    }
                    var row=TRow(evidence,market,state,h,x.Phase,"V3_COHERENT_EXPERT",nf,0m,null,null);
                    if(row.Selected!=saved.Selected||row.SelectionStatus!=saved.SelectionStatus||saved.Gross!=a.Gross||
                        saved.Lower!=a.Lower||saved.RetainedForExpertRanking!=(row.Selected&&a.Gross>0m))
                        throw new InvalidDataException("MATURE_STOP_EXACT_OFFER_PARITY");
                    if(saved.RetainedForExpertRanking)retained.Add((a,row));
                }
                foreach(var a in retained.GroupBy(x=>(x.Row.Forecast.Geometry.Side,x.Row.Forecast.Geometry.Risk,x.Row.Forecast.Geometry.Target))
                    .Select(g=>g.OrderByDescending(x=>x.Calibration.Lower).ThenByDescending(x=>x.Calibration.Gross)
                        .ThenBy(x=>x.Row.ReservedRisk).ThenBy(x=>x.Calibration.Original.Model,StringComparer.Ordinal).First()))
                    candidates.Add(a.Row with{Model=MatureStopMode});
            }
        }
        int expected=old.GetProperty("JointCandidateCounts").GetProperty("V3_JOINT_STOP_RESERVE").GetInt32();
        if(candidates.Count!=expected)throw new InvalidDataException("MATURE_STOP_IDENTICAL_PHYSICAL_CANDIDATE_ROSTER");
        Directory.CreateDirectory(output);var risk=new MatureStopEvidence(m.StopWitnessDirectory,m.StopWitnessIndexSha256,label,spec.SourceSha256);
        var books=NRunBooks(input,evidence,candidates.ToArray(),output,new[]{MatureStopMode},tape,funding,FactorialFileSha(manifestPath),
            additionalPriceCostFloor:risk.Entry,additionalHeldPriceCostFloor:risk.Held,registeredStartAt:plan.SelectionFrom,
            requestedCosts:new[]{cost},currentLiquidationRisk:true,activeHeldProtection:true,
            heldValuationRecovery:recovery.RecoverJointHeldMark,executionControl:true,
            combinedSearchWidth:m.JointSearchWidth,combinedRequireOccupancy:false);
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{Study=MatureStopStudy,
            Source=label,SourceSha256=spec.SourceSha256,Cost=cost,ManifestSha256=FactorialFileSha(manifestPath),
            ExactReconstructedForecasts=calibrated.Length,ExactPhysicalCandidates=candidates.Count,
            FrozenSelectionParity=true,OriginalForecastsRefitted=0,OriginalPoliciesReplayed=0,OriginalLabelsRegenerated=0,
            Books=books,StopSupport=risk.Receipt(),Orders=0,SourceBrokerRequests=0,CloudActivated=false,
            ContinuousDrawdownCertified=false,GeneralizableAdvantageCertified=false},Json));return 0;
    }
}
