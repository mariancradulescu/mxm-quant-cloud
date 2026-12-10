using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string SupportAuditStudy="OWNER_MONETARY_SUPPORT_AUDIT_1";
    sealed record SPart(JMoney? Money,string Status);
    sealed record SSource(string Label,string Source,string Plan,string TickDirectory,string SourceSha256);
    sealed record SManifest(SSource[] Sources,string FrozenBook,string FrozenRisk,string FrozenSelection);
    sealed record SDecision(string Source,string Phase,string Symbol,int H,long At,int UtcSession,
        string Construction,int RawRows,int SupportedRows,int Days,decimal EffectiveRows,decimal EffectiveDays,
        decimal? OldestOriginHours,decimal? NewestOriginHours,decimal? MaximumGapHours,
        bool CurrentMoneyKnown,bool Evaluable,string Status);
    sealed record SDirectional(string Source,string Phase,string Symbol,int H,long At,int Side,int Step,
        int Raw168Common,int Raw168Individual,int Supported168Individual,int Supported168WithTape,
        int DaysIndividual,int DaysWithTape,string Current,string RawCurrent,bool CurrentMoneyKnown,bool RawCurrentMoneyKnown);
    static JPath[] SSelect(JPath[] matured,ISet<long> money,long at,string construction)
    {
        IEnumerable<JPath> q=matured;
        if(construction=="RAW168_THEN_COMMON")return q.TakeLast(168).Where(x=>money.Contains(x.State.Origin)).ToArray();
        if(construction=="COMMON168_168H")q=q.Where(x=>at-x.State.Origin<=168*InfoHour);
        else if(construction=="COMMON168_336H")q=q.Where(x=>at-x.State.Origin<=336*InfoHour);
        else if(construction!="COMMON168")throw new InvalidDataException("SUPPORT_CONSTRUCTION");
        return q.Where(x=>money.Contains(x.State.Origin)).TakeLast(168).ToArray();
    }
    static SourceQuote? SQuote(EerEvidence evidence,EerProtectionTape? tape,string symbol,long at,out string status)
    {
        var a=evidence.At(symbol,at);if(!JFresh(a,at))a=null;
        var b=tape?.QuoteAt(symbol,at);
        if(a is not null&&b is not null&&(a.BidAt==b.BidAt&&a.Bid!=b.Bid||a.AskAt==b.AskAt&&a.Ask!=b.Ask))
        {status="CONTRADICTORY_SAME_TIMESTAMP_QUOTE";return null;}
        var q=a is null?b:b is null?a:Math.Min(a.BidAt,a.AskAt)>=Math.Min(b.BidAt,b.AskAt)?a:b;
        status=q is null?"FRESH_BID_ASK_PAIR_MISSING":"SUPPORTED";
        return q;
    }
    static LedgerQuote? SCurrent(EerEvidence evidence,EerProtectionTape? tape,EerMarket market,long at,int cost,int side,out string status,bool valuationOnly=false,bool heldExit=false)
    {
        status="DATED_TERMS_MISSING";
        if(market.Market.DatedDevelopment is not { } terms)return null;
        if(terms.Contract.ObservedAtUtcMs>at){status="TERMS_NOT_AVAILABLE_AT_DECISION";return null;}
        if(valuationOnly&&heldExit)throw new ArgumentException("AMBIGUOUS_QUOTE_AUTHORITY");
        if(!valuationOnly)
        {
            bool allowed=heldExit
                ?NativeDirectionalEligibility.AllowsHeldClose(terms.TradingMode,market.Market.EnabledAtCapture,side)
                :side==0?terms.TradingMode==0&&market.Market.EnabledAtCapture==true
                :NativeDirectionalEligibility.Allows(terms.TradingMode,market.Market.EnabledAtCapture,terms.ShortAllowed,side);
            if(!allowed){status=heldExit?"HELD_CLOSE_NOT_PERMITTED":
                terms.TradingMode!=0?"TRADING_MODE_NOT_FULL":market.Market.EnabledAtCapture!=true?
                market.Market.EnabledAtCapture is null?"ENABLED_STATUS_UNKNOWN":"SYMBOL_DISABLED":"SHORT_NOT_ALLOWED";return null;}
        }
        var raw=SQuote(evidence,tape,market.Market.Name,at,out status);if(raw is null)return null;
        var c=terms.Contract;decimal units=c.MinimumUnits;
        if(units<=0m){status="MINIMUM_UNITS_INVALID";return null;}
        decimal margin=terms.Margin.Where(x=>x.Units>0m).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max()*units;
        if(margin<=0m){status="MARGIN_EVIDENCE_MISSING";return null;}
        var fx=evidence.ConversionAt(c.QuoteAsset,at,false,tape);
        if(fx is null){status="QUOTE_ASSET_FX_UNAVAILABLE/"+c.QuoteAsset;return null;}
        var usd=evidence.ConversionAt("USD",at,false,tape);
        var min=c.MinimumCommissionAsset is { } asset?evidence.ConversionAt(asset,at,false,tape):null;
        decimal stress=cost/2m;
        try
        {
            var q=NativeBrokerContractCosts.QuoteBothDirections(c,new(at,raw.Bid,raw.Ask,fx.CreditToEur,fx.DebitToEur,
                usd?.DebitToEur??0m,min?.DebitToEur,margin,units,(raw.Ask-raw.Bid)*stress)).Quote;
            status="SUPPORTED";
            return q with {LiquidationSlippagePerSide=(q.Ask-q.Bid)*stress,ExitFeePerUnit=q.ExitFeePerUnit*(1m+stress),
                ExitFeeFloor=q.ExitFeeFloor*(1m+stress),SellFeePerUnit=q.SellFeePerUnit*(1m+stress)};
        }
        catch(ArgumentException error){status="CONTRACT_FEE_ROUTE/"+error.Message;return null;}
    }
    static SPart SIndividual(EerEvidence evidence,EerProtectionTape? tape,EerMarket market,long at,int side,int step,int cost)
    {
        var entry=SCurrent(evidence,tape,market,at,cost,side,out string e);
        if(entry is null)return new(null,"ENTRY/"+e);
        long end=at+step*InfoHour;
        var exit=SCurrent(evidence,tape,market,end,cost,side,out string x,heldExit:true);
        if(exit is null)return new(null,"EXIT"+step+"/"+x);
        var terms=market.Market.DatedDevelopment!;decimal units=terms.Contract.MinimumUnits;
        decimal? funding;
        try{funding=Financing(terms,at,end,side,units,t=>evidence.Charge(market.Market.Name,terms.Contract.QuoteAsset,t));}
        catch(ArgumentException error){return new(null,"FINANCING_CONTRACT/"+error.Message);}
        if(funding is null)return new(null,"FINANCING_PRICE_OR_FX_UNKNOWN");
        decimal es=entry.LiquidationSlippagePerSide??0m,xs=exit.LiquidationSlippagePerSide??0m;
        decimal ep=NativeExecutableEconomics.EntryPrice(entry,side,es);
        decimal xp=NativeExecutableEconomics.ExitPrice(side>0?exit.Bid:exit.Ask,side,xs);
        var price=NativeExecutableEconomics.ClosedPriceMoney(entry,exit,side,units,ep,xp,es,xs);
        decimal fee=NativeFundedLedger.Fee(entry,units,side)+NativeFundedLedger.Fee(exit,units,-side);
        decimal signed=funding.Value<0m?funding.Value*(1m+cost/2m):funding.Value;
        decimal net=NativeExecutableEconomics.EstimateNet(entry,exit,side,units,ep,side>0?exit.Bid:exit.Ask,xs)+signed;
        if(Math.Abs(net-(price.Gross-price.Spread-price.Slippage-price.Conversion-fee+signed))>1e-18m)
            throw new InvalidDataException("SUPPORT_INDIVIDUAL_MONETARY_IDENTITY");
        decimal reference=(exit.EurCredit+exit.EurDebit)/2m;
        decimal bidask=side*units*((side>0?exit.Bid:exit.Ask)-(side>0?entry.Ask:entry.Bid))*reference;
        return new(new(price.Gross,bidask,price.Spread,price.Slippage,price.Conversion,fee,signed,net),"SUPPORTED");
    }
    static decimal SEss(IEnumerable<decimal> weights)
    {
        var w=weights.ToArray();decimal mass=w.Sum();return mass==0m?0m:mass*mass/w.Sum(x=>x*x);
    }
    public static int MonetarySupportProof()
    {
        var state=new NativePartialPriceState("X",100,1m,1m,new decimal?[9]);
        var paths=Enumerable.Range(1,200).Select(i=>new JPath(state with{Origin=i},i+1,Array.Empty<JBar>(),1m,1m)).ToArray();
        var supported=Enumerable.Range(1,32).Select(i=>(long)i).ToHashSet();
        if(SSelect(paths,supported,1000,"RAW168_THEN_COMMON").Length!=0||
            SSelect(paths,supported,1000,"COMMON168").Length!=32||
            SEss(new[]{1m,1m,1m})!=3m)
            throw new InvalidDataException("SUPPORT_FILTER_BEFORE_AFTER_TAKE_LITERAL");
        var old=paths.Select(p=>p with{State=p.State with{Origin=p.State.Origin-400*InfoHour}}).ToArray();
        var oldIds=old.Select(p=>p.State.Origin).ToHashSet();
        if(SSelect(old,oldIds,0,"COMMON168_336H").Length!=0||SSelect(old,oldIds,0,"COMMON168").Length!=168)
            throw new InvalidDataException("SUPPORT_TEMPORAL_AGE_NOT_ROW_COUNT");
        return JointNetProof();
    }
    public static int RunMonetarySupportAudit(string manifestPath,string output)
    {
        var watch=Stopwatch.StartNew();
        var manifest=JsonSerializer.Deserialize<SManifest>(File.ReadAllBytes(manifestPath),Json)!;
        var reports=new List<object>();var decisions=new List<SDecision>();var directions=new List<SDirectional>();var components=new Dictionary<string,long>();
        void Count(string s)=>components[s]=components.GetValueOrDefault(s)+1;
        string[] constructions={"RAW168_THEN_COMMON","COMMON168","COMMON168_168H","COMMON168_336H"};
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("SUPPORT_SOURCE_SHA");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(spec.Plan),Json)!;
            if(plan.Start!=input.Start||plan.End!=input.End||plan.SourceProtocolSha256!=input.ProtocolSha256||
                plan.EvidenceManifestSha256!=input.EvidenceManifestSha256)throw new InvalidDataException("SUPPORT_PLAN_BINDING");
            var evidence=new EerEvidence(input);
            using var tape=new EerProtectionTape(spec.TickDirectory);
            var rawEvidence=new EerEvidence(input){ValuationTape=tape};
            var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray());
            int originalRequested=0,originalEvaluable=0,originalInsufficient=0,originalCurrentUnknown=0;
            var inventory=new List<object>();
            foreach(var market in input.Markets)
            {
                string symbol=market.Market.Name;var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(symbol,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().Where(x=>x.Features.Take(5).All(f=>f.HasValue)).OrderBy(x=>x.Origin).ToArray();
                var cache=new Dictionary<(long Origin,int Side,int Step,int Cost,bool Raw),SPart>();
                SPart Part(long origin,int side,int step,int cost,bool raw)
                {
                    var key=(origin,side,step,cost,raw);
                    if(!cache.TryGetValue(key,out var v))cache.Add(key,v=SIndividual(raw?rawEvidence:evidence,raw?tape:null,market,origin+EurOffset,side,step,cost));
                    return v;
                }
                foreach(int h in new[]{1,2})
                {
                    var history=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
                    var common=new HashSet<long>();var individualCommon=new HashSet<long>();var rawCommon=new HashSet<long>();
                    var bySideStep=new Dictionary<(int Side,int Step,bool Raw),HashSet<long>>();
                    foreach(int side in new[]{1,-1})foreach(int step in Enumerable.Range(1,h))foreach(bool raw in new[]{false,true})
                        bySideStep[(side,step,raw)]=new();
                    foreach(var path in history)
                    {
                        long origin=path.State.Origin;
                        var quotes=JQuotes(evidence,symbol,origin+EurOffset,h);
                        var original=quotes is null?null:JMoneyBoth(evidence,market,quotes,origin+EurOffset,h,out _);
                        if(original is not null)common.Add(origin);
                        bool all=true,allRaw=true;
                        foreach(int side in new[]{1,-1})foreach(int step in Enumerable.Range(1,h))
                        {
                            foreach(bool raw in new[]{false,true})
                            {
                                var p0=Part(origin,side,step,0,raw);var p2=Part(origin,side,step,2,raw);
                                bool ok=p0.Money is not null&&p2.Money is not null;
                                if(ok)bySideStep[(side,step,raw)].Add(origin);
                                if(!raw)all&=ok;else allRaw&=ok;
                                if(!ok)Count(spec.Label+"/"+symbol+"/H"+h+"/"+side+"/STEP"+step+"/"+(raw?"RAW_TAPE":"AGGREGATE")+"/"+(p2.Money is null?p2.Status:p0.Status));
                                if(!raw&&original is not null&&p0.Money is not null&&p2.Money is not null)
                                {
                                    if(Math.Abs(p0.Money.Net-original.Values[(side,step,0)].Net)>1e-18m||
                                       Math.Abs(p2.Money.Net-original.Values[(side,step,2)].Net)>1e-18m)
                                        throw new InvalidDataException("SUPPORT_COMMON_MONETARY_PARITY");
                                }
                            }
                        }
                        if(all)individualCommon.Add(origin);if(allRaw)rawCommon.Add(origin);
                    }
                    var sourceDecisions=states.Where(x=>x.Origin+EurOffset>=input.Start&&x.Origin+EurOffset<input.End&&
                        x.Origin+h*InfoHour<input.End&&!(x.Origin+EurOffset<plan.EvaluationFrom&&x.Origin+h*InfoHour>=plan.EvaluationFrom)).ToArray();
                    foreach(var state in sourceDecisions)
                    {
                        long at=state.Origin+EurOffset;bool registered=at>=plan.SelectionFrom;
                        string phase=!registered?"PREVIOUSLY_EXPOSED_TRANSFER_WINDOW":at<plan.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                        var matured=history.Where(p=>p.AvailableAt+EurOffset<at&&p.State.Origin<state.Origin).ToArray();
                        var before=matured.TakeLast(168).ToArray();
                        var current=NCurrent(evidence,market,at,2);
                        string currentReason;
                        SCurrent(evidence,null,market,at,2,-1,out currentReason);
                        foreach(string construction in constructions)
                        {
                            var selected=SSelect(matured,common,at,construction);
                            int days=selected.Select(p=>(p.AvailableAt+EurOffset)/InfoDay).Distinct().Count();
                            bool enough=selected.Length>=24&&days>=5;
                            string why=!enough?"MATURE_MONETARY_SUPPORT_INSUFFICIENT":current is null?"CURRENT/"+currentReason:"EVALUABLE";
                            var weights=selected.Length==0?Array.Empty<JWeighted>():JWeights(selected,state,true);
                            bool evaluate=enough&&current is not null;
                            if(evaluate)
                            {
                                var pw=JWeights(selected,state,false);
                                if(JQuantile(pw.Select(w=>(w.Path.Up,w.Weight)),.5m)<=0m||JQuantile(pw.Select(w=>(w.Path.Down,w.Weight)),.5m)<=0m||NGrid(weights).Length==0)
                                {evaluate=false;why="REFERENCE_GEOMETRY_UNSUPPORTED";}
                            }
                            var origins=selected.Select(p=>p.State.Origin).OrderBy(x=>x).ToArray();
                            decimal? gap=origins.Length<2?null:origins.Skip(1).Zip(origins,(a,b)=>(a-b)/(decimal)InfoHour).Max();
                            decisions.Add(new(spec.Label,phase,symbol,h,at,(int)(at/InfoHour%24/4)*4,construction,before.Length,selected.Length,days,
                                SEss(weights.Select(w=>w.Weight)),SEss(weights.GroupBy(w=>(w.Path.AvailableAt+EurOffset)/InfoDay).Select(g=>g.Sum(w=>w.Weight))),
                                origins.Length==0?null:(at-origins[0])/(decimal)InfoHour,origins.Length==0?null:(at-origins[^1])/(decimal)InfoHour,gap,current is not null,evaluate,why));
                            if(registered&&construction=="RAW168_THEN_COMMON")
                            {
                                originalRequested++;if(evaluate)originalEvaluable++;
                                else if(!enough)originalInsufficient++;else if(current is null)originalCurrentUnknown++;
                            }
                        }
                        foreach(int side in new[]{1,-1})
                        {
                            var now=SCurrent(evidence,null,market,at,2,side,out string nowReason);
                            var rawNow=SCurrent(rawEvidence,tape,market,at,2,side,out string rawReason);
                            foreach(int step in Enumerable.Range(1,h))
                            {
                                var own=before.Where(p=>bySideStep[(side,step,false)].Contains(p.State.Origin)).ToArray();
                                var own168=matured.Where(p=>bySideStep[(side,step,false)].Contains(p.State.Origin)).TakeLast(168).ToArray();
                                var ownRaw=matured.Where(p=>bySideStep[(side,step,true)].Contains(p.State.Origin)).TakeLast(168).ToArray();
                                directions.Add(new(spec.Label,phase,symbol,h,at,side,step,
                                    before.Count(p=>common.Contains(p.State.Origin)),own.Length,own168.Length,ownRaw.Length,
                                    own168.Select(p=>(p.AvailableAt+EurOffset)/InfoDay).Distinct().Count(),
                                    ownRaw.Select(p=>(p.AvailableAt+EurOffset)/InfoDay).Distinct().Count(),
                                    nowReason,rawReason,now is not null,rawNow is not null));
                            }
                        }
                    }
                    inventory.Add(new{Symbol=symbol,H=h,PricePaths=history.Length,OriginalCommon=common.Count,
                        IndividualReassembledCommon=individualCommon.Count,RawTapeReassembledCommon=rawCommon.Count,
                        ByDirectionStep=bySideStep.Select(k=>new{Side=k.Key.Side,Step=k.Key.Step,RawTape=k.Key.Raw,Supported=k.Value.Count})});
                }
                Console.WriteLine("SUPPORT_AUDIT_SYMBOL_COMPLETE "+spec.Label+" "+symbol);
            }
            if(spec.Label=="CURRENT_EXPOSED"&&(originalRequested!=34477||originalEvaluable!=7219||originalInsufficient!=25493||originalCurrentUnknown!=1765))
                throw new InvalidDataException("SUPPORT_ORIGINAL_COVERAGE_REPRODUCTION");
            reports.Add(new{Source=spec.Label,SourceSha256=spec.SourceSha256,Range=new{input.Start,plan.SelectionFrom,plan.EvaluationFrom,input.End},
                OriginalRequested=originalRequested,OriginalEvaluable=originalEvaluable,OriginalInsufficient=originalInsufficient,OriginalCurrentUnknown=originalCurrentUnknown,
                Inventory=inventory,RawTickStorage=tape.StorageFootprint(),
                SourceTimelines=input.Tapes.Select(t=>new{Symbol=t.Name,Rows=t.Quotes.Length,First=t.Quotes.Length==0?(long?)null:t.Quotes.Min(q=>q.At),Last=t.Quotes.Length==0?(long?)null:t.Quotes.Max(q=>q.At)}),
                RegimeInformation=input.Markets.SelectMany(m=>m.Market.H1.Where(b=>b.CloseAt>=input.Start&&b.CloseAt<input.End).GroupBy(b=>b.CloseAt/(7*InfoDay))
                    .Select(g=>new{Symbol=m.Market.Name,WeekIndex=g.Key,Bars=g.Count(),First=g.OrderBy(b=>b.CloseAt).First().Close,Last=g.OrderBy(b=>b.CloseAt).Last().Close,
                        ClosedBarOnly=true,AlreadyExposed=true})),IndependentConfirmation=false});
            if(spec.Label=="CURRENT_EXPOSED")SConservedTickTargets(input,tape,manifest.FrozenBook,manifest.FrozenRisk,manifest.FrozenSelection,Path.GetDirectoryName(Path.GetFullPath(output))!);
        }
        var dir=Path.GetDirectoryName(Path.GetFullPath(output))!;Directory.CreateDirectory(dir);
        var shards=new List<object>();var shardDir=Path.Combine(dir,"coverage");Directory.CreateDirectory(shardDir);
        foreach(var group in decisions.GroupBy(x=>(x.Source,x.Symbol)))
        {
            string file=group.Key.Source+"-"+GeneralSha(System.Text.Encoding.UTF8.GetBytes(group.Key.Symbol))[..12]+".json";
            string path=Path.Combine(shardDir,file);File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(group.ToArray(),Json));
            shards.Add(new{group.Key.Source,group.Key.Symbol,File="coverage/"+file,Rows=group.Count(),Sha256=FactorialFileSha(path)});
        }
        File.WriteAllBytes(Path.Combine(dir,"coverage-index.json"),JsonSerializer.SerializeToUtf8Bytes(shards,Json));
        var directionShards=new List<object>();
        foreach(var group in directions.GroupBy(x=>(x.Source,x.Symbol)))
        {
            string file="directions-"+group.Key.Source+"-"+GeneralSha(System.Text.Encoding.UTF8.GetBytes(group.Key.Symbol))[..12]+".json";
            string path=Path.Combine(shardDir,file);File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(group.ToArray(),Json));
            directionShards.Add(new{group.Key.Source,group.Key.Symbol,File="coverage/"+file,Rows=group.Count(),Sha256=FactorialFileSha(path)});
        }
        File.WriteAllBytes(Path.Combine(dir,"directional-support-index.json"),JsonSerializer.SerializeToUtf8Bytes(directionShards,Json));
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=SupportAuditStudy,Sources=reports,Components=components,
            Coverage=decisions.GroupBy(r=>(r.Source,r.Phase,r.H,r.Construction)).Select(g=>new{g.Key.Source,g.Key.Phase,g.Key.H,g.Key.Construction,
                Requested=g.Count(),Evaluable=g.Count(r=>r.Evaluable),Insufficient=g.Count(r=>r.SupportedRows<24||r.Days<5),
                CurrentUnknown=g.Count(r=>r.Status.StartsWith("CURRENT/",StringComparison.Ordinal)),MeanSupported=g.Average(r=>(decimal)r.SupportedRows),
                MeanEffective=g.Average(r=>r.EffectiveRows),MeanDays=g.Average(r=>(decimal)r.Days),MaximumOriginAgeHours=g.Max(r=>r.OldestOriginHours)}),
            DirectionalSupport=directions.GroupBy(r=>(r.Source,r.Phase,r.Symbol,r.H,r.Side,r.Step,r.Current,r.RawCurrent)).Select(g=>new{
                g.Key.Source,g.Key.Phase,g.Key.Symbol,g.Key.H,g.Key.Side,g.Key.Step,g.Key.Current,g.Key.RawCurrent,Appearances=g.Count(),
                MeanRawCommon=g.Average(x=>(decimal)x.Raw168Common),MeanRawIndividual=g.Average(x=>(decimal)x.Raw168Individual),
                MeanSupported168Individual=g.Average(x=>(decimal)x.Supported168Individual),MeanSupported168WithTape=g.Average(x=>(decimal)x.Supported168WithTape),
                IndividualEnough=g.Count(x=>x.Supported168Individual>=24&&x.DaysIndividual>=5),
                WithTapeEnough=g.Count(x=>x.Supported168WithTape>=24&&x.DaysWithTape>=5)}),
            DetailedCoverage=decisions.GroupBy(r=>(r.Source,r.Phase,r.Symbol,r.H,r.UtcSession,r.Construction,r.Status)).Select(g=>new{g.Key.Source,g.Key.Phase,g.Key.Symbol,g.Key.H,g.Key.UtcSession,g.Key.Construction,g.Key.Status,Count=g.Count(),MeanSupported=g.Average(x=>(decimal)x.SupportedRows),MeanEffective=g.Average(x=>x.EffectiveRows),MeanDays=g.Average(x=>(decimal)x.Days)}),
            RawFundingAdapterChanged=false,NativeSeconds=watch.Elapsed.TotalSeconds,PeakWorkingSetBytes=Process.GetCurrentProcess().PeakWorkingSet64,
            ManifestSha256=FactorialFileSha(manifestPath),FutureOutcomeAvailabilityUsedForSelection=false,
            MinimumRows=24,MinimumDays=5,IndependentConfirmation=false,PolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
