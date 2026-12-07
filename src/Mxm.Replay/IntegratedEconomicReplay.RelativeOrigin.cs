using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string RelativeOriginStudy="OWNER_ORIGIN_RELATIVE_TRANSITION_1";
    sealed record RelState(NativePartialPriceState State,string Class,decimal Rank,decimal Dispersion,decimal? RankDelta);
    sealed record RelLabel(RelState X,NativePartialPriceLabel Y);
    sealed record RelForecast(decimal Mean,decimal PUp,decimal PDown,decimal PZero,decimal Up,decimal Down,decimal TailUp,decimal TailDown,decimal PHighFirst);
    sealed record RelResult(string Phase,int H,string Model,string Symbol,long At,long AvailableAt,RelForecast F,
        decimal Endpoint,decimal Up,decimal Down,decimal? Order,decimal ScaleBps,decimal? SpreadProxy,decimal? LongQuoteBps,decimal? ShortQuoteBps);
    static decimal RelRank(decimal x,decimal[] peers)=>(peers.Count(v=>v<x)+.5m*peers.Count(v=>v==x))/peers.Length;
    static int Band(decimal x)=>x<1m/3m?-1:x>2m/3m?1:0;
    static decimal RelSquare(decimal x)=>x*x;
    static RelForecast RelEstimate(RelLabel[] train,RelState x,string mode)
    {
        var days=train.GroupBy(t=>t.Y.AvailableAt/InfoDay).ToDictionary(g=>g.Key,g=>g.Count());
        decimal Local(RelState t)
        {
            var a=t.State.Features;var b=x.State.Features;
            // Closed local direction, trend alignment and range transition.
            int mismatches=(Math.Sign(a[0]!.Value)!=Math.Sign(b[0]!.Value)?1:0)+
                (Math.Sign(a[1]!.Value)!=Math.Sign(b[1]!.Value)?1:0)+
                (Math.Sign(a[4]!.Value)!=Math.Sign(b[4]!.Value)?1:0);
            return 1m/(1m+mismatches);
        }
        decimal Weight(RelState t)
        {
            if(mode=="SYMBOL_TIME_PRIOR")return 1m;
            decimal local=Local(t);
            if(mode=="LOCAL_TRANSITION")return local;
            int mismatches=(Band(t.Rank)!=Band(x.Rank)?1:0)+
                (Math.Sign(t.RankDelta!.Value)!=Math.Sign(x.RankDelta!.Value)?1:0);
            // Relative dispersion is a distinct continuous cross-sectional feature.
            return local/(1m+mismatches+Math.Abs(t.Dispersion-x.Dispersion));
        }
        var a=train.Select(t=>(Y:t.Y,W:Weight(t.X)/days[t.Y.AvailableAt/InfoDay])).ToArray();decimal mass=a.Sum(t=>t.W);
        decimal Avg(Func<NativePartialPriceLabel,decimal> fn)=>a.Sum(t=>t.W*fn(t.Y))/mass;
        var ordered=a.Where(t=>t.Y.ObservedBarExtremaOrder.HasValue).ToArray();
        decimal order=ordered.Length==0?.5m:ordered.Sum(t=>t.W*t.Y.ObservedBarExtremaOrder!.Value)/ordered.Sum(t=>t.W);
        return new(Avg(t=>t.Endpoint!.Value),Avg(t=>t.Endpoint>0m?1m:0m),Avg(t=>t.Endpoint<0m?1m:0m),
            Avg(t=>t.Endpoint==0m?1m:0m),Avg(t=>t.Favorable!.Value),Avg(t=>t.Adverse!.Value),
            Avg(t=>t.Endpoint>1m?1m:0m),Avg(t=>t.Endpoint< -1m?1m:0m),order);
    }
    public static int RelativeOriginProof()
    {
        if(RelRank(2m,new[]{1m,2m,3m})!=.5m||Band(0m)!=-1||Band(.5m)!=0||Band(1m)!=1)
            throw new InvalidDataException("RELATIVE_ORIGIN_LITERAL");
        return 0;
    }
    static object RelMetrics(RelResult[] rows)
    {
        if(rows.Length==0)return new{N=0};
        decimal Avg(Func<RelResult,decimal> f)=>rows.GroupBy(x=>x.At/InfoDay).Average(d=>d.GroupBy(x=>x.Symbol).Average(g=>g.Average(f)));
        var quote=rows.Where(x=>x.LongQuoteBps.HasValue&&x.ShortQuoteBps.HasValue).ToArray();
        var ordered=rows.Where(x=>x.Order.HasValue).ToArray();
        decimal? QAvg(Func<RelResult,decimal> f)=>quote.Length==0?null:quote.GroupBy(x=>x.At/InfoDay).Average(d=>d.GroupBy(x=>x.Symbol).Average(g=>g.Average(f)));
        return new{N=rows.Length,Days=rows.Select(x=>x.At/InfoDay).Distinct().Count(),Symbols=rows.Select(x=>x.Symbol).Distinct().Count(),
            Mse=Avg(x=>RelSquare(x.F.Mean-x.Endpoint)),ZeroMse=Avg(x=>RelSquare(x.Endpoint)),
            BrierUp=Avg(x=>RelSquare(x.F.PUp-(x.Endpoint>0m?1m:0m))),BrierDown=Avg(x=>RelSquare(x.F.PDown-(x.Endpoint<0m?1m:0m))),
            BrierZero=Avg(x=>RelSquare(x.F.PZero-(x.Endpoint==0m?1m:0m))),
            FavorableMae=Avg(x=>Math.Abs(x.F.Up-x.Up)),AdverseMae=Avg(x=>Math.Abs(x.F.Down-x.Down)),
            TailUpBrier=Avg(x=>RelSquare(x.F.TailUp-(x.Endpoint>1m?1m:0m))),TailDownBrier=Avg(x=>RelSquare(x.F.TailDown-(x.Endpoint< -1m?1m:0m))),
            DirectionalPriceBps=Avg(x=>Math.Sign(x.F.Mean)*x.Endpoint*x.ScaleBps),
            MeanAbsForecastBps=Avg(x=>Math.Abs(x.F.Mean)*x.ScaleBps),
            SelectedAboveOneRange=rows.Count(x=>Math.Abs(x.F.Mean)>1m),
            ObservedOrderN=ordered.Length,ObservedOrderBrier=ordered.Length==0?(decimal?)null:ordered.Average(x=>RelSquare(x.F.PHighFirst-x.Order!.Value)),
            FreshQuoteMatchedN=quote.Length,FreshQuoteDirectionalBps=QAvg(x=>x.F.Mean>0m?x.LongQuoteBps!.Value:x.F.Mean<0m?x.ShortQuoteBps!.Value:0m),
            CurrentSpreadHurdleN=quote.Count(x=>Math.Abs(x.F.Mean)*x.ScaleBps>x.SpreadProxy!.Value),
            CurrentSpreadHurdleDirectionalBps=QAvg(x=>Math.Abs(x.F.Mean)*x.ScaleBps<=x.SpreadProxy!.Value?0m:x.F.Mean>0m?x.LongQuoteBps!.Value:x.ShortQuoteBps!.Value)};
    }
    public static int RunRelativeOrigin(string planPath,string sourcePath,string output)
    {
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput input;using(var f=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(f,Json)!;
        if(p.Study!=InformationStudy||p.Start!=input.Start||p.End!=input.End||p.SourceProtocolSha256!=input.ProtocolSha256||
            p.EvidenceManifestSha256!=input.EvidenceManifestSha256)throw new InvalidDataException("RELATIVE_ORIGIN_SOURCE");
        var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var classes=series.ToDictionary(x=>x.Symbol,x=>x.AssetClass);
        var panel=new NativePartialPricePanel(series);var evidence=new EerEvidence(input);
        var all=series.SelectMany(s=>s.Bars.Select(b=>panel.State(s.Symbol,b.CloseAt,b.CloseAt+EurOffset))).OfType<NativePartialPriceState>()
            .Where(s=>classes[s.Symbol] is not null).ToArray();
        var rank=new Dictionary<(string,long),RelState>();
        foreach(var g in all.GroupBy(s=>(Class:classes[s.Symbol]!,s.Origin)))
        {
            var a=g.ToArray();if(a.Length<3)continue;
            var moves=a.Select(x=>x.Features[0]!.Value).ToArray();decimal mean=moves.Average();
            decimal dispersion=moves.Average(x=>Math.Abs(x-mean));
            foreach(var x in a)rank.Add((x.Symbol,x.Origin),new(x,g.Key.Class,RelRank(x.Features[0]!.Value,moves),dispersion,null));
        }
        var states=rank.Values.Where(x=>x.State.Features[1].HasValue&&x.State.Features[4].HasValue&&rank.ContainsKey((x.State.Symbol,x.State.Origin-InfoHour)))
            .Select(x=>x with{RankDelta=x.Rank-rank[(x.State.Symbol,x.State.Origin-InfoHour)].Rank}).ToArray();
        var results=new List<RelResult>();var coverage=new Dictionary<(string Phase,int H,string Status),long>();
        void Count(string phase,int h,string status){var key=(phase,h,status);coverage[key]=coverage.GetValueOrDefault(key)+1;}
        string[] models={"SYMBOL_TIME_PRIOR","LOCAL_TRANSITION","RELATIVE_TRANSITION"};
        foreach(var g in states.GroupBy(x=>x.State.Symbol))
        foreach(int h in new[]{1,2})
        {
            var sorted=g.OrderBy(x=>x.State.Origin).ToArray();
            // Labels are stored separately and only enter fit after strictly earlier maturity.
            var history=sorted.Where(x=>x.State.Origin+h*InfoHour<input.End)
                .Select(x=>new RelLabel(x,panel.Label(x.State,h,x.State.Origin+h*InfoHour))).ToArray();
            foreach(var x in sorted)
            {
                long at=x.State.Origin+EurOffset,end=x.State.Origin+h*InfoHour;
                if(at<p.SelectionFrom||at>=p.End||end>=p.End||at<p.EvaluationFrom&&end>=p.EvaluationFrom)continue;
                string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                Count(phase,h,"REQUESTED_PRE_ADMISSION");
                var eligible=history.Where(t=>t.Y.AvailableAt<at&&t.X.State.Origin<x.State.Origin&&
                    t.Y.Endpoint.HasValue&&t.Y.Favorable.HasValue&&t.Y.Adverse.HasValue).TakeLast(168).ToArray();
                if(eligible.Length<24||eligible.Select(t=>t.Y.AvailableAt/InfoDay).Distinct().Count()<5){Count(phase,h,"PRIOR_UNSUPPORTED");continue;}
                var forecasts=models.Select(m=>(Mode:m,F:RelEstimate(eligible,x,m))).ToArray();
                Count(phase,h,"FORECAST_SUPPORTED");
                var y=panel.Label(x.State,h,end);
                if(y.Endpoint is not decimal endpoint||y.Favorable is not decimal up||y.Adverse is not decimal down){Count(phase,h,"OUTCOME_UNKNOWN");continue;}
                Count(phase,h,"COMMON_COMPLETE_PATH");
                decimal scaleBps=10000m*x.State.Scale/x.State.Anchor;
                decimal? spread=null,lq=null,sq=null;
                var entry=evidence.At(g.Key,at);var exit=evidence.At(g.Key,end+EurOffset);
                if(entry is not null&&exit is not null&&Fresh(entry,at,30000L)&&Fresh(exit,end+EurOffset,30000L)&&entry.Bid>0m&&entry.Ask>=entry.Bid&&exit.Bid>0m&&exit.Ask>=exit.Bid)
                {
                    spread=10000m*(entry.Ask-entry.Bid)/x.State.Anchor;
                    lq=10000m*(exit.Bid-entry.Ask)/x.State.Anchor;sq=10000m*(entry.Bid-exit.Ask)/x.State.Anchor;
                    Count(phase,h,"FRESH_QUOTE_PROXY");
                }
                foreach(var q in forecasts)results.Add(new(phase,h,q.Mode,g.Key,at,end,q.F,endpoint,up,down,y.ObservedBarExtremaOrder,scaleBps,spread,lq,sq));
            }
        }
        var reports=results.GroupBy(x=>(x.Phase,x.H,x.Model)).Select(g=>new{g.Key.Phase,g.Key.H,g.Key.Model,Metrics=RelMetrics(g.ToArray()),
            Daily=g.GroupBy(x=>x.At/InfoDay).Select(d=>new{Day=d.Key,Metrics=RelMetrics(d.ToArray())})}).ToArray();
        foreach(var g in results.GroupBy(x=>(x.Phase,x.H,x.Symbol,x.At)))if(g.Count()!=models.Length||g.Select(x=>x.Endpoint).Distinct().Count()!=1)throw new InvalidDataException("RELATIVE_ORIGIN_PAIRED");
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=RelativeOriginStudy,SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(planPath),
            RawClosedStates=all.Length,ClassRankStates=rank.Count,TransitionStates=states.Length,Reports=reports,
            Coverage=coverage.Select(x=>new{x.Key.Phase,x.Key.H,x.Key.Status,Count=x.Value}),AllPeriodsAlreadyExposed=true,
            BeforeAdmission=true,FundedStageIdentityAvailable=false,PriceOnly=true,QuoteProxyExcludesCommissionSlippageFunding=true,
            ParameterSelectedOnLaterEvaluation=false,IndependentConfirmation=false,PortfolioEvaluated=false,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
