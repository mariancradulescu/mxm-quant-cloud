using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string JointNetStudy="OWNER_JOINT_NET_CAPITAL_1";
    sealed record NHistory(JPath Path,JMoneySet Money);
    sealed record NForecast(JGeometry Geometry,decimal Gross,decimal Spread,decimal Slippage,decimal Conversion,
        decimal Commission,decimal Funding,decimal Net,decimal Uncertainty,decimal MeanLoss,decimal ObservedWorstLoss,
        int MatureRows,int MatureDays,long LatestEvidenceAt)
    {
        public decimal Lower=>Net-Uncertainty;
        public decimal? ExpectedIntentValue {get;init;}
        public decimal? ExpectedCapitalHours {get;init;}
        // Preserve the original observed component forecasts; this term is
        // an aggregate empirical debit correction, not an invented fee/tariff.
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public decimal? AggregateDebitCorrection {get;init;}
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? ConditionalDistributionIdentity {get;init;}
        public decimal DecisionValue=>ExpectedIntentValue??Lower;
        public bool EndpointOnly {get;init;}
    }
    sealed record NRow(string Phase,int H,string Model,string Symbol,long At,NativePartialPriceState State,
        NForecast Forecast,decimal PriorNetSameTarget,decimal? Margin,decimal? BracketRisk,decimal? ImmediateCost,
        bool Selected,string SelectionStatus,JOutcome? Actual,JMoney? Money0,JMoney? Money2)
    {
        public decimal ReservedRisk=>Math.Max(BracketRisk??0m,Forecast.ObservedWorstLoss);
        public decimal? ProposedUnits {get;init;}
        public int? ScenarioCost {get;init;}
        public string? VolumeEvidenceIdentity {get;init;}
    }
    static bool NEligible(EerMarket market,int side)=>market.Market.DatedDevelopment is { } t&&
        NativeDirectionalEligibility.Allows(t.TradingMode,market.Market.EnabledAtCapture,t.ShortAllowed,side);
    static LedgerQuote? NCurrent(EerEvidence evidence,EerMarket market,long at,int cost,int side=0,bool heldExit=false)
    {
        if(market.Market.DatedDevelopment is not { } terms||terms.Contract.ObservedAtUtcMs>at)return null;
        if(heldExit?!NativeDirectionalEligibility.AllowsHeldClose(terms.TradingMode,market.Market.EnabledAtCapture,side):
            terms.TradingMode!=0||market.Market.EnabledAtCapture!=true||side!=0&&!NEligible(market,side))return null;
        var raw=evidence.At(market.Market.Name,at);if(!JFresh(raw,at))return null;
        var c=terms.Contract;decimal units=c.MinimumUnits;
        decimal margin=terms.Margin.Where(x=>x.Units>0m).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max()*units;
        if(units<=0m||margin<=0m)return null;
        var fx=evidence.ConversionAt(c.QuoteAsset,at,false);if(fx is null)return null;
        var usd=evidence.ConversionAt("USD",at,false);
        var min=c.MinimumCommissionAsset is { } asset?evidence.ConversionAt(asset,at,false):null;
        decimal stress=cost/2m;
        try
        {
            var q=NativeBrokerContractCosts.QuoteBothDirections(c,new(at,raw!.Bid,raw.Ask,fx.CreditToEur,fx.DebitToEur,
                usd?.DebitToEur??0m,min?.DebitToEur,margin,units,(raw.Ask-raw.Bid)*stress)).Quote;
            return q with {LiquidationSlippagePerSide=(q.Ask-q.Bid)*stress,
                ExitFeePerUnit=q.ExitFeePerUnit*(1m+stress),ExitFeeFloor=q.ExitFeeFloor*(1m+stress),
                SellFeePerUnit=q.SellFeePerUnit*(1m+stress)};
        }
        catch(ArgumentException){return null;}
    }
    static decimal NClusterStandardError((decimal Mean,decimal Weight)[] days)
    {
        if(days.Length<2)return 0m;
        if(days.Any(d=>d.Weight<=0m))throw new InvalidDataException("NET_CLUSTER_WEIGHT");
        decimal mass=days.Sum(d=>d.Weight);
        decimal mean=days.Sum(d=>d.Weight*d.Mean)/mass;
        decimal squares=days.Sum(d=>JSq(d.Weight/mass));
        decimal variance=days.Sum(d=>d.Weight/mass*JSq(d.Mean-mean))/(1m-squares);
        return (decimal)Math.Sqrt((double)(variance*squares));
    }
    // Historical cost components have already matured before the new decision.
    // These are conditional empirical EUR forecasts, never future tariffs/FX/fills.
    static NForecast NEstimate(JWeighted[] weights,Dictionary<long,NHistory> history,JGeometry geometry,long at,bool endpoint=false)
    {
        var rows=weights.Select(w=>{
            var h=history[w.Path.State.Origin];
            var y=JRealize(w.Path,geometry.Side,geometry.Target,geometry.Risk,endpoint);
            long available=w.Path.AvailableAt+EurOffset;
            if(available>=at)throw new InvalidDataException("NET_FUTURE_COST_OR_OUTCOME_IN_FIT");
            return (w.Weight,Available:available,Money:h.Money.Values[(geometry.Side,y.Step,2)]);
        }).ToArray();
        decimal mass=rows.Sum(x=>x.Weight);
        decimal Avg(Func<JMoney,decimal> f)=>rows.Sum(x=>x.Weight*f(x.Money))/mass;
        var days=rows.GroupBy(x=>x.Available/InfoDay).Select(g=>(Mean:g.Sum(x=>x.Weight*x.Money.Net)/g.Sum(x=>x.Weight),
            Weight:g.Sum(x=>x.Weight))).ToArray();
        decimal mean=Avg(x=>x.Net),uncertainty=NClusterStandardError(days);
        return new(geometry,Avg(x=>x.Gross),Avg(x=>x.Spread),Avg(x=>x.Slippage),Avg(x=>x.Conversion),
            Avg(x=>x.Commission),Avg(x=>x.Funding),mean,uncertainty,Avg(x=>Math.Max(0m,-x.Net)),
            rows.Max(x=>Math.Max(0m,-x.Money.Net)),rows.Length,days.Length,rows.Max(x=>x.Available)){EndpointOnly=endpoint};
    }
    static JGeometry[] NGrid(JWeighted[] w)
    {
        var result=new List<JGeometry>();
        foreach(int side in new[]{1,-1})
        {
            var ts=new[]{.25m,.5m,.75m}.Select(q=>JQuantile(w.Select(x=>(side>0?x.Path.Up:x.Path.Down,x.Weight)),q)).Where(x=>x>0m).Distinct();
            var rs=new[]{.25m,.5m,.75m}.Select(q=>JQuantile(w.Select(x=>(side>0?x.Path.Down:x.Path.Up,x.Weight)),q)).Where(x=>x>0m).Distinct().ToArray();
            foreach(decimal t in ts)foreach(decimal r in rs)result.Add(JEstimate(w,side,t,r));
        }
        return result.ToArray();
    }
    static NForecast NBest(IEnumerable<NForecast> source,decimal margin,bool productivity=false)
        =>source.OrderByDescending(x=>productivity?x.Lower/((margin+x.ObservedWorstLoss)*x.Geometry.ExpectedBars):x.Lower)
            .ThenBy(x=>x.Geometry.Risk).ThenBy(x=>x.Geometry.Target).ThenByDescending(x=>x.Geometry.Side).First();
    static object? NMetrics(NRow[] all)
    {
        if(all.Length==0)return null;
        var a=all.Where(x=>x.Money0 is not null&&x.Money2 is not null).ToArray();
        decimal W(Func<NRow,decimal> f)=>a.Length==0?0m:JAvg(a,x=>x.At,x=>x.Symbol,f);
        decimal? Raw(Func<NRow,decimal> f)=>a.Length==0?null:a.Average(f);
        var selected=a.Where(x=>x.Selected).ToArray();
        decimal Val(NRow x)=>x.Selected?x.Money2!.Net:0m;
        decimal gross=W(x=>x.Selected?x.Money2!.Gross:0m),net=W(Val);
        var days=a.GroupBy(x=>x.At/InfoDay).Select(g=>new{Day=g.Key,Available=g.Count(),Selected=g.Count(x=>x.Selected),
            Gross=g.Where(x=>x.Selected).Sum(x=>x.Money2!.Gross),Net=g.Sum(Val),Mean=g.Average(Val)}).ToArray();
        var symbols=a.GroupBy(x=>x.Symbol).Select(g=>new{Symbol=g.Key,Available=g.Count(),Selected=g.Count(x=>x.Selected),
            Gross=g.Where(x=>x.Selected).Sum(x=>x.Money2!.Gross),Net=g.Sum(Val),Mean=g.Average(Val)}).ToArray();
        decimal positive=selected.Sum(x=>Math.Max(0m,x.Money2!.Net));
        var top=selected.OrderByDescending(x=>Math.Max(0m,x.Money2!.Net)).Take(10).ToArray();
        decimal? uniformDay=days.Length==0?null:days.Average(x=>x.Mean);
        return new{
            PredecisionAvailable=all.Length,Selected=all.Count(x=>x.Selected),MoneySupport=a.Length,
            SelectedWithoutFutureMoney=all.Count(x=>x.Selected&&(x.Money0 is null||x.Money2 is null)),
            SelectedWithoutClosedPath=all.Count(x=>x.Selected&&x.Actual is null),
            WeightedNetPerAvailable=a.Length==0?(decimal?)null:net,RawNetPerAvailable=Raw(Val),
            WeightedGrossPerAvailable=a.Length==0?(decimal?)null:gross,
            DayBalancedNetPerAvailable=uniformDay,SymbolBalancedNetPerAvailable=symbols.Length==0?(decimal?)null:symbols.Average(x=>x.Mean),
            RawNetPerSelected=selected.Length==0?(decimal?)null:selected.Average(x=>x.Money2!.Net),
            S0WeightedNetPerAvailable=a.Length==0?(decimal?)null:W(x=>x.Selected?x.Money0!.Net:0m),
            WeightedSpread=a.Length==0?(decimal?)null:W(x=>x.Selected?x.Money2!.Spread:0m),WeightedSlippage=a.Length==0?(decimal?)null:W(x=>x.Selected?x.Money2!.Slippage:0m),
            WeightedConversion=a.Length==0?(decimal?)null:W(x=>x.Selected?x.Money2!.Conversion:0m),WeightedCommission=a.Length==0?(decimal?)null:W(x=>x.Selected?x.Money2!.Commission:0m),
            WeightedFundingSigned=a.Length==0?(decimal?)null:W(x=>x.Selected?x.Money2!.Funding:0m),
            Top10PositiveShare=positive==0m?(decimal?)null:top.Sum(x=>Math.Max(0m,x.Money2!.Net))/positive,
            PositiveAboveReservedRiskShare=positive==0m?(decimal?)null:selected.Where(x=>x.Money2!.Net>x.ReservedRisk).Sum(x=>x.Money2!.Net)/positive,
            CurrentMinimumMarginMean=all.Where(x=>x.Margin.HasValue).Select(x=>x.Margin!.Value).DefaultIfEmpty().Average(),
            ExpectedNetMean=JAvg(all,x=>x.At,x=>x.Symbol,x=>x.Forecast.Net),
            SameTargetContextNetMse=a.Length==0?(decimal?)null:W(x=>JSq(x.Forecast.Net-x.Money2!.Net)),
            SameTargetPriorNetMse=a.Length==0?(decimal?)null:W(x=>JSq(x.PriorNetSameTarget-x.Money2!.Net)),
            MseAcrossDifferentPolicyTargetsComparable=false,
            Days=days,Instruments=symbols,
            Top10=top.Select(x=>new{x.Symbol,x.At,Net=x.Money2!.Net,x.ReservedRisk}),
            ConditionalAtMinimumVolume=true,PortfolioProfit=false,UnknownResultsNotImputed=true};
    }
    // Valuation-only marks have no authority to populate the executable book.
    static void NAddHeldValuation(List<LedgerQuote> valuation,LedgerQuote quote,long at,string symbol)
    {
        if(quote.At!=at||quote.Symbol!=symbol||valuation.Any(q=>q.Symbol==symbol))
            throw new InvalidDataException("NET_HELD_VALUATION_IDENTITY");
        valuation.Add(quote);
    }
    public static int JointNetProof()
    {
        // The common native budget keeps missing peak/liquidation distinct
        // from the known EUR90 room of the initial EUR300 book.
        if(NativePortfolioLossBudget.ComputeHeadroom(300m,300m,true,true)!=90m||
            NativePortfolioLossBudget.ComputeHeadroom(300m,null,true,false) is not null||
            NativePortfolioLossBudget.ComputeHeadroom(null,300m,false,true) is not null||
            NativePortfolioLossBudget.ComputeHeadroom(210m,300m,true,true)!=0m)
            throw new InvalidDataException("NET_UNKNOWN_HEADROOM_NOT_ZERO_OR_FORGIVEN_PEAK");
        var state=new NativePartialPriceState("X",100,1m,1m,new decimal?[9]);
        var p=new JPath(state,200,new[]{new JBar(.2m,2m,-2m)},2m,2m);
        foreach(decimal t in new[]{.1m,1m})foreach(decimal r in new[]{.1m,1m})
            if(JRealize(p,1,t,r).Value!=.2m||JRealize(p,1,t,r).Step!=1)
                throw new InvalidDataException("NET_H1_NO_GEOMETRY_EXIT_EFFECT");
        if(NClusterStandardError(new[]{(0m,1m),(2m,1m)})!=1m||
            Math.Abs(JSq(NClusterStandardError(new[]{(0m,1m),(2m,3m)}))-1.25m)>1e-12m||
            NClusterStandardError(new[]{(0m,1m),(2m,3m)})!=NClusterStandardError(new[]{(0m,10m),(2m,30m)}))
            throw new InvalidDataException("NET_CLUSTER_WEIGHTED_MEAN_AND_EFFECTIVE_SAMPLE_LITERAL");
        var g=JEstimate(new[]{new JWeighted(p,1m)},1,1m,1m);
        var high=new NForecast(g,10m,1m,1m,0m,0m,0m,8m,1m,1m,2m,24,5,199);
        var grossOnly=high with {Gross=20m,Commission=15m,Net=3m};
        if(NBest(new[]{grossOnly,high},5m)!=high)throw new InvalidDataException("NET_OBJECTIVE_NOT_GROSS_LITERAL");
        var money=new JMoneySet(new(){[(1,1,2)]=new(10m,9m,1m,1m,0m,0m,0m,8m)});
        bool rejected=false;
        try{NEstimate(new[]{new JWeighted(p,1m)},new(){{100,new(p,money)}},g,200+EurOffset);}
        catch(InvalidDataException){rejected=true;}
        if(!rejected)throw new InvalidDataException("NET_COST_MATURITY_BOUNDARY");

        var q=new LedgerQuote("X",1000,120m,121m,1m,1m,0m,0m,1m){LiquidationSlippagePerSide=0m};
        var executionMarks=new Dictionary<string,LedgerQuote>(StringComparer.Ordinal);
        var valuationMarks=executionMarks.Values.ToList();
        NAddHeldValuation(valuationMarks,q,1000,"X");
        if(executionMarks.ContainsKey("X")||valuationMarks.Count!=1||valuationMarks[0]!=q)
            throw new InvalidDataException("NET_VALUATION_ONLY_NOT_EXECUTABLE");
        bool duplicateValuationRefused=false;
        try{NAddHeldValuation(valuationMarks,q,1000,"X");}
        catch(InvalidDataException){duplicateValuationRefused=true;}
        if(!duplicateValuationRefused)throw new InvalidDataException("NET_HELD_VALUATION_DUPLICATE_GUARD");
        var held=new LedgerPosition("P","X",1,1m,100m,100,1m,1m,0m,q,0m);
        var rs=new NativeRemainingMoneyState(held,q,1000,1000,"S",1m,1m);
        if(NativeRemainingActionEconomics.ConservativeCurrentReserve(rs,10m,true)!=29m||
            NativeRemainingActionEconomics.ConservativeCurrentReserve(rs with {CurrentMark=q with{Bid=90m,Ask=91m}},10m,true)!=10m||
            NativeRemainingActionEconomics.ConservativeCurrentReserve(rs,10m,false) is not null||
            NativeRemainingActionEconomics.ConservativeCurrentReserve(null,10m,true) is not null)
            throw new InvalidDataException("NET_CURRENT_LIQUIDATION_RESERVE_GUARD_LITERAL");
        var nl=new NativeFundedLedger(0);
        var nq=new LedgerQuote("X",100,1m,1.1m,1m,1m,0m,0m,1m);
        var request=new LedgerEvent("request",100,"REQUEST_OPEN","P","X",1,1m,0m,0m,1m,.1m,
            99,99,1,"NATIVE_CONDITIONAL_SELECTION",new string('f',64),new[]{nq});
        nl.Apply(request);
        var malformed=request with {EventId="bad-expiry",At=101,Kind="MODEL_OPEN_INTENT_EXPIRED",
            MarginPerUnit=0m,Quotes=Array.Empty<LedgerQuote>(),Reason="MODEL_UNTRANSMITTED_OPEN_FUNDED_FILL_REJECTED"};
        bool refused=false;
        try{nl.Apply(malformed);}catch(ArgumentException){refused=true;}
        if(!refused||nl.Summary().PendingIntents!=1)throw new InvalidDataException("NET_EXPIRY_GUARD_RETAINED");
        nl.Apply(malformed with {EventId="correct-expiry",SlippagePerSide=NFactSlippage(malformed.Kind,request.SlippagePerSide)});
        if(nl.Summary().PendingIntents!=0||nl.Summary().CashEur!=300m||nl.Summary().CompleteRoundTrips!=0||
            NFactSlippage("OPEN_FILL",request.SlippagePerSide)!=.1m)
            throw new InvalidDataException("NET_UNTRANSMITTED_EXPIRY_HAS_NO_EXECUTION_COST_OR_CASH_EFFECT");
        return 0;
    }
    public static int RunJointNet(string planPath,string sourcePath,string output,string? frozenEvidenceDirectory=null,bool compatibleHistory=false)
    {
        var watch=Stopwatch.StartNew();
        bool attribution=frozenEvidenceDirectory is not null;
        if(attribution&&compatibleHistory)throw new InvalidDataException("FROZEN_ATTRIBUTION_REQUIRES_ORIGINAL_SUPPORT");
        string study=compatibleHistory?"OWNER_JOINT_NET_COMPATIBLE_CAPITAL_2":JointNetStudy;
        var selectionAudit=new List<NSelectionAudit>();
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput input;using(var stream=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(stream,Json)!;
        if(p.Study!=InformationStudy||p.Start!=input.Start||p.End!=input.End||p.SourceProtocolSha256!=input.ProtocolSha256||
            p.EvidenceManifestSha256!=input.EvidenceManifestSha256||!(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End))
            throw new InvalidDataException("NET_ORIGIN_SOURCE");
        var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var panel=new NativePartialPricePanel(series);var evidence=new EerEvidence(input);
        var rows=new List<NRow>();var coverage=new Dictionary<string,long>();
        void Count(string s)=>coverage[s]=coverage.GetValueOrDefault(s)+1;
        foreach(var local in series)
        {
            var market=input.Markets.Single(m=>m.Market.Name==local.Symbol);
            var bars=local.Bars.ToDictionary(x=>x.CloseAt);
            var states=local.Bars.Select(b=>panel.State(local.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                .OfType<NativePartialPriceState>().Where(x=>x.Features.Take(5).All(f=>f.HasValue)).OrderBy(x=>x.Origin).ToArray();
            foreach(int h in new[]{1,2})
            {
                var history=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
                var monetary=new Dictionary<long,NHistory>();
                foreach(var path in history)
                {
                    long start=path.State.Origin+EurOffset;
                    var quotes=JQuotes(evidence,local.Symbol,start,h);if(quotes is null)continue;
                    var m=JMoneyBoth(evidence,market,quotes,start,h,out _);if(m is not null)monetary.Add(path.State.Origin,new(path,m));
                }
                foreach(var x in states)
                {
                    long at=x.Origin+EurOffset,end=x.Origin+h*InfoHour;
                    if(at<p.SelectionFrom||at>=p.End||end>=p.End||at<p.EvaluationFrom&&end>=p.EvaluationFrom)continue;
                    string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                    Count(phase+"/H"+h+"/PREDECISION_REQUESTED");
                    var mature=history.Where(t=>t.AvailableAt+EurOffset<at&&t.State.Origin<x.Origin);
                    var prior=XSelectSupport(mature,t=>monetary.ContainsKey(t.State.Origin),compatibleHistory);
                    if(prior.Length<24||prior.Select(t=>(t.AvailableAt+EurOffset)/InfoDay).Distinct().Count()<5)
                    {Count(phase+"/H"+h+"/MATURE_MONETARY_SUPPORT_INSUFFICIENT");continue;}
                    var current=NCurrent(evidence,market,at,2);
                    if(current is null){Count(phase+"/H"+h+"/CURRENT_MONETARY_CONTEXT_UNKNOWN");continue;}
                    decimal units=market.Market.DatedDevelopment!.Contract.MinimumUnits;
                    decimal margin=current.MarginPerUnit*units;
                    var cw=JWeights(prior,x,true);var pw=JWeights(prior,x,false);
                    if(JQuantile(pw.Select(w=>(w.Path.Up,w.Weight)),.5m)<=0m||
                        JQuantile(pw.Select(w=>(w.Path.Down,w.Weight)),.5m)<=0m)
                    {Count(phase+"/H"+h+"/ENDPOINT_REFERENCE_GEOMETRY_UNSUPPORTED");continue;}
                    var grid=NGrid(cw).Where(g=>NEligible(market,g.Side)).ToArray();if(grid.Length==0){Count(phase+"/H"+h+"/GEOMETRY_UNKNOWN");continue;}
                    var price=grid.OrderByDescending(f=>f.PredictedMean).ThenBy(f=>f.Risk).ThenBy(f=>f.Target).ThenByDescending(f=>f.Side).First();
                    var estimates=grid.Select(g=>NEstimate(cw,monetary,g,at)).ToArray();
                    var net=NBest(estimates,margin);var sameDirection=NBest(estimates.Where(f=>f.Geometry.Side==price.Side),margin);
                    var productivity=NBest(estimates,margin,true);
                    var controls=new[]{
                        ("ENDPOINT_PRIOR",NEstimate(cw,monetary,JChoose(pw,true),at,true)),
                        ("MATCHED_PRICE_PRIOR",NEstimate(cw,monetary,JChoose(pw,false),at)),
                        ("MATCHED_PRICE_CONTEXT",NEstimate(cw,monetary,price,at)),
                        ("NET_FIXED_PRICE_DIRECTION",sameDirection),
                        ("NET_CONTEXT",net),("NET_PRODUCTIVITY",productivity),
                        ("NET_DIRECTION_ONLY",NEstimate(cw,monetary,JEstimate(cw,net.Geometry.Side,price.Target,price.Risk),at)),
                        ("NET_GEOMETRY_ONLY",NEstimate(cw,monetary,JEstimate(cw,price.Side,net.Geometry.Target,net.Geometry.Risk),at))};
                    if(attribution)
                    {
                        controls=NAttributionControls(cw,pw,monetary,grid,estimates,price,margin,at,phase,h,x.Symbol,selectionAudit);
                    }
                    var actual=JReadPath(panel,bars,x,h);var future=monetary.GetValueOrDefault(x.Origin);
                    foreach(var (mode,f) in controls)
                    {
                        var g=f.Geometry;
                        decimal stop=x.Anchor-g.Side*g.Risk*x.Scale,target=x.Anchor+g.Side*g.Target*x.Scale;
                        decimal? risk=null,immediate=null;
                        if(stop>0m&&target>0m)
                        {
                            try
                            {
                                var bracket=NativeExecutableEconomics.Bracket(current,g.Side,units,stop,target,
                                    current.LiquidationSlippagePerSide??0m,current.LiquidationSlippagePerSide??0m);
                                if(g.Side*(bracket.Entry-stop)>0m&&g.Side*(target-bracket.Entry)>0m&&bracket.RiskEur>0m)
                                    risk=bracket.RiskEur;
                                immediate=-NativeExecutableEconomics.EstimateNet(current,current,g.Side,units,bracket.Entry,
                                    g.Side>0?current.Bid:current.Ask,current.LiquidationSlippagePerSide??0m);
                            }
                            catch(ArgumentException){Count(phase+"/H"+h+"/CURRENT_BRACKET_UNSUPPORTED");}
                        }
                        bool priceGate=g.PredictedMean*10000m*x.Scale/x.Anchor>10000m*(current.Ask-current.Bid)/x.Anchor;
                        bool select=NEligible(market,g.Side)&&risk.HasValue&&(NPricePolicy(mode)||mode=="MATCHED_PRICE_PRIOR"?priceGate:f.Lower>0m);
                        var realized=actual is null?null:JRealize(actual,g.Side,g.Target,g.Risk,f.EndpointOnly);
                        JMoney? m0=realized is null?null:future?.Money.Values[(g.Side,realized.Step,0)];
                        JMoney? m2=realized is null?null:future?.Money.Values[(g.Side,realized.Step,2)];
                        rows.Add(new(phase,h,mode,x.Symbol,at,x,f,NEstimate(pw,monetary,g,at,f.EndpointOnly).Net,margin,risk,immediate,
                            select,!risk.HasValue?"INVALID_CURRENT_BRACKET":select?"CONDITIONAL_SELECTED":"WAIT_EXPECTED_VALUE_OR_PRICE_GATE",
                            realized,m0,m2));
                    }
                }
            }
            Console.WriteLine("JOINT_NET_SYMBOL_COMPLETE "+local.Symbol);
        }
        foreach(var group in rows.GroupBy(x=>(x.Phase,x.H,x.Symbol,x.At)))
            if(group.Count()!=(attribution?11:8)||group.Select(x=>x.Money2 is null).Distinct().Count()!=1||
                group.Any(x=>x.Forecast.LatestEvidenceAt>=x.At))
                throw new InvalidDataException("NET_COMMON_CAUSAL_SUPPORT");
        var pairs=(attribution?Array.Empty<NRow>():rows.ToArray()).GroupBy(x=>(x.Phase,x.H)).Select(group=>{
            var all=group.GroupBy(x=>(x.Symbol,x.At)).ToArray();
            var known=all.Where(x=>x.All(r=>r.Money2 is not null)).ToArray();
            decimal? Avg(Func<IGrouping<(string Symbol,long At),NRow>,decimal> f)=>known.Length==0?null:
                JAvg(known,g=>g.Key.At,g=>g.Key.Symbol,f);
            decimal Money(IGrouping<(string Symbol,long At),NRow> g,string name)=>g.Single(x=>x.Model==name).Money2!.Net;
            return new{group.Key.Phase,group.Key.H,Common=all.Length,MoneySupport=known.Length,
                // Ungated full factorial on identical available opportunities.
                PureEconomicFilterEffectSameDirectionGeometryAndExit=Avg(g=>{
                    var r=g.Single(x=>x.Model=="MATCHED_PRICE_CONTEXT");
                    bool netFilter=r.BracketRisk.HasValue&&r.Forecast.Lower>0m;
                    return ((netFilter?1m:0m)-(r.Selected?1m:0m))*r.Money2!.Net;
                }),
                InformationOnlyFilterEffectSameGeometryAndUncertainty=Avg(g=>{
                    var r=g.Single(x=>x.Model=="MATCHED_PRICE_CONTEXT");
                    bool context=r.BracketRisk.HasValue&&r.Forecast.Net>r.Forecast.Uncertainty;
                    bool prior=r.BracketRisk.HasValue&&r.PriorNetSameTarget>r.Forecast.Uncertainty;
                    return ((context?1m:0m)-(prior?1m:0m))*r.Money2!.Net;
                }),
                FixedDirectionGeometryExitEffect=Avg(g=>Money(g,"NET_FIXED_PRICE_DIRECTION")-Money(g,"MATCHED_PRICE_CONTEXT")),
                DirectionEffect=Avg(g=>Money(g,"NET_DIRECTION_ONLY")-Money(g,"MATCHED_PRICE_CONTEXT")),
                GeometryEffect=Avg(g=>Money(g,"NET_GEOMETRY_ONLY")-Money(g,"MATCHED_PRICE_CONTEXT")),
                Interaction=Avg(g=>Money(g,"NET_CONTEXT")-Money(g,"NET_DIRECTION_ONLY")-Money(g,"NET_GEOMETRY_ONLY")+Money(g,"MATCHED_PRICE_CONTEXT")),
                TotalEffect=Avg(g=>Money(g,"NET_CONTEXT")-Money(g,"MATCHED_PRICE_CONTEXT")),
                DirectionChanges=all.Count(g=>g.Single(x=>x.Model=="NET_CONTEXT").Forecast.Geometry.Side!=g.Single(x=>x.Model=="MATCHED_PRICE_CONTEXT").Forecast.Geometry.Side),
                FixedDirectionExitStepChanges=known.Count(g=>g.Single(x=>x.Model=="NET_FIXED_PRICE_DIRECTION").Actual!.Step!=g.Single(x=>x.Model=="MATCHED_PRICE_CONTEXT").Actual!.Step),
                FilteringReportedSeparately=true,ObservationalConditionalComparisonNotRandomizedCausality=true};
        }).ToArray();
        var reports=rows.GroupBy(x=>(x.Phase,x.H,x.Model)).Select(g=>new{g.Key.Phase,g.Key.H,g.Key.Model,Metrics=NMetrics(g.ToArray())}).ToArray();
        var outdir=Path.GetDirectoryName(Path.GetFullPath(output))!;Directory.CreateDirectory(outdir);
        if(attribution)return NFinishAttribution(input,evidence,rows.ToArray(),selectionAudit.ToArray(),frozenEvidenceDirectory!,planPath,sourcePath,output,watch,coverage);
        File.WriteAllBytes(Path.Combine(outdir,"decision-roster.json"),JsonSerializer.SerializeToUtf8Bytes(rows.Select(x=>new{
            x.Phase,x.H,x.Model,x.Symbol,x.At,x.Selected,x.SelectionStatus,x.Margin,x.BracketRisk,x.ReservedRisk,x.ImmediateCost,
            ExpectedNet=x.Forecast.Net,x.Forecast.Uncertainty,x.Forecast.LatestEvidenceAt,x.Forecast.MatureRows,x.Forecast.MatureDays,
            Side=x.Forecast.Geometry.Side,ExpectedBars=x.Forecast.Geometry.ExpectedBars,ActualStep=x.Actual?.Step,
            ActualNetS0=x.Money0?.Net,ActualNetS2=x.Money2?.Net}),Json));
        File.WriteAllBytes(Path.Combine(outdir,"opportunity-summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=study,SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(planPath),
            Reports=reports,PairedAttribution=pairs,Coverage=coverage,OpportunityStageCompleted=true,
            PortfolioStageCompleted=false,IndependentConfirmation=false,Orders=0,CloudActivated=false},Json));
        var selectedRows=rows.ToArray();
        var book=NRunBooks(input,evidence,selectedRows,outdir);
        object? riskBooks=null;
        if(compatibleHistory)
        {
            string riskDir=Path.Combine(outdir,"preventive-current-liquidation");Directory.CreateDirectory(riskDir);
            // Same forecasts and opportunities; each separate conditional
            // portfolio starts from one EUR300, no old policy is replayed.
            riskBooks=NRunBooks(input,evidence,selectedRows,riskDir,currentLiquidationRisk:true);
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=study,SourceSha256=FactorialFileSha(sourcePath),
            ProtocolSha256=FactorialFileSha(planPath),PriorStudyReexecuted=false,RelativeInvestigationReexecuted=false,
            Reports=reports,PairedAttribution=pairs,Coverage=coverage,CommonBooks=book,PreventiveCurrentLiquidationBooks=riskBooks,
            SourceGranularity=input.Markets.Select(m=>new{Symbol=m.Market.Name,ClosedH1=m.Market.H1.Length,
                ClosedM5=m.Market.M5.Length,ClosedM15=m.Market.M15.Length,
                Additional=m.Market.AdditionalTimeframes?.Select(k=>new{Timeframe=k.Key,ClosedBars=k.Value.Bars.Length}),
                SavedQuoteRows=input.Tapes.SingleOrDefault(t=>t.Name==m.Market.Name)?.Quotes.Length??0,
                CompleteTwoSidedPathRows=input.Tapes.SingleOrDefault(t=>t.Name==m.Market.Name)?.Quotes.Count(q=>q.Path?.Complete==true)??0,
                PredictiveFrequencySeparatedFromExecutionGranularity=true,IntrabarOrderInferred=false}),
            NativeSeconds=watch.Elapsed.TotalSeconds,PeakWorkingSetBytes=Process.GetCurrentProcess().PeakWorkingSet64,SourceRange=new{input.Start,input.End,p.SelectionFrom,p.EvaluationFrom},
            ForecastCostSource="SAME_SYMBOL_MATURE_PRIOR_CONDITIONAL_MONEY_ONLY_NO_FUTURE_COST_OR_FX",
            Objective="EXPECTED_NET_MINUS_DAY_CLUSTER_STANDARD_ERROR_AND_SEPARATE_CAPITAL_TIME_PRODUCTIVITY_CONTROL",
            PriorCostModelNotHistoricalTariffCertificate=true,HistoricalWorstLossNotBound=true,ClusterUncertaintyNotCalibratedConfidenceBound=true,
            DiagnosticHorizonNotUniversalExit=true,ClosedBarPredictiveDecision=true,
            AllPeriodsAlreadyExposed=true,IndependentConfirmation=false,GlobalDrawdownCertified=false,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
