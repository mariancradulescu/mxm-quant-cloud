namespace Mxm.Core;

// Hierarchical support backoff with a chronological, paired validation of
// fine versus broad context. All cells contain only matured native outcomes.
// No artificial label or borrowing between families or trade directions.
internal sealed class NativeHierarchicalOpportunityModel
{
    const long Day=86_400_000L;
    sealed record Key(string Scope,int Level,int H1,int M15,int M5,int Peer,int Session,int Cost);
    readonly record struct Block(int Count,decimal Gross,decimal Net,int Positive)
    {
        public Block Add(decimal g,decimal n)=>new(Count+1,Gross+g,Net+n,Positive+(n>0m?1:0));
    }
    sealed class Accumulator
    {
        public readonly Dictionary<(long Day,string Symbol),Block> Blocks=new();
        public int Samples;public long Latest;public decimal Min=decimal.MaxValue,Max=decimal.MinValue;
        public void Add(NativeEurCalibrationOutcome row)
        {
            decimal g=row.GrossEur/row.RiskEur,n=row.NetEur/row.RiskEur;
            var key=(row.ClosedAt/Day,row.Context!.Symbol);
            Blocks[key]=Blocks.GetValueOrDefault(key).Add(g,n);Samples++;Latest=Math.Max(Latest,row.AvailableAt);
            Min=Math.Min(Min,n);Max=Math.Max(Max,n);
        }
        public NativeEurPayoff? Finish(Key key,int minimumEpisodes,int minimumDays,decimal penalty)
        {
            if(Samples<minimumEpisodes||!key.Scope.StartsWith("S:",StringComparison.Ordinal)&&
                Blocks.Keys.Select(x=>x.Symbol).Distinct(StringComparer.Ordinal).Take(2).Count()<2)return null;
            var days=Blocks.GroupBy(x=>x.Key.Day).Select(g=>(Gross:g.Average(b=>b.Value.Gross/b.Value.Count),
                Net:g.Average(b=>b.Value.Net/b.Value.Count),Positive:g.Average(b=>(decimal)b.Value.Positive/b.Value.Count))).ToArray();
            if(days.Length<minimumDays)return null;
            decimal Lower(decimal[] values)
            {
                decimal mean=values.Average();
                return mean-penalty*(decimal)Math.Sqrt(values.Sum(v=>Math.Pow((double)(v-mean),2))/(values.Length*(values.Length-1d)));
            }
            decimal Tail(decimal[] values)=>values.OrderBy(x=>x).Take(Math.Max(1,(values.Length+9)/10)).Average();
            var gross=days.Select(x=>x.Gross).ToArray();var net=days.Select(x=>x.Net).ToArray();
            return new(Samples,days.Length,gross.Average(),Lower(gross),net.Average(),Lower(net),days.Average(x=>x.Positive),Min,Max)
            {Cohort=$"HIERARCHICAL_L{key.Level}/{(key.Scope.StartsWith("S:",StringComparison.Ordinal)?"LOCAL":key.Scope.StartsWith("C:",StringComparison.Ordinal)?"CLASS":"FAMILY")}",
                LatestEligibleObservationAt=Latest,ExpectedShortfallEur=Tail(net),GrossExpectedShortfallEur=Tail(gross)};
        }
    }
    sealed record Group(Dictionary<Key,NativeEurPayoff> Cells,bool BroadFirst,int ValidationDays,decimal? FineLoss,decimal? BroadLoss);
    readonly Dictionary<(string Family,int Side),Group> groups;
    readonly long through;
    NativeHierarchicalOpportunityModel(long through,Dictionary<(string,int),Group> groups)
    {this.through=through;this.groups=groups;}
    static IEnumerable<Key> Keys(NativeEurDecisionContext c,int side)
    {
        if(c.CostRiskFraction<0m)yield break;
        int Dir(NativeBarTimeframe tf)=>c.ClosedStates.SingleOrDefault(x=>x.Timeframe==tf) is { } s?s.Direction*side:2;
        int h=Dir(NativeBarTimeframe.H1),m=Dir(NativeBarTimeframe.M15),f=Dir(NativeBarTimeframe.M5);
        int peer=c.MarketState is {Length:16} state&&state[15] is decimal p?Math.Sign(p):2;
        int cost=NativeCenteredLifecycle.CostBand(c.CostRiskFraction),session=c.UtcMinute/360;
        string local="S:"+c.Symbol;string? asset=string.IsNullOrWhiteSpace(c.AssetClass)?null:"C:"+c.AssetClass;
        if(h!=2&&m!=2&&f!=2)
        {
            if(peer!=2)yield return new(local,0,h,m,f,peer,session,cost);
            yield return new(local,1,h,m,f,2,-1,cost);
            if(asset is not null&&peer!=2)yield return new(asset,2,h,m,f,peer,-1,cost);
        }
        if(h!=2&&m!=2)
        {
            yield return new(local,3,h,m,2,2,-1,cost);
            if(asset is not null)yield return new(asset,4,h,m,2,2,-1,cost);
        }
        if(h!=2)
        {
            yield return new(local,5,h,2,2,2,-1,cost);
            if(asset is not null)yield return new(asset,6,h,2,2,2,-1,cost);
        }
        yield return new(local,7,2,2,2,2,-1,cost);
        if(asset is not null)yield return new(asset,8,2,2,2,2,-1,cost);
        yield return new("FAMILY",9,2,2,2,2,-1,cost);
    }
    static Dictionary<Key,NativeEurPayoff> Build(IEnumerable<NativeEurCalibrationOutcome> rows,int minEpisodes,int minDays,decimal penalty)
    {
        var cells=new Dictionary<Key,Accumulator>();
        foreach(var row in rows)
            foreach(var key in Keys(row.Context!,row.Side))
            {
                if(!cells.TryGetValue(key,out var a))cells.Add(key,a=new());
                a.Add(row);
            }
        var result=new Dictionary<Key,NativeEurPayoff>();
        foreach(var (key,cell) in cells)
            if(cell.Finish(key,minEpisodes,minDays,penalty) is { } payoff)result.Add(key,payoff);
        return result;
    }
    static NativeEurPayoff? Predict(Dictionary<Key,NativeEurPayoff> cells,NativeEurDecisionContext ctx,int side,bool broad)
    {
        var keys=Keys(ctx,side);
        if(broad)keys=keys.OrderBy(k=>k.Level<5?1:0).ThenBy(k=>k.Level);
        foreach(var key in keys)if(cells.TryGetValue(key,out var payoff))return payoff;
        return null;
    }
    internal static NativeHierarchicalOpportunityModel Fit(NativeEurCalibration calibration,int minEpisodes,int minDays,decimal penalty)
    {
        var eligible=calibration.Outcomes.Where(o=>o.Context is not null&&o.DecisionAt is long d&&d<o.ClosedAt&&
            o.ClosedAt<=o.AvailableAt&&o.AvailableAt<=calibration.ObservationThrough&&o.RiskEur>0m&&o.Side is -1 or 1)
            .GroupBy(o=>(o.Family,o.Side,o.Context!.Symbol,o.DecisionAt)).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
        var fitted=new Dictionary<(string,int),Group>();
        foreach(var family in eligible.GroupBy(o=>(o.Family,o.Side)))
        {
            var days=family.Select(o=>o.DecisionAt!.Value/Day).Distinct().OrderBy(x=>x).ToArray();
            bool broad=false;int validationDays=0;decimal? fineLoss=null,broadLoss=null;
            if(days.Length>=2*minDays)
            {
                long split=days[Math.Max(minDays,days.Length*2/3)]*Day;
                var train=Build(family.Where(o=>o.AvailableAt<split),minEpisodes,minDays,penalty);
                var comparison=family.Where(o=>o.DecisionAt>=split).Select(o=>
                {
                    var fine=Predict(train,o.Context!,o.Side,false);var coarse=Predict(train,o.Context!,o.Side,true);
                    decimal observed=o.NetEur/o.RiskEur;
                    return (Day:o.DecisionAt!.Value/Day,Symbol:o.Context!.Symbol,
                        Fine:fine is null?(decimal?)null:Math.Abs(fine.NetMeanEur-observed),
                        Broad:coarse is null?(decimal?)null:Math.Abs(coarse.NetMeanEur-observed));
                }).Where(x=>x.Fine.HasValue&&x.Broad.HasValue).GroupBy(x=>x.Day).Select(g=>
                {
                    var symbols=g.GroupBy(x=>x.Symbol).Select(s=>(Fine:s.Average(x=>x.Fine!.Value),Broad:s.Average(x=>x.Broad!.Value))).ToArray();
                    return (Fine:symbols.Average(x=>x.Fine),Broad:symbols.Average(x=>x.Broad));
                }).ToArray();
                validationDays=comparison.Length;
                if(validationDays>=minDays)
                {fineLoss=comparison.Average(x=>x.Fine);broadLoss=comparison.Average(x=>x.Broad);broad=broadLoss<fineLoss;}
            }
            fitted.Add(family.Key,new(Build(family,minEpisodes,minDays,penalty),broad,validationDays,fineLoss,broadLoss));
        }
        return new(calibration.ObservationThrough,fitted);
    }
    internal NativeEurPayoff? Estimate(string family,int side,NativeEurDecisionContext ctx,long at)
    {
        if(at<=through||!groups.TryGetValue((family,side),out var group))return null;
        var estimate=Predict(group.Cells,ctx,side,group.BroadFirst);
        return estimate is null?null:estimate with {Cohort=estimate.Cohort+(group.BroadFirst?"/BROAD_VALIDATED":"/FINE_OR_SUPPORT_BACKOFF")};
    }
    internal object Receipt()=>groups.Select(x=>new {x.Key.Family,x.Key.Side,SupportedCells=x.Value.Cells.Count,
        x.Value.BroadFirst,x.Value.ValidationDays,x.Value.FineLoss,x.Value.BroadLoss}).ToArray();
}
