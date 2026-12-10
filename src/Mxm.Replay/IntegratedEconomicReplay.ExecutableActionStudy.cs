using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;
using Mxm.Cloud;
internal static partial class IntegratedEconomicReplay
{
    const string ActionStudy="OWNER_EXECUTABLE_ACTION_NATIVE_MATURITY_2";
    const string CompatibleActionStudy="OWNER_EXECUTABLE_ACTION_COMPATIBLE_MATURITY_3";
    const string ActionRecipe="LATER_GRID_ENTRY_NATIVE_TRADE_STOP_LATER_QUOTE_GRID_TARGET_REGISTERED_HORIZON_1";
    sealed record XManifest(SSource[] Sources,string Study=ActionStudy);
    sealed record XTouch(long At,decimal Price,bool Complete);
    sealed partial class EerProtectionTape
    {
        public XTouch[] ActionAdverseRecords(string symbol,int side,long from,long until)
        {
            var tape=Side(symbol,side>0);decimal extreme=side>0?decimal.MaxValue:0m;
            var result=new List<XTouch>();
            foreach(var e in tape.Events(from,until))
            {
                decimal px=(side>0?e.Low:e.High)/100000m;
                if(side>0?px>=extreme:px<=extreme)continue;
                extreme=px;result.Add(new(e.At,px,tape.Covers(from,e.At)));
            }
            return result.ToArray();
        }
        public bool ActionSideCoverage(string symbol,int side,long from,long until)=>Side(symbol,side>0).Covers(from,until);
        // Replay agenda only: never a decision feature or future quote at an
        // earlier clock. Include observed extrema and first quote per minute
        // on each side; this is deliberately not continuous DD certification.
        public long[] RiskSurveillanceClocks(string symbol,long from,long until)
        {
            if(until<from)return Array.Empty<long>();
            var clocks=new SortedSet<long>();
            foreach(bool bid in new[]{true,false})
            {
                long lo=long.MaxValue,hi=0,lastMinute=-1;
                foreach(var e in Side(symbol,bid).Events(from,until))
                {
                    long minute=e.At/60000L;
                    if(e.Low<lo||e.High>hi||minute!=lastMinute)clocks.Add(e.At);
                    lo=Math.Min(lo,e.Low);hi=Math.Max(hi,e.High);lastMinute=minute;
                }
            }
            return clocks.ToArray();
        }
    }
    sealed record XGeometry(string Role,JGeometry Geometry);
    sealed record XHistorical(NativePartialPriceState State,string Role,NativeEconomicAction Action,NativeEconomicActionOutcome? Outcome,
        JMoney? Diagnostic,string Status);
    sealed record XScored(string Source,string Phase,string Model,string Symbol,long At,int H,string Role,int Side,
        NativeEconomicActionForecast Forecast,decimal? DiagnosticForecastSameSupport,decimal? ActualGross,decimal? ActualNet,
        long? ActualAvailableAt,bool Selected,decimal Target,decimal Risk);
    sealed record XChosen(string Model,NForecast Forecast,NativeEconomicActionForecast Native,string Role,decimal? Diagnostic,
        NativeWeightedActionOutcome[] Samples);
    sealed record XInformation(string Source,string Phase,string Model,string Symbol,long At,int H,string Role,int Side,
        int Rows,int Days,decimal ForecastNet,decimal PriorSameSupportNet,decimal Probability,decimal PriorProbability,
        decimal Lower,decimal PriorLower,decimal? ActualNet,long? AvailableAt);
    static void XWriteShards<T>(string directory,string prefix,IEnumerable<T> values)
    {
        Directory.CreateDirectory(directory);
        var index=new List<object>();int part=0;
        foreach(var rows in values.Chunk(1024))
        {
            string name=prefix+"-"+(part++).ToString("D4")+".json";
            string path=Path.Combine(directory,name);
            File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(rows,Json));
            if(new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException("ACTION_EVIDENCE_SHARD_OVERSIZE");
            index.Add(new{File=name,Rows=rows.Length,Sha256=FactorialFileSha(path)});
        }
        File.WriteAllBytes(Path.Combine(directory,prefix+"-index.json"),JsonSerializer.SerializeToUtf8Bytes(index,Json));
    }
    static XGeometry[] XGrid(JWeighted[] history)
    {
        decimal[] quantiles={.25m,.5m,.75m};
        var result=new List<XGeometry>();
        foreach(int side in new[]{1,-1})foreach(decimal tq in quantiles)foreach(decimal rq in quantiles)
        {
            decimal t=JQuantile(history.Select(x=>(side>0?x.Path.Up:x.Path.Down,x.Weight)),tq);
            decimal r=JQuantile(history.Select(x=>(side>0?x.Path.Down:x.Path.Up,x.Weight)),rq);
            if(t<=0m||r<=0m)continue;
            string role="CAUSAL_RAW168_PRICE_Q"+(int)(tq*100)+"_Q"+(int)(rq*100);
            result.Add(new(role,JEstimate(history,side,t,r)));
        }
        return result.ToArray();
    }
    static NativeEconomicActionInformation XInformationKind(string model)=>model switch
    {
        "ACTION_PRIOR"=>NativeEconomicActionInformation.Prior,
        "ACTION_LOCAL"=>NativeEconomicActionInformation.Local,
        "ACTION_RELATIONAL"=>NativeEconomicActionInformation.Relational,
        _=>throw new ArgumentException("ACTION_INFORMATION_REPRESENTATION")
    };
    static int[] XColumns(string model)=>NativeEconomicActionInformationWeights.Columns(XInformationKind(model));
    sealed class XSimulator
    {
        readonly EerInput input;readonly EerMarket market;readonly EerEvidence source,funding;readonly EerProtectionTape tape;
        readonly string sourceIdentity;
        readonly long[] clocks;readonly Dictionary<(long,int,bool,int),LedgerQuote?> quotes=new();
        readonly Dictionary<(long,int,long),XTouch[]> records=new();
        readonly Dictionary<(long,long,int,decimal),decimal?> funds=new();
        public XSimulator(EerInput input,EerMarket market,EerEvidence source,EerEvidence funding,EerProtectionTape tape,long[] clocks,string sourceIdentity)
        {this.sourceIdentity=sourceIdentity;this.input=input;this.market=market;this.source=source;this.funding=funding;this.tape=tape;this.clocks=clocks;}
        LedgerQuote? Quote(long at,int cost,bool raw=false,int heldSide=0)
        {
            var key=(at,cost,raw,heldSide);
            if(!quotes.TryGetValue(key,out var q))
                quotes.Add(key,q=raw?SCurrent(source,tape,market,at,cost,heldSide,out _,heldExit:heldSide!=0):
                    NCurrent(source,market,at,cost,heldSide,heldExit:heldSide!=0));
            return q;
        }
        int After(long at){int i=Array.BinarySearch(clocks,at);return i>=0?i+1:~i;}
        public NativeEconomicAction Action(NativePartialPriceState state,int h,XGeometry g,int cost)
            =>new(state.Symbol,state.Origin,state.Origin+EurOffset,g.Geometry.Side,market.Market.DatedDevelopment!.Contract.MinimumUnits,
                state.Anchor,state.Scale,state.Anchor-g.Geometry.Side*g.Geometry.Risk*state.Scale,
                state.Anchor+g.Geometry.Side*g.Geometry.Target*state.Scale,state.Origin+h*InfoHour+EurOffset,cost,
                ActionRecipe,sourceIdentity){GeometryRecipe=g.Role};
        public (NativeEconomicActionOutcome? Outcome,string Status) Realize(NativeEconomicAction a)
        {
            if(!NEligible(market,a.Side))return(null,"DIRECTION_NOT_ELIGIBLE");
            if(!NativeActionTargets.Valid(a))return(null,"INVALID_ACTION_GEOMETRY");
            var decision=Quote(a.DecisionAt,a.CostScenario);if(decision is null)return(null,"DECISION_MONEY_UNKNOWN");
            long horizon=a.DiagnosticHorizonAt!.Value;
            LedgerQuote? entry=null;int next=After(a.DecisionAt);
            for(;next<clocks.Length&&clocks[next]<horizon;next++)
                if(Quote(clocks[next],a.CostScenario) is { } q){entry=q;break;}
            if(entry is null)return(null,"NO_SUPPORTED_LATER_ENTRY_BEFORE_EXPIRY");
            decimal planned=decision.LiquidationSlippagePerSide??0m;
            var bracket=NativeExecutableEconomics.Bracket(entry,a.Side,a.Units,a.Stop,a.Target,planned,entry.LiquidationSlippagePerSide??0m);
            if(a.Side*(bracket.Entry-a.Stop)<=0m||a.Side*(a.Target-bracket.Entry)<=0m||bracket.RiskEur<=0m)
                return(null,"CONDITIONAL_FILL_GEOMETRY_DECLINED_NO_EXECUTION_LABEL");
            long request=0;string reason="";LedgerQuote? exit=null;bool native=false;
            var recordKey=(entry.At,a.Side,horizon);
            if(!records.TryGetValue(recordKey,out var index))
            {
                // A market closure or missing monetary frame can defer a queued exit.
                // Bound the stop scan by the first two supported later grid quotes,
                // never by an arbitrary elapsed-hours assumption.
                long until=input.End-1;int supported=0;
                for(int j=After(horizon-1);j<clocks.Length;j++)
                    if(Quote(clocks[j],a.CostScenario,heldSide:a.Side) is not null&&++supported==2){until=clocks[j];break;}
                records.Add(recordKey,index=tape.ActionAdverseRecords(a.Symbol,a.Side,entry.At+1,until));
            }
            int lo=0,hi=index.Length;
            while(lo<hi){int mid=lo+(hi-lo)/2;if(NativeExecutableEconomics.TradeStopReached(a.Side,index[mid].Price,a.Stop))hi=mid;else lo=mid+1;}
            var firstTouch=lo<index.Length?index[lo]:null;
            for(int i=next+1;i<clocks.Length;i++)
            {
                long through=clocks[i];var grid=Quote(through,a.CostScenario,heldSide:a.Side);
                if(!native&&firstTouch is not null&&firstTouch.At<=through)
                {
                    request=firstTouch.At;reason="NATIVE_TRADE_STOP_LATER_EXECUTABLE_QUOTE";native=true;
                }
                if(native)
                {
                    long from=Math.Max(request+1,clocks[i-1]+1);
                    foreach(long stamp in tape.ObservedQuoteClocks(a.Symbol,from,through))
                        if(Quote(stamp,a.CostScenario,true,a.Side) is { } raw){exit=raw;break;}
                    if(exit is not null)break;
                }
                if(request>0&&request<through&&grid is not null){exit=grid;break;}
                if(request==0&&grid is not null)
                {
                    var r=NativeActionTargets.CloseReason(a.Side,a.Side>0?grid.Bid:grid.Ask,a.Stop,a.Target,false,through,horizon);
                    if(r is not null){request=through;reason=r;}
                }
            }
            if(exit is null)return(null,"NO_SUPPORTED_LATER_EXIT");
            bool complete=tape.ActionSideCoverage(a.Symbol,a.Side,entry.At+1,native?request:exit.At);
            var terms=market.Market.DatedDevelopment!;
            var fkey=(entry.At,exit.At,a.Side,a.Units);
            if(!funds.TryGetValue(fkey,out var signed))
                funds.Add(fkey,signed=Financing(terms,entry.At,exit.At,a.Side,a.Units,
                    t=>funding.Charge(a.Symbol,terms.Contract.QuoteAsset,t),entry.At));
            if(signed<0m)signed*=1m+a.CostScenario/2m;
            decimal marginHours=0m;long previous=entry.At;decimal margin=entry.MarginPerUnit*a.Units;
            foreach(long at in clocks.Skip(After(entry.At)).TakeWhile(t=>t<exit.At))
            {
                marginHours+=margin*(at-previous)/3600000m;previous=at;
                if(Quote(at,a.CostScenario,heldSide:a.Side) is { } q)margin=q.MarginPerUnit*a.Units;
            }
            marginHours+=margin*(exit.At-previous)/3600000m;
            var outcome=NativeActionTargets.Settle(a,entry,exit,planned,exit.LiquidationSlippagePerSide??0m,request,reason,
                signed,exit.At,complete,marginHours);
            return(outcome,!complete?"PROTECTION_PATH_INCOMPLETE":signed is null?"FUNDING_UNRESOLVED":"SUPPORTED_CONDITIONAL_EXECUTED_ACTION");
        }
    }

