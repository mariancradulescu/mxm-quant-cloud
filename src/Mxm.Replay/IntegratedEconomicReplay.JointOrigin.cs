using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string JointOriginStudy="OWNER_JOINT_ORIGIN_GEOMETRY_1";
    // A row preserves the entire observed path of one instrument and origin.
    // No independent marginal sampling; no intrabar touch or fill inferred.
    sealed record JBar(decimal Close,decimal High,decimal Low);
    sealed record JPath(NativePartialPriceState State,long AvailableAt,JBar[] Bars,decimal Up,decimal Down);
    sealed record JWeighted(JPath Path,decimal Weight);
    sealed record JGeometry(int Side,decimal Target,decimal Risk,decimal PredictedMean,decimal PPositive,decimal PNegative,decimal PZero,
        decimal PositiveContribution,decimal NegativeContribution,decimal? ConditionalPositive,decimal? ConditionalAdverse,
        decimal TailProbability,decimal AdverseTailProbability,decimal TargetFirstLower,decimal TargetFirstUpper,
        decimal StopFirstLower,decimal StopFirstUpper,decimal ExpectedBars,decimal MeanFavorable,decimal MeanAdverse);
    sealed record JOutcome(int Step,decimal Value,decimal TargetLower,decimal TargetUpper,decimal StopLower,decimal StopUpper);
    sealed record JMoney(decimal Gross,decimal BidAsk,decimal Spread,decimal Slippage,decimal Conversion,decimal Commission,decimal Funding,decimal Net);
    sealed record JQuoteSet(SourceQuote Entry,SourceQuote[] Exits);
    sealed record JMoneySet(Dictionary<(int Side,int Step,int Cost),JMoney> Values);
    sealed record JScored(string Phase,int H,string Model,string Symbol,long At,JGeometry Forecast,JOutcome Actual,
        decimal ScaleBps,decimal Up,decimal Down,decimal Endpoint,decimal? CurrentSpreadBps,int? SelectedSide,
        decimal? QuoteGrossBps,decimal? QuoteExecutableBps,decimal? BarGrossBps,JMoney? Money0,JMoney? Money2);
    sealed record JRankAudit(string Phase,int H,string Symbol,long At,int CurrentCount,int PreviousCount,int CommonCount,
        decimal OriginalDelta,decimal? CommonDelta,decimal? FixedPriorScaleDelta,decimal CurrentDispersion,decimal PreviousDispersion);
    sealed record JRelativeScored(string Phase,int H,string Model,string Symbol,long At,decimal Mean,decimal Endpoint,decimal ScaleBps,
        decimal? Spread,decimal? GrossBps,decimal? QuoteBps,JMoney? Money0,JMoney? Money2);

    static decimal? JRatio(decimal x,decimal d)=>d==0m?null:x/d;
    static decimal JSq(decimal x)=>x*x;
    static decimal JQuantile(IEnumerable<(decimal X,decimal W)> items,decimal q)
    {
        var a=items.OrderBy(x=>x.X).ToArray();decimal limit=a.Sum(x=>x.W)*q,acc=0m;
        foreach(var x in a){acc+=x.W;if(acc>=limit)return x.X;}return a[^1].X;
    }
    static JPath? JReadPath(NativePartialPricePanel panel,Dictionary<long,NativeClosedMarketBar> bars,NativePartialPriceState x,int h)
    {
        long end=x.Origin+h*InfoHour;
        var y=panel.Label(x,h,end);
        if(y.Endpoint is not decimal endpoint||y.Favorable is not decimal up||y.Adverse is not decimal down)return null;
        var path=Enumerable.Range(1,h).Select(j=>bars[x.Origin+j*InfoHour]).Select(b=>
            new JBar((b.Close-x.Anchor)/x.Scale,(b.High-x.Anchor)/x.Scale,(b.Low-x.Anchor)/x.Scale)).ToArray();
        if(path[^1].Close!=endpoint)throw new InvalidDataException("JOINT_PATH_ENDPOINT");
        return new(x,end,path,up,down);
    }
    // Diagnostic first OBSERVED close beyond either level, else horizon mark.
    // OHLC first-bar evidence gives event bounds only, not executable P/L bounds.
    static JOutcome JRealize(JPath row,int side,decimal target,decimal risk,bool endpointOnly=false)
    {
        int step=row.Bars.Length;
        if(!endpointOnly)
            for(int i=0;i<row.Bars.Length;i++)
                if(side*row.Bars[i].Close>=target||side*row.Bars[i].Close<=-risk){step=i+1;break;}
        decimal tl=0m,tu=0m,sl=0m,su=0m;
        for(int i=0;i<row.Bars.Length;i++)
        {
            var b=row.Bars[i];
            bool upper=side>0?b.High>=target:-b.Low>=target;
            bool lower=side>0?-b.Low>=risk:b.High>=risk;
            if(upper||lower){tl=upper&&!lower?1m:0m;tu=upper?1m:0m;sl=lower&&!upper?1m:0m;su=lower?1m:0m;break;}
        }
        return new(step,side*row.Bars[step-1].Close,tl,tu,sl,su);
    }
    static JWeighted[] JWeights(JPath[] train,NativePartialPriceState x,bool context)
    {
        var days=train.GroupBy(t=>t.AvailableAt/InfoDay).ToDictionary(g=>g.Key,g=>g.Count());
        return train.Select(t=>{
            decimal distance=0m;
            // Multiscale direction, efficiency, volume and range transition,
            // same local state fields already used by the native price panel.
            if(context)for(int j=0;j<5;j++)
                distance+=(decimal)Math.Abs(Math.Atan((double)t.State.Features[j]!.Value)-Math.Atan((double)x.Features[j]!.Value));
            return new JWeighted(t,1m/(1m+distance/5m)/days[t.AvailableAt/InfoDay]);
        }).ToArray();
    }
    static JGeometry JEstimate(JWeighted[] w,int side,decimal target,decimal risk,bool endpointOnly=false)
    {
        var a=w.Select(t=>(t.Weight,t.Path,Outcome:JRealize(t.Path,side,target,risk,endpointOnly))).ToArray();
        decimal mass=a.Sum(x=>x.Weight);
        decimal Avg(Func<JOutcome,decimal> f)=>a.Sum(x=>x.Weight*f(x.Outcome))/mass;
        decimal pos=Avg(x=>x.Value>0m?1m:0m),neg=Avg(x=>x.Value<0m?1m:0m),zero=Avg(x=>x.Value==0m?1m:0m);
        decimal pc=Avg(x=>Math.Max(0m,x.Value)),nc=Avg(x=>Math.Max(0m,-x.Value));
        decimal mean=Avg(x=>x.Value);
        if(Math.Abs(pos+neg+zero-1m)>1e-22m||Math.Abs(mean-pc+nc)>1e-20m)throw new InvalidDataException("JOINT_DISTRIBUTION_IDENTITY");
        return new(side,target,risk,mean,pos,neg,zero,pc,nc,JRatio(pc,pos),JRatio(nc,neg),
            Avg(x=>x.Value>1m?1m:0m),Avg(x=>x.Value< -1m?1m:0m),Avg(x=>x.TargetLower),Avg(x=>x.TargetUpper),
            Avg(x=>x.StopLower),Avg(x=>x.StopUpper),Avg(x=>x.Step),
            a.Sum(x=>x.Weight*(side>0?x.Path.Up:x.Path.Down))/mass,a.Sum(x=>x.Weight*(side>0?x.Path.Down:x.Path.Up))/mass);
    }
    static JGeometry JChoose(JWeighted[] w,bool endpoint)
    {
        var candidates=new List<JGeometry>();
        foreach(int side in new[]{1,-1})
        {
            decimal[] qs=endpoint?new[]{.5m}:new[]{.25m,.5m,.75m};
            var ts=qs.Select(q=>JQuantile(w.Select(x=>(side>0?x.Path.Up:x.Path.Down,x.Weight)),q)).Where(x=>x>0m).Distinct().ToArray();
            var rs=qs.Select(q=>JQuantile(w.Select(x=>(side>0?x.Path.Down:x.Path.Up,x.Weight)),q)).Where(x=>x>0m).Distinct().ToArray();
            // No fabricated positive excursion for a constant market. The
            // endpoint reference is still definable; geometry is unsupported.
            if(ts.Length==0||rs.Length==0)continue;
            foreach(decimal t in ts)foreach(decimal risk in rs)candidates.Add(JEstimate(w,side,t,risk,endpoint));
        }
        if(candidates.Count==0)throw new InvalidDataException("JOINT_NO_POSITIVE_GEOMETRY_SUPPORT");
        // Pre-registered finite analytical grid over earlier empirical quantiles.
        // Ties resolved deterministically, no later score selects a candidate.
        return candidates.OrderByDescending(c=>c.PredictedMean).ThenBy(c=>c.Risk).ThenBy(c=>c.Target).ThenByDescending(c=>c.Side).First();
    }
    static bool JFresh(SourceQuote? q,long at)=>q is not null&&Fresh(q,at,30_000L)&&q.Bid>0m&&q.Ask>=q.Bid;
    static JQuoteSet? JQuotes(EerEvidence evidence,string symbol,long at,int h)
    {
        var entry=evidence.At(symbol,at);if(!JFresh(entry,at))return null;
        var exits=new List<SourceQuote>();
        for(int j=1;j<=h;j++){long t=at+j*InfoHour;var q=evidence.At(symbol,t);if(!JFresh(q,t))return null;exits.Add(q!);}
        return new(entry!,exits.ToArray());
    }
    static JMoneySet? JMoneyBoth(EerEvidence evidence,EerMarket market,JQuoteSet q,long at,int h,out string reason)
    {
        reason="DATED_TERMS_MISSING_OR_FUTURE";
        if(market.Market.DatedDevelopment is not { } terms||terms.Contract.ObservedAtUtcMs>at)return null;
        reason="DIRECTION_OR_MARGIN_UNSUPPORTED";
        if(!terms.ShortAllowed||terms.TradingMode!=0||market.Market.EnabledAtCapture!=true||terms.Margin.Length==0)return null;
        var c=terms.Contract;decimal units=c.MinimumUnits;
        decimal margin=terms.Margin.Where(x=>x.Units>0m).Select(x=>Math.Max(x.BuyMargin,x.SellMargin)/x.Units).DefaultIfEmpty().Max()*units;
        if(margin<=0m)return null;
        LedgerQuote? Quote(SourceQuote raw,long time,decimal stress)
        {
            var fx=evidence.ConversionAt(c.QuoteAsset,time,false);if(fx is null)return null;
            var usd=evidence.ConversionAt("USD",time,false);
            var min=c.MinimumCommissionAsset is { } a?evidence.ConversionAt(a,time,false):null;
            var m=NativeBrokerContractCosts.QuoteBothDirections(c,new(time,raw.Bid,raw.Ask,fx.CreditToEur,fx.DebitToEur,
                usd?.DebitToEur??0m,min?.DebitToEur,margin,units,(raw.Ask-raw.Bid)*stress)).Quote;
            return m with {ExitFeePerUnit=m.ExitFeePerUnit*(1m+stress),ExitFeeFloor=m.ExitFeeFloor*(1m+stress),
                SellFeePerUnit=m.SellFeePerUnit*(1m+stress)};
        }
        var result=new Dictionary<(int,int,int),JMoney>();
        try
        {
            foreach(int cost in new[]{0,2})
            {
                decimal stress=cost/2m;reason="QUOTE_CONVERSION_OR_COMMISSION_UNSUPPORTED";
                var e=Quote(q.Entry,at,stress);if(e is null)return null;
                for(int j=1;j<=h;j++)
                {
                    long end=at+j*InfoHour;var exit=Quote(q.Exits[j-1],end,stress);if(exit is null)return null;
                    foreach(int side in new[]{1,-1})
                    {
                        reason="FUNDING_UNSUPPORTED";
                        var fund=Financing(terms,at,end,side,units,t=>evidence.Charge(market.Market.Name,c.QuoteAsset,t));
                        if(!fund.HasValue)return null;
                        decimal es=(e.Ask-e.Bid)*stress,xs=(exit.Ask-exit.Bid)*stress;
                        decimal entryPrice=NativeExecutableEconomics.EntryPrice(e,side,es);
                        decimal exitSide=side>0?exit.Bid:exit.Ask;
                        decimal exitPrice=NativeExecutableEconomics.ExitPrice(exitSide,side,xs);
                        var m=NativeExecutableEconomics.ClosedPriceMoney(e,exit,side,units,entryPrice,exitPrice,es,xs);
                        decimal fee=NativeFundedLedger.Fee(e,units,side)+NativeFundedLedger.Fee(exit,units,-side);
                        decimal signedFunding=fund.Value<0m?fund.Value*(1m+stress):fund.Value;
                        decimal net=NativeExecutableEconomics.EstimateNet(e,exit,side,units,entryPrice,exitSide,xs)+signedFunding;
                        if(Math.Abs(net-(m.Gross-m.Spread-m.Slippage-m.Conversion-fee+signedFunding))>1e-18m)
                            throw new InvalidDataException("JOINT_MONEY_BRIDGE");
                        decimal refFx=(exit.EurCredit+exit.EurDebit)/2m;
                        decimal bidask=side*units*(exitSide-(side>0?e.Ask:e.Bid))*refFx;
                        result.Add((side,j,cost),new(m.Gross,bidask,m.Spread,m.Slippage,m.Conversion,fee,signedFunding,net));
                    }
                }
            }
        }
        catch(ArgumentException){return null;}
        reason="CONDITIONAL_ALL_SIDES_ALL_CLOCKS";return new(result);
    }
    static (decimal Gross,decimal Executable) JPrice(JQuoteSet q,int side,int step,decimal anchor)
    {
        var e=q.Entry;var x=q.Exits[step-1];
        return (side*10000m*((x.Bid+x.Ask)-(e.Bid+e.Ask))/2m/anchor,
            side*10000m*((side>0?x.Bid:x.Ask)-(side>0?e.Ask:e.Bid))/anchor);
    }
    static decimal JAvg<T>(T[] a,Func<T,long> at,Func<T,string> symbol,Func<T,decimal> value)
        =>a.GroupBy(x=>at(x)/InfoDay).Average(d=>d.GroupBy(symbol).Average(s=>s.Average(value)));
    static object? JSelected<T>(T[] all,Func<T,long> at,Func<T,string> symbol,Func<T,bool> selected,Func<T,decimal> value)
    {
        if(all.Length==0)return null;
        var yes=all.Where(selected).ToArray();decimal mass=JAvg(all,at,symbol,x=>selected(x)?1m:0m);
        decimal perAvailable=JAvg(all,at,symbol,x=>selected(x)?value(x):0m);
        decimal pos=JAvg(all,at,symbol,x=>selected(x)&&value(x)>0m?1m:0m);
        decimal neg=JAvg(all,at,symbol,x=>selected(x)&&value(x)<0m?1m:0m);
        decimal gain=JAvg(all,at,symbol,x=>selected(x)?Math.Max(0m,value(x)):0m);
        decimal loss=JAvg(all,at,symbol,x=>selected(x)?Math.Max(0m,-value(x)):0m);
        return new{Available=all.Length,Selected=yes.Length,RawCoverage=(decimal)yes.Length/all.Length,WeightedCoverage=mass,
            PerAvailable=perAvailable,PerSelectedSameWeights=JRatio(perAvailable,mass),RawMeanSelected=yes.Length==0?(decimal?)null:yes.Average(value),
            PositiveFrequency=JRatio(pos,mass),NegativeFrequency=JRatio(neg,mass),NeutralFrequency=JRatio(mass-pos-neg,mass),
            PositiveContributionPerAvailable=gain,AdverseContributionPerAvailable=loss,PositiveMagnitude=JRatio(gain,pos),AdverseMagnitude=JRatio(loss,neg),
            Q10=yes.Length==0?(decimal?)null:JQuantile(yes.Select(x=>(value(x),1m)),.1m),
            Median=yes.Length==0?(decimal?)null:JQuantile(yes.Select(x=>(value(x),1m)),.5m),
            Q90=yes.Length==0?(decimal?)null:JQuantile(yes.Select(x=>(value(x),1m)),.9m)};
    }
    static object JReport(JScored[] a)
    {
        decimal Avg(Func<JScored,decimal> f)=>JAvg(a,x=>x.At,x=>x.Symbol,f);
        var q=a.Where(x=>x.SelectedSide.HasValue&&x.QuoteGrossBps.HasValue).ToArray();
        var m=q.Where(x=>x.Money0 is not null&&x.Money2 is not null).ToArray();
        bool Sel(JScored x)=>x.SelectedSide!=0;
        object? QS(Func<JScored,decimal> f)=>JSelected(q,x=>x.At,x=>x.Symbol,Sel,f);
        object? MS(Func<JScored,decimal> f)=>JSelected(m,x=>x.At,x=>x.Symbol,Sel,f);
        return new{N=a.Length,Days=a.Select(x=>x.At/InfoDay).Distinct().Count(),Symbols=a.Select(x=>x.Symbol).Distinct().Count(),
            Mse=Avg(x=>JSq(x.Forecast.PredictedMean-x.Actual.Value)),
            PositiveBrier=Avg(x=>JSq(x.Forecast.PPositive-(x.Actual.Value>0m?1m:0m))),
            AdverseBrier=Avg(x=>JSq(x.Forecast.PNegative-(x.Actual.Value<0m?1m:0m))),
            NeutralBrier=Avg(x=>JSq(x.Forecast.PZero-(x.Actual.Value==0m?1m:0m))),
            ExceptionalBrier=Avg(x=>JSq(x.Forecast.TailProbability-(x.Actual.Value>1m?1m:0m))),
            AdverseTailBrier=Avg(x=>JSq(x.Forecast.AdverseTailProbability-(x.Actual.Value< -1m?1m:0m))),
            ForecastMean=Avg(x=>x.Forecast.PredictedMean),ActualMean=Avg(x=>x.Actual.Value),
            ForecastPositiveContribution=Avg(x=>x.Forecast.PositiveContribution),ActualPositiveContribution=Avg(x=>Math.Max(0m,x.Actual.Value)),
            ForecastAdverseContribution=Avg(x=>x.Forecast.NegativeContribution),ActualAdverseContribution=Avg(x=>Math.Max(0m,-x.Actual.Value)),
            FavorableMae=Avg(x=>Math.Abs(x.Forecast.MeanFavorable-(x.Forecast.Side>0?x.Up:x.Down))),
            AdverseMae=Avg(x=>Math.Abs(x.Forecast.MeanAdverse-(x.Forecast.Side>0?x.Down:x.Up))),
            ForecastTargetFirstLower=Avg(x=>x.Forecast.TargetFirstLower),ForecastTargetFirstUpper=Avg(x=>x.Forecast.TargetFirstUpper),
            ActualTargetFirstLower=Avg(x=>x.Actual.TargetLower),ActualTargetFirstUpper=Avg(x=>x.Actual.TargetUpper),
            ForecastStopFirstLower=Avg(x=>x.Forecast.StopFirstLower),ForecastStopFirstUpper=Avg(x=>x.Forecast.StopFirstUpper),
            ActualStopFirstLower=Avg(x=>x.Actual.StopLower),ActualStopFirstUpper=Avg(x=>x.Actual.StopUpper),
            AmbiguousFirstBar=a.Count(x=>x.Actual.TargetUpper>x.Actual.TargetLower),
            ExpectedObservationBars=Avg(x=>x.Forecast.ExpectedBars),ActualObservationBars=Avg(x=>x.Actual.Step),
            TargetMean=Avg(x=>x.Forecast.Target),RiskMean=Avg(x=>x.Forecast.Risk),PriceOnlyMeanBps=Avg(x=>x.Actual.Value*x.ScaleBps),
            CurrentQuoteSupport=a.Count(x=>x.SelectedSide.HasValue),CurrentSelected=a.Count(x=>x.SelectedSide.HasValue&&x.SelectedSide!=0),
            CurrentSelectedWithoutFutureQuote=a.Count(x=>x.SelectedSide.HasValue&&x.SelectedSide!=0&&!x.QuoteGrossBps.HasValue),
            QuoteSupport=q.Length,UnknownQuote=a.Length-q.Length,ConditionalMoneySupport=m.Length,
            BarMatched=QS(x=>x.BarGrossBps!.Value),MidMatched=QS(x=>x.QuoteGrossBps!.Value),
            BidAskMatched=QS(x=>x.QuoteExecutableBps!.Value),SpreadMatched=QS(x=>x.QuoteGrossBps!.Value-x.QuoteExecutableBps!.Value),
            S0Gross=MS(x=>x.Money0!.Gross),S0BidAsk=MS(x=>x.Money0!.BidAsk),S0Spread=MS(x=>x.Money0!.Spread),
            S0Conversion=MS(x=>x.Money0!.Conversion),S0Commission=MS(x=>x.Money0!.Commission),S0Funding=MS(x=>x.Money0!.Funding),S0Net=MS(x=>x.Money0!.Net),
            S2Gross=MS(x=>x.Money2!.Gross),S2BidAsk=MS(x=>x.Money2!.BidAsk),S2Spread=MS(x=>x.Money2!.Spread),
            S2Slippage=MS(x=>x.Money2!.Slippage),S2Conversion=MS(x=>x.Money2!.Conversion),S2Commission=MS(x=>x.Money2!.Commission),
            S2Funding=MS(x=>x.Money2!.Funding),S2Net=MS(x=>x.Money2!.Net)};
    }
    static object JRelReport(JRelativeScored[] a)
    {
        decimal Avg(Func<JRelativeScored,decimal> f)=>JAvg(a,x=>x.At,x=>x.Symbol,f);
        var q=a.Where(x=>x.Spread.HasValue&&x.GrossBps.HasValue&&x.QuoteBps.HasValue).ToArray();
        var m=q.Where(x=>x.Money0 is not null&&x.Money2 is not null).ToArray();
        bool Sel(JRelativeScored x)=>Math.Abs(x.Mean)*x.ScaleBps>x.Spread!.Value;
        object? Q(Func<JRelativeScored,decimal> f,bool filter)=>JSelected(q,x=>x.At,x=>x.Symbol,x=>filter?Sel(x):x.Mean!=0m,f);
        object? M(Func<JRelativeScored,decimal> f)=>JSelected(m,x=>x.At,x=>x.Symbol,Sel,f);
        return new{N=a.Length,Mse=Avg(x=>JSq(x.Mean-x.Endpoint)),ZeroMse=Avg(x=>JSq(x.Endpoint)),
            QuoteSupport=q.Length,MoneySupport=m.Length,FullBar=Q(x=>Math.Sign(x.Mean)*x.Endpoint*x.ScaleBps,false),
            FullMid=Q(x=>x.GrossBps!.Value,false),FullBidAsk=Q(x=>x.QuoteBps!.Value,false),
            FilteredBar=Q(x=>Math.Sign(x.Mean)*x.Endpoint*x.ScaleBps,true),FilteredMid=Q(x=>x.GrossBps!.Value,true),
            FilteredBidAsk=Q(x=>x.QuoteBps!.Value,true),FilteredSpread=Q(x=>x.GrossBps!.Value-x.QuoteBps!.Value,true),
            S0Gross=M(x=>x.Money0!.Gross),S0BidAsk=M(x=>x.Money0!.BidAsk),S0Spread=M(x=>x.Money0!.Spread),
            S0Conversion=M(x=>x.Money0!.Conversion),S0Commission=M(x=>x.Money0!.Commission),S0Funding=M(x=>x.Money0!.Funding),S0Net=M(x=>x.Money0!.Net),
            S2Gross=M(x=>x.Money2!.Gross),S2BidAsk=M(x=>x.Money2!.BidAsk),S2Spread=M(x=>x.Money2!.Spread),S2Slippage=M(x=>x.Money2!.Slippage),
            S2Conversion=M(x=>x.Money2!.Conversion),S2Commission=M(x=>x.Money2!.Commission),S2Funding=M(x=>x.Money2!.Funding),S2Net=M(x=>x.Money2!.Net)};
    }
    public static int JointOriginProof()
    {
        var x=new NativePartialPriceState("X",100,1m,1m,new decimal?[9]);
        var p=new JPath(x,200,new[]{new JBar(.1m,2m,-2m),new JBar(1m,1.5m,-.5m)},2m,2m);
        var a=JRealize(p,1,1m,1m);
        if(a.Step!=2||a.Value!=1m||a.TargetLower!=0m||a.TargetUpper!=1m||a.StopLower!=0m||a.StopUpper!=1m)
            throw new InvalidDataException("JOINT_AMBIGUOUS_BAR_LITERAL");
        var separate=p with{Bars=new[]{new JBar(.1m,2m,-.2m),new JBar(-1m,.5m,-2m)}};
        var b=JRealize(separate,1,1m,1m);
        if(b.TargetLower!=1m||b.TargetUpper!=1m||b.StopUpper!=0m||b.Value!=-1m)
            throw new InvalidDataException("JOINT_TRIGGER_NOT_EXECUTION_LITERAL");
        var f=JEstimate(new[]{new JWeighted(p,1m),new JWeighted(separate,1m)},1,1m,1m);
        if(f.PPositive!=.5m||f.PNegative!=.5m||f.PredictedMean!=0m||f.PositiveContribution!=.5m||f.NegativeContribution!=.5m)
            throw new InvalidDataException("JOINT_DISTRIBUTION_LITERAL");
        return 0;
    }
    public static int RunJointOrigin(string planPath,string sourcePath,string output)
    {
        var watch=Stopwatch.StartNew();
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput input;using(var f=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(f,Json)!;
        if(p.Study!=InformationStudy||p.Start!=input.Start||p.End!=input.End||p.SourceProtocolSha256!=input.ProtocolSha256||
            p.EvidenceManifestSha256!=input.EvidenceManifestSha256||!(p.Start<p.SelectionFrom&&p.SelectionFrom<p.EvaluationFrom&&p.EvaluationFrom<p.End))
            throw new InvalidDataException("JOINT_ORIGIN_SOURCE");
        var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var markets=input.Markets.ToDictionary(x=>x.Market.Name);var panel=new NativePartialPricePanel(series);var evidence=new EerEvidence(input);
        var classes=series.ToDictionary(x=>x.Symbol,x=>x.AssetClass);
        var all=series.SelectMany(s=>s.Bars.Select(b=>panel.State(s.Symbol,b.CloseAt,b.CloseAt+EurOffset))).OfType<NativePartialPriceState>().ToArray();
        var classGroups=all.Where(x=>classes[x.Symbol] is not null).GroupBy(x=>(Class:classes[x.Symbol]!,x.Origin))
            .Where(g=>g.Count()>=3).ToDictionary(g=>g.Key,g=>g.ToDictionary(x=>x.Symbol));
        var ranks=new Dictionary<(string,long),RelState>();
        foreach(var g in classGroups)
        {
            var moves=g.Value.Values.Select(x=>x.Features[0]!.Value).ToArray();decimal mean=moves.Average(),disp=moves.Average(x=>Math.Abs(x-mean));
            foreach(var x in g.Value.Values)ranks.Add((x.Symbol,x.Origin),new(x,g.Key.Class,RelRank(x.Features[0]!.Value,moves),disp,null));
        }
        var origStates=ranks.Values.Where(x=>x.State.Features[1].HasValue&&x.State.Features[4].HasValue&&ranks.ContainsKey((x.State.Symbol,x.State.Origin-InfoHour)))
            .Select(x=>x with{RankDelta=x.Rank-ranks[(x.State.Symbol,x.State.Origin-InfoHour)].Rank}).ToArray();
        var common=new Dictionary<(string,long),RelState>();var rankAudit=new List<JRankAudit>();
        string Phase(long at)=>at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
        bool InPhase(long at,long end)=>at>=p.SelectionFrom&&at<p.End&&end<p.End&&!(at<p.EvaluationFrom&&end>=p.EvaluationFrom);
        foreach(var x in origStates)
        {
            long o=x.State.Origin;var now=classGroups[(x.Class,o)];var prev=classGroups[(x.Class,o-InfoHour)];
            var names=now.Keys.Intersect(prev.Keys).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
            decimal? delta=null,fixedScale=null;
            if(names.Length>=3)
            {
                decimal[] a=names.Select(n=>now[n].Features[0]!.Value).ToArray(),b=names.Select(n=>prev[n].Features[0]!.Value).ToArray();
                decimal[] c=names.Select(n=>now[n].Features[0]!.Value*now[n].Scale/prev[n].Scale).ToArray();
                decimal current=RelRank(x.State.Features[0]!.Value,a),prior=RelRank(prev[x.State.Symbol].Features[0]!.Value,b);
                delta=current-prior;fixedScale=RelRank(x.State.Features[0]!.Value*x.State.Scale/prev[x.State.Symbol].Scale,c)-prior;
                decimal mean=a.Average(),disp=a.Average(v=>Math.Abs(v-mean));
                common.Add((x.State.Symbol,o),x with{Rank=current,RankDelta=delta,Dispersion=disp});
            }
            foreach(int h in new[]{1,2})if(InPhase(o+EurOffset,o+h*InfoHour))
                rankAudit.Add(new(Phase(o+EurOffset),h,x.State.Symbol,o+EurOffset,now.Count,prev.Count,names.Length,x.RankDelta!.Value,delta,fixedScale,x.Dispersion,ranks[(x.State.Symbol,o-InfoHour)].Dispersion));
        }
        var results=new List<JScored>();var rel=new List<JRelativeScored>();
        var coverage=new Dictionary<(string Phase,int H,string Status),long>();
        void Count(string phase,int h,string status){var key=(phase,h,status);coverage[key]=coverage.GetValueOrDefault(key)+1;}
        foreach(var local in series)
        {
            var bars=local.Bars.ToDictionary(x=>x.CloseAt);
            var states=all.Where(x=>x.Symbol==local.Symbol&&x.Features.Take(5).All(f=>f.HasValue)).OrderBy(x=>x.Origin).ToArray();
            var relative=origStates.Where(x=>x.State.Symbol==local.Symbol).OrderBy(x=>x.State.Origin).ToArray();
            foreach(int h in new[]{1,2})
            {
                var history=states.Where(x=>x.Origin+h*InfoHour<input.End).Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
                foreach(var x in states)
                {
                    long at=x.Origin+EurOffset,end=x.Origin+h*InfoHour;if(!InPhase(at,end))continue;string phase=Phase(at);
                    Count(phase,h,"JOINT_REQUESTED_PRE_ADMISSION");
                    var train=history.Where(t=>t.AvailableAt<at&&t.State.Origin<x.Origin).TakeLast(168).ToArray();
                    if(train.Length<24||train.Select(t=>t.AvailableAt/InfoDay).Distinct().Count()<5){Count(phase,h,"JOINT_PRIOR_UNSUPPORTED");continue;}
                    var prior=JWeights(train,x,false);var ctx=JWeights(train,x,true);
                    // Explicit support gate for all three models.
                    if(prior.All(t=>t.Path.Up==0m)||prior.All(t=>t.Path.Down==0m)||
                       JQuantile(prior.Select(t=>(t.Path.Up,t.Weight)),.75m)<=0m||JQuantile(prior.Select(t=>(t.Path.Down,t.Weight)),.75m)<=0m||
                       JQuantile(ctx.Select(t=>(t.Path.Up,t.Weight)),.75m)<=0m||JQuantile(ctx.Select(t=>(t.Path.Down,t.Weight)),.75m)<=0m||
                       JQuantile(prior.Select(t=>(t.Path.Up,t.Weight)),.5m)<=0m||JQuantile(prior.Select(t=>(t.Path.Down,t.Weight)),.5m)<=0m)
                    {Count(phase,h,"JOINT_GEOMETRY_UNSUPPORTED");continue;}
                    var priorGeometry=JChoose(prior,false);
                    var forecasts=new[]{("ENDPOINT_PRIOR",JChoose(prior,true)),("JOINT_PRIOR",priorGeometry),
                        ("JOINT_CONTEXT_FIXED_PRIOR_GEOMETRY",JEstimate(ctx,priorGeometry.Side,priorGeometry.Target,priorGeometry.Risk)),("JOINT_CONTEXT",JChoose(ctx,false))};
                    var y=JReadPath(panel,bars,x,h);
                    if(y is null){Count(phase,h,"JOINT_PATH_UNKNOWN");continue;}
                    Count(phase,h,"JOINT_PATH_COMMON");decimal scale=10000m*x.Scale/x.Anchor;
                    var current=evidence.At(x.Symbol,at);decimal? spread=JFresh(current,at)?10000m*(current!.Ask-current.Bid)/x.Anchor:null;
                    var q=JQuotes(evidence,x.Symbol,at,h);JMoneySet? money=null;
                    if(q is not null){Count(phase,h,"JOINT_ALL_CLOCK_QUOTES");
                        money=JMoneyBoth(evidence,markets[x.Symbol],q,at,h,out string why);Count(phase,h,"JOINT_MONEY_"+why);}
                    foreach(var (mode,f) in forecasts)
                    {
                        var actual=JRealize(y,f.Side,f.Target,f.Risk,mode=="ENDPOINT_PRIOR");
                        int? selected=spread.HasValue?(f.PredictedMean*scale>spread.Value?f.Side:0):null;
                        decimal? g=null,ex=null,bar=null;JMoney? m0=null,m2=null;
                        if(q is not null){var px=JPrice(q,f.Side,actual.Step,x.Anchor);g=px.Gross;ex=px.Executable;bar=actual.Value*scale;}
                        if(money is not null){m0=money.Values[(f.Side,actual.Step,0)];m2=money.Values[(f.Side,actual.Step,2)];}
                        results.Add(new(phase,h,mode,x.Symbol,at,f,actual,scale,y.Up,y.Down,y.Bars[^1].Close,spread,selected,g,ex,bar,m0,m2));
                    }
                }
                // Distinct composition/economic-denominator audit of previous
                // relative family. No funded policy or original study rerun.
                var rh=relative.Where(x=>x.State.Origin+h*InfoHour<input.End)
                    .Select(x=>new RelLabel(x,panel.Label(x.State,h,x.State.Origin+h*InfoHour))).ToArray();
                foreach(var x in relative)
                {
                    long at=x.State.Origin+EurOffset,end=x.State.Origin+h*InfoHour;if(!InPhase(at,end))continue;string phase=Phase(at);
                    var train=rh.Where(t=>t.Y.AvailableAt<at&&t.X.State.Origin<x.State.Origin&&t.Y.Endpoint.HasValue&&t.Y.Favorable.HasValue&&t.Y.Adverse.HasValue).TakeLast(168).ToArray();
                    if(train.Length<24||train.Select(t=>t.Y.AvailableAt/InfoDay).Distinct().Count()<5)continue;
                    var old=new[]{("SYMBOL_TIME_PRIOR",RelEstimate(train,x,"SYMBOL_TIME_PRIOR")),("LOCAL_TRANSITION",RelEstimate(train,x,"LOCAL_TRANSITION")),("RELATIVE_TRANSITION",RelEstimate(train,x,"RELATIVE_TRANSITION"))};
                    var y=panel.Label(x.State,h,end);if(y.Endpoint is not decimal endpoint||!y.Favorable.HasValue||!y.Adverse.HasValue)continue;
                    decimal scale=10000m*x.State.Scale/x.State.Anchor;
                    // Original quote support is endpoint-only; do not silently
                    // require the intermediate H1 mark in the H2 audit.
                    var e=evidence.At(local.Symbol,at);var z=evidence.At(local.Symbol,end+EurOffset);
                    JQuoteSet? q=JFresh(e,at)&&JFresh(z,end+EurOffset)?new(e!,new[]{z!}):null;
                    decimal? spread=q is null?null:10000m*(q.Entry.Ask-q.Entry.Bid)/x.State.Anchor;
                    // Conditional money uses common all-clock support and
                    // remains a distinct population from the endpoint quote audit.
                    var allq=JQuotes(evidence,local.Symbol,at,h);
                    JMoneySet? money=allq is null?null:JMoneyBoth(evidence,markets[local.Symbol],allq,at,h,out _);
                    void Add(string mode,RelForecast f)
                    {
                        int side=Math.Sign(f.Mean);decimal? g=null,ex=null;JMoney? m0=null,m2=null;
                        if(q is not null){if(side==0){g=0m;ex=0m;}else{var px=JPrice(q,side,1,x.State.Anchor);g=px.Gross;ex=px.Executable;}}
                        if(money is not null){m0=side==0?new JMoney(0,0,0,0,0,0,0,0):money.Values[(side,h,0)];m2=side==0?new JMoney(0,0,0,0,0,0,0,0):money.Values[(side,h,2)];}
                        rel.Add(new(phase,h,mode,local.Symbol,at,f.Mean,endpoint,scale,spread,g,ex,m0,m2));
                    }
                    foreach(var (mode,f) in old)Add(mode,f);
                    if(!common.TryGetValue((x.State.Symbol,x.State.Origin),out var cx))continue;
                    var ct=train.Where(t=>common.ContainsKey((t.X.State.Symbol,t.X.State.Origin))).ToArray();
                    if(ct.Length<24||ct.Select(t=>t.Y.AvailableAt/InfoDay).Distinct().Count()<5)continue;
                    var changed=ct.Select(t=>t with{X=common[(t.X.State.Symbol,t.X.State.Origin)]}).ToArray();
                    Add("MATCHED_ORIGINAL_RANK",RelEstimate(ct,x,"RELATIVE_TRANSITION"));
                    Add("MATCHED_COMMON_RANK",RelEstimate(changed,cx,"RELATIVE_TRANSITION"));
                    Add("MATCHED_LOCAL",RelEstimate(ct,x,"LOCAL_TRANSITION"));
                }
            }
            Console.WriteLine("JOINT_ORIGIN_SYMBOL_COMPLETE "+local.Symbol);
        }
        foreach(var g in results.GroupBy(x=>(x.Phase,x.H,x.Symbol,x.At)))
            if(g.Count()!=4||g.Select(x=>x.SelectedSide.HasValue).Distinct().Count()!=1||g.Select(x=>x.QuoteGrossBps.HasValue).Distinct().Count()!=1||g.Select(x=>x.Money0 is not null).Distinct().Count()!=1||g.Single(x=>x.Model=="JOINT_PRIOR").Actual!=g.Single(x=>x.Model=="JOINT_CONTEXT_FIXED_PRIOR_GEOMETRY").Actual)
                throw new InvalidDataException("JOINT_COMMON_SUPPORT");
        foreach(var g in rel.GroupBy(x=>(x.Phase,x.H,x.Symbol,x.At)))if(g.Count() is not (3 or 6))throw new InvalidDataException("JOINT_RELATIVE_COMMON_SUPPORT");
        var reports=results.GroupBy(x=>(x.Phase,x.H,x.Model)).Select(g=>new{g.Key.Phase,g.Key.H,g.Key.Model,Metrics=JReport(g.ToArray()),
            Daily=g.GroupBy(x=>x.At/InfoDay).Select(d=>new{Day=d.Key,Metrics=JReport(d.ToArray())}),
            Instruments=g.GroupBy(x=>x.Symbol).Select(s=>new{Symbol=s.Key,Metrics=JReport(s.ToArray())})}).ToArray();
        var relativeReports=rel.GroupBy(x=>(x.Phase,x.H,x.Model)).Select(g=>new{g.Key.Phase,g.Key.H,g.Key.Model,Metrics=JRelReport(g.ToArray()),
            Daily=g.GroupBy(x=>x.At/InfoDay).Select(d=>new{Day=d.Key,Metrics=JRelReport(d.ToArray())}),
            Instruments=g.GroupBy(x=>x.Symbol).Select(s=>new{Symbol=s.Key,Metrics=JRelReport(s.ToArray())})}).ToArray();
        var composition=rankAudit.GroupBy(x=>(x.Phase,x.H)).Select(g=>{
            var k=g.Where(x=>x.CommonDelta.HasValue).ToArray();
            return new{g.Key.Phase,g.Key.H,N=g.Count(),ChangedComposition=g.Count(x=>x.CommonCount!=x.CurrentCount||x.CommonCount!=x.PreviousCount),
                CommonSupported=k.Length,InsufficientCommon=g.Count()-k.Length,ChangedDelta=k.Count(x=>x.OriginalDelta!=x.CommonDelta),
                ChangedDeltaSign=k.Count(x=>Math.Sign(x.OriginalDelta)!=Math.Sign(x.CommonDelta!.Value)),
                ChangedNormalization=k.Count(x=>x.CommonDelta!=x.FixedPriorScaleDelta),MeanAbsoluteCompositionEffect=k.Length==0?(decimal?)null:k.Average(x=>Math.Abs(x.OriginalDelta-x.CommonDelta!.Value)),
                MeanAbsoluteNormalizationEffect=k.Length==0?(decimal?)null:k.Average(x=>Math.Abs(x.CommonDelta!.Value-x.FixedPriorScaleDelta!.Value)),
                MeanAbsoluteDispersionChange=g.Average(x=>Math.Abs(x.CurrentDispersion-x.PreviousDispersion))};}).ToArray();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=JointOriginStudy,SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(planPath),
            RawClosedStates=all.Length,LocalJointStates=all.Count(x=>x.Features.Take(5).All(f=>f.HasValue)),OriginalRelativeStates=origStates.Length,
            Composition=composition,Joint=reports.Select(g=>new{g.Phase,g.H,g.Model,g.Metrics}),RelativeAudit=relativeReports.Select(g=>new{g.Phase,g.H,g.Model,g.Metrics}),Coverage=coverage.Select(x=>new{x.Key.Phase,x.Key.H,x.Key.Status,Count=x.Value}),
            NativeSeconds=watch.Elapsed.TotalSeconds,DetailsFile="detail.json",FixedGeometryForecastComparison=true,SelectionUsesOnlyCurrentQuote=true,AllPeriodsAlreadyExposed=true,BeforeAdmission=true,FundedStageIdentityAvailable=false,
            GeometryGrid="PRIOR_PATH_EXCURSION_QUANTILES_25_50_75_ONLY",DiagnosticHorizonNotUniversalExit=true,
            FirstObservedCloseNotActualFill=true,FirstBarBoundsNotIntrabarOrderOrLossBounds=true,JointPathAssociationPreserved=true,
            ConditionalCostsAtMinimumUnitsNotFundability=true,CurrentSpreadGateNotFullCostGate=true,ParameterSelectedOnLaterEvaluation=false,
            PortfolioEvaluated=false,IndependentConfirmation=false,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!,"detail.json"),JsonSerializer.SerializeToUtf8Bytes(new{Joint=reports,RelativeAudit=relativeReports},Json));
        return 0;
    }
}