    // Cap the already compatible and matured population, not the raw history.
    // The historical V2 study remains reconstructible and retains its exact semantics.
    static T[] XSelectSupport<T>(IEnumerable<T> prior,Func<T,bool> eligible,bool compatible)
        =>compatible?prior.Where(eligible).TakeLast(168).ToArray():prior.TakeLast(168).Where(eligible).ToArray();

    public static int RunExecutableActionStudy(string manifestPath,string output)
    {
        var watch=Stopwatch.StartNew();
        var manifest=JsonSerializer.Deserialize<XManifest>(File.ReadAllBytes(manifestPath),Json)!;
        bool compatible=manifest.Study==CompatibleActionStudy;
        if(manifest.Study!=ActionStudy&&!compatible)throw new InvalidDataException("ACTION_MATURITY_REQUIRES_REGISTERED_MANIFEST");
        string dir=Path.GetDirectoryName(Path.GetFullPath(output))!;Directory.CreateDirectory(dir);
        var results=new List<object>();var scored=new List<XScored>();var information=new List<XInformation>();
        string[] models={"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"};
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("ACTION_SOURCE_SHA");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
            if(plan.Start!=input.Start||plan.End!=input.End||plan.EvidenceManifestSha256!=input.EvidenceManifestSha256||
                plan.SourceProtocolSha256!=input.ProtocolSha256)throw new InvalidDataException("ACTION_PROTOCOL_SOURCE");
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
            var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)));
            var clock=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(t=>t).ToArray();
            var candidates=new List<NRow>();var coverage=new Dictionary<string,long>();var identities=new List<object>();
            var eligibility=new List<object>();var targets=new List<object>();var support=new List<object>();
            void Count(string key)=>coverage[key]=coverage.GetValueOrDefault(key)+1;
            foreach(var market in input.Markets)
            {
                string symbol=market.Market.Name;
                if(market.Market.DatedDevelopment is not { } terms){Count(symbol+"/TERMS_ABSENT");continue;}
                var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(symbol,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                var simulator=new XSimulator(input,market,evidence,funding,tape,clock,spec.SourceSha256);
                eligibility.Add(new {Symbol=symbol,terms.ShortAllowed,terms.TradingMode,market.Market.EnabledAtCapture,
                    CanEnterLong=NEligible(market,1),CanEnterShort=NEligible(market,-1),
                    LegacyNeutralGateExcludedEligibleLong=!terms.ShortAllowed&&NEligible(market,1),
                    LocalStates=states.Length,CompleteLocalStates=states.Count(s=>s.Features.Take(5).All(f=>f.HasValue)),
                    NeutralMoneyFrames=states.Count(s=>NCurrent(evidence,market,s.Origin+EurOffset,2) is not null)});
                foreach(int h in new[]{1,2})
                {
                    var paths=states.Where(s=>s.Origin+h*InfoHour<input.End).Select(s=>JReadPath(panel,bars,s,h)).OfType<JPath>().ToArray();
                    var pathIndex=paths.ToDictionary(p=>p.State.Origin);
                    var bank=new Dictionary<(string,int),List<XHistorical>>();
                    foreach(var state in states)
                    {
                        long at=state.Origin+EurOffset;
                        if(at<input.Start||at>=input.End||state.Origin+h*InfoHour>=input.End)continue;
                        var raw=paths.Where(p=>p.AvailableAt+EurOffset<at&&p.State.Origin<state.Origin).TakeLast(168).ToArray();
                        if(raw.Length<24||raw.Select(p=>p.AvailableAt/InfoDay).Distinct().Count()<5){Count(symbol+"/PRICE_SUPPORT_INSUFFICIENT");continue;}
                        var price=JWeights(raw,state,false);
                        var grid=XGrid(price).Where(g=>NEligible(market,g.Geometry.Side)).ToArray();
                        var chosen=new List<XChosen>();
                        var gridInformation=new List<(string Model,XGeometry Geometry,NativeEconomicActionForecast Forecast,NativeEconomicActionForecast Prior)>();
                        bool evaluate=at>=plan.SelectionFrom&&!(at<plan.EvaluationFrom&&state.Origin+h*InfoHour>=plan.EvaluationFrom);
                        string phase=at<plan.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                        var current=NCurrent(evidence,market,at,2);
                        if(evaluate&&current is not null)
                        {
                            foreach(string model in models)
                            {
                                int[] columns=XColumns(model);
                                if(columns.Any(c=>state.Features[c] is null)){Count(model+"/CURRENT_USED_FEATURE_ABSENT");continue;}
                                XChosen? best=null;
                                foreach(var g in grid)
                                {
                                    var action=simulator.Action(state,h,g,2);
                                    if(!NativeActionTargets.Valid(action))continue;
                                    var old=bank.GetValueOrDefault((g.Role,g.Geometry.Side))??new();
                                    var selected=XSelectSupport(old.Where(r=>r.Action.DecisionAt<at),
                                        r=>r.Outcome is { } outcome&&outcome.MatureAt(at)&&columns.All(c=>r.State.Features[c].HasValue)&&
                                            (!compatible||outcome.TargetKey==action.ComparableTargetKey),compatible);
                                    // In V3, target compatibility precedes both truncation and the day denominator.
                                    if(compatible&&selected.Any(r=>r.Outcome!.TargetKey!=action.ComparableTargetKey))
                                        throw new InvalidDataException("ACTION_INCOMPATIBLE_SUPPORT");
                                    var byDay=selected.GroupBy(r=>r.Outcome!.AvailableAt/InfoDay).ToDictionary(d=>d.Key,d=>d.Count());
                                    decimal Weight(XHistorical r)
                                    {
                                        return NativeEconomicActionInformationWeights.Affinity(r.State.Features,state.Features,XInformationKind(model))!.Value/
                                            byDay[r.Outcome!.AvailableAt/InfoDay];
                                    }
                                    var samples=selected.Select(r=>new NativeWeightedActionOutcome(r.Outcome!,Weight(r))).ToArray();
                                    var forecast=NativeEconomicActionLearning.Estimate(samples,action.ComparableTargetKey,at);
                                    if(forecast is null)continue;
                                    if(forecast.LatestAvailableAt>=at)throw new InvalidDataException("ACTION_PREMATURE_LEARNING");
                                    decimal? diagnostic=selected.All(r=>r.Diagnostic is not null)
                                        ?selected.Sum(r=>Weight(r)*r.Diagnostic!.Net)/samples.Sum(s=>s.Weight):null;
                                    var f=new NForecast(g.Geometry with {ExpectedBars=forecast.MeanHeldHours},
                                        forecast.Gross,forecast.Spread,forecast.Slippage,forecast.Conversion,forecast.Commission,
                                        forecast.Funding,forecast.Net,forecast.MeanUncertainty,forecast.MeanLoss,forecast.ObservedWorstLoss,
                                        forecast.Rows,forecast.Days,forecast.LatestAvailableAt);
                                    var value=new XChosen(model,f,forecast,g.Role,diagnostic,samples);
                                    if(model!="ACTION_PRIOR")
                                    {
                                        var prior=NativeEconomicActionLearning.Estimate(selected.Select(r=>new NativeWeightedActionOutcome(r.Outcome!,
                                            1m/byDay[r.Outcome!.AvailableAt/InfoDay])),action.ComparableTargetKey,at)!;
                                        gridInformation.Add((model,g,forecast,prior));
                                    }
                                    if(best is null||value.Forecast.Lower>best.Forecast.Lower||
                                        value.Forecast.Lower==best.Forecast.Lower&&g.Geometry.Risk<best.Forecast.Geometry.Risk)best=value;
                                }
                                if(best is null){Count(model+"/ACTION_SUPPORT_INSUFFICIENT");continue;}
                                var row=TRow(evidence,market,state,h,phase,model,best.Forecast,0m,null,null);
                                candidates.Add(row);chosen.Add(best);Count(model+"/EVALUABLE");if(row.Selected)Count(model+"/SELECTED");
                                if(at/InfoHour%24==0)
                                {
                                    var rebuilt=new NativeUnifiedCloudParityAdapter().EstimateActionTarget(best.Samples.Reverse().ToArray(),
                                        best.Native.TargetKey,at);
                                    if(rebuilt!=best.Native)throw new InvalidDataException("ACTION_AUTHENTIC_STATELESS_COMPONENT_PARITY");
                                    Count(model+"/AUTHENTIC_STATELESS_FORECAST_PARITY");
                                }
                                support.Add(new{model,Symbol=symbol,H=h,At=at,best.Role,best.Native.Rows,best.Native.Days,
                                    best.Native.EffectiveRows,best.Native.EffectiveDays,best.Native.LatestAvailableAt,
                                    ForecastNet=best.Native.Net,ObservedWorstLoss=best.Native.ObservedWorstLoss,
                                    TargetKey=best.Native.TargetKey,CurrentAction=simulator.Action(state,h,new(best.Role,best.Forecast.Geometry),2).Identity,
                                    Selected=row.Selected});
                            }
                        }
                        // Attach/report outcomes only after this origin's causal decisions.
                        pathIndex.TryGetValue(state.Origin,out var path);
                        foreach(var g in grid)
                        {
                            var action=simulator.Action(state,h,g,2);
                            var realized=simulator.Realize(action);
                            foreach(var pair in gridInformation.Where(p=>p.Geometry.Role==g.Role&&p.Geometry.Geometry.Side==g.Geometry.Side))
                                information.Add(new(spec.Label,phase,pair.Model,symbol,at,h,g.Role,g.Geometry.Side,
                                    pair.Forecast.Rows,pair.Forecast.Days,pair.Forecast.Net,pair.Prior.Net,
                                    pair.Forecast.PositiveProbability,pair.Prior.PositiveProbability,pair.Forecast.Lower,pair.Prior.Lower,
                                    realized.Outcome?.ProtectionPathComplete==true?realized.Outcome.Net:null,realized.Outcome?.AvailableAt));
                            JMoney? diagnostic=null;
                            if(path is not null)
                            {
                                var jy=JRealize(path,g.Geometry.Side,g.Geometry.Target,g.Geometry.Risk);
                                diagnostic=SIndividual(evidence,null,market,at,g.Geometry.Side,jy.Step,2).Money;
                            }
                            else Count(symbol+"/PRICE_TARGET_MISSING_NATIVE_ACTION_RETAINED");
                            if(!bank.TryGetValue((g.Role,g.Geometry.Side),out var list))bank.Add((g.Role,g.Geometry.Side),list=new());
                            list.Add(new(state,g.Role,action,realized.Outcome,diagnostic,realized.Status));
                            Count(symbol+"/TARGET/"+realized.Status);
                            foreach(var best in chosen.Where(c=>c.Role==g.Role&&c.Forecast.Geometry.Side==g.Geometry.Side))
                            {
                                var row=candidates.Last(r=>r.Symbol==symbol&&r.H==h&&r.At==at&&r.Model==best.Model);
                                var outcome=realized.Outcome;
                                scored.Add(new(spec.Label,phase,best.Model,symbol,at,h,g.Role,g.Geometry.Side,best.Native,
                                    best.Diagnostic,outcome?.ProtectionPathComplete==true?outcome.Gross:null,
                                    outcome?.ProtectionPathComplete==true?outcome.Net:null,outcome?.AvailableAt,row.Selected,g.Geometry.Target,g.Geometry.Risk));
                                targets.Add(new{Model=best.Model,Symbol=symbol,H=h,At=at,g.Role,Action=action,
                                    Outcome=outcome,realized.Status,DiagnosticTarget=diagnostic,ConditionalOnValidSupportedFill=true,
                                    CommonPortfolioAdmissionNotAssumed=true,HistoricalPolicyOutcomeReusedAsCounterfactual=false});
                            }
                        }
                    }
                    identities.Add(new{Symbol=symbol,H=h,Rows=bank.Values.Sum(x=>x.Count),
                        Supported=bank.Values.Sum(x=>x.Count(r=>r.Outcome?.ProtectionPathComplete==true&&r.Outcome.Net.HasValue)),
                        GeometryRoles=bank.Count,PriorUnusedFeatureGateRemoved=true});
                }
                Console.WriteLine("EXECUTABLE_ACTION_SYMBOL_COMPLETE "+spec.Label+" "+symbol);
            }
            string local=Path.Combine(dir,spec.Label);Directory.CreateDirectory(local);
            XWriteShards(local,"paired-information",information.Where(x=>x.Source==spec.Label));
            XWriteShards(local,"forecasts",scored.Where(x=>x.Source==spec.Label));
            File.WriteAllBytes(Path.Combine(local,"provisional-counters.json"),JsonSerializer.SerializeToUtf8Bytes(new{Source=spec.Label,
                Coverage=coverage,IdentityInventory=identities,PolicyBooksPendingValidation=true},Json));
            File.WriteAllBytes(Path.Combine(local,"eligibility.json"),JsonSerializer.SerializeToUtf8Bytes(eligibility,Json));
            XWriteShards(local,"targets",targets);
            XWriteShards(local,"support",support);
            var books=NRunBooks(input,evidence,candidates.ToArray(),local,models,tape,funding,FactorialFileSha(manifestPath));
            var targetIndex=targets.Select(x=>JsonSerializer.SerializeToElement(x,Json))
                .ToDictionary(x=>(Model:x.GetProperty("Model").GetString()!,Symbol:x.GetProperty("Symbol").GetString()!,
                    H:x.GetProperty("H").GetInt32(),At:x.GetProperty("At").GetInt64()));
            var parity=new List<object>();
            foreach(string model in models)
            {
                string file=Path.Combine(local,"book-"+model+"-S2.json");
                if(!File.Exists(file))continue;
                using var book=JsonDocument.Parse(File.ReadAllBytes(file));
                foreach(var fragment in book.RootElement.GetProperty("Closed").EnumerateArray())
                {
                    string id=fragment.GetProperty("PositionId").GetString()!;var origin=NPositionOrigin(id);
                    if(!targetIndex.TryGetValue((model,origin.Symbol,origin.H,origin.At),out var t))throw new InvalidDataException("ACTION_FINANCED_TARGET_IDENTITY_MISSING");
                    var y=t.GetProperty("Outcome");
                    if(y.ValueKind==JsonValueKind.Null){parity.Add(new{PositionId=id,Tested=false,Status=t.GetProperty("Status").GetString()});continue;}
                    bool sameEntry=y.GetProperty("OpenedAt").GetInt64()==fragment.GetProperty("OpenedAt").GetInt64();
                    bool complete=y.GetProperty("ProtectionPathComplete").GetBoolean()&&y.GetProperty("FundingComplete").GetBoolean();
                    decimal? delta=complete?fragment.GetProperty("NetEur").GetDecimal()-y.GetProperty("Net").GetDecimal():null;
                    bool sameClose=y.GetProperty("ClosedAt").GetInt64()==fragment.GetProperty("ClosedAt").GetInt64();
                    parity.Add(new{PositionId=id,Tested=complete,SameEntry=sameEntry,SameClose=sameClose,DeltaNet=delta,
                        ActionIdentity=y.GetProperty("Action").GetProperty("Identity").GetString()});
                    if(complete&&(!sameEntry||!sameClose||Math.Abs(delta!.Value)>1e-14m))
                        throw new InvalidDataException("ACTION_INDIVIDUAL_TARGET_FUNDED_PORTFOLIO_PARITY/"+id+"/"+delta);
                }
            }
            File.WriteAllBytes(Path.Combine(local,"native-target-portfolio-parity.json"),JsonSerializer.SerializeToUtf8Bytes(parity,Json));
            results.Add(new{Source=spec.Label,SourceSha256=spec.SourceSha256,Coverage=coverage,IdentityInventory=identities,
                Eligibility=eligibility,Book=books,AllPeriodsPreviouslyExposed=true,IndependentConfirmation=false});
        }
        var marginal=information.GroupBy(x=>(x.Source,x.Phase,x.Model,x.H)).Select(group=>{
            var a=group.Where(x=>x.ActualNet.HasValue).ToArray();
            return new{group.Key.Source,group.Key.Phase,group.Key.Model,group.Key.H,ForecastPairs=group.Count(),
                NativeTargetPairs=a.Length,DistinctOrigins=a.Select(x=>(x.Symbol,x.At)).Distinct().Count(),
                DistinctDays=a.Select(x=>x.At/InfoDay).Distinct().Count(),
                IncrementalMseImprovement=a.Length==0?(decimal?)null:a.Average(x=>JSq(x.PriorSameSupportNet-x.ActualNet!.Value)-JSq(x.ForecastNet-x.ActualNet!.Value)),
                IncrementalBrierImprovement=a.Length==0?(decimal?)null:a.Average(x=>JSq(x.PriorProbability-(x.ActualNet>0m?1m:0m))-JSq(x.Probability-(x.ActualNet>0m?1m:0m))),
                ChangedPositiveLowerDecisions=a.Count(x=>(x.Lower>0m)!=(x.PriorLower>0m)),
                IsolatedSignedDecisionValue=a.Sum(x=>((x.Lower>0m?1m:0m)-(x.PriorLower>0m?1m:0m))*x.ActualNet!.Value),
                SameTrainingOriginsAndMatureEconomicTarget=true,SameGeometry=true,SameDayWeightsBeforeAffinity=true,
                OriginGeometryPairsNotIndependent=true,IsolatedDecisionValueIsNotPortfolioProfit=true};
        }).ToArray();
        foreach(var group in information.GroupBy(x=>(x.Source,x.Symbol)))
        {
            string local=Path.Combine(dir,group.Key.Source);Directory.CreateDirectory(local);
            string name="paired-information-"+TTextSha(group.Key.Symbol)[..12]+".json";
            XWriteShards(local,name[..^5],group);
        }
        var metrics=scored.GroupBy(s=>(s.Source,s.Phase,s.Model,s.H)).Select(group=>{
            var a=group.Where(s=>s.ActualNet.HasValue).ToArray();
            var paired=a.Where(s=>s.DiagnosticForecastSameSupport.HasValue).ToArray();
            return new{group.Key.Source,group.Key.Phase,group.Key.Model,group.Key.H,Forecasts=group.Count(),
                SupportedNativeTargets=a.Length,Selected=group.Count(s=>s.Selected),
                NativeTargetMse=a.Length==0?(decimal?)null:a.Average(s=>JSq(s.Forecast.Net-s.ActualNet!.Value)),
                NativeTargetMeanError=a.Length==0?(decimal?)null:a.Average(s=>s.Forecast.Net-s.ActualNet!.Value),
                PositiveProbabilityBrier=a.Length==0?(decimal?)null:a.Average(s=>JSq(s.Forecast.PositiveProbability-(s.ActualNet>0m?1m:0m))),
                PairedDefinitionBridge=paired.Length,
                NativeTargetMsePaired=paired.Length==0?(decimal?)null:paired.Average(s=>JSq(s.Forecast.Net-s.ActualNet!.Value)),
                DiagnosticForecastAgainstNativeTargetMsePaired=paired.Length==0?(decimal?)null:paired.Average(s=>JSq(s.DiagnosticForecastSameSupport!.Value-s.ActualNet!.Value)),
                ZeroAgainstNativeTargetMse=paired.Length==0?(decimal?)null:paired.Average(s=>JSq(s.ActualNet!.Value)),
                DefinitionBridgeIsNotOriginalDiagnosticForecastError=true};
        }).ToArray();
        XWriteShards(dir,"forecasts",scored);
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=manifest.Study,ManifestSha256=FactorialFileSha(manifestPath),
            Sources=results,Metrics=metrics,MarginalInformation=marginal,Models=models,MinimumRows=24,MinimumDays=5,
            CommonNativeActionIdentity=true,StatelessTargetLearningKernel=true,NativeActionLearningRequiresFutureMarketPath=false,NativeInformationWeightsSharedInCore=true,FullStatelessProductCertified=false,
            NativeSeconds=watch.Elapsed.TotalSeconds,PeakWorkingSetBytes=Process.GetCurrentProcess().PeakWorkingSet64,
            ManagementCounterfactualHoldImplemented=false,FullTypedFundingParityCertified=false,
            ContinuousDrawdownCertified=false,OperationalQualification=false,IndependentConfirmation=false,
            HistoricalTariffCertified=false,ActualFillCertified=false,Orders=0,SourceBrokerRequests=0,CloudActivated=false},Json));
        return 0;
    }
}
