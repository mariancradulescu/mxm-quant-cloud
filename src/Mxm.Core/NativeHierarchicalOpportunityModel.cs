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
        public Block Add(decimal g,decimal n,bool historicalPositive)=>new(Count+1,Gross+g,Net+n,Positive+(historicalPositive?1:0));
    }
    sealed class Accumulator
    {
        public readonly Dictionary<(long Day,string Symbol),Block> Blocks=new();
        public int Samples;public long Latest;public decimal Min=decimal.MaxValue,Max=decimal.MinValue;
        public void Add(NativeEurCalibrationOutcome row,bool transfer)
        {
            decimal g=row.GrossEur/row.RiskEur,n=row.NetEur/row.RiskEur;
            // Estimate gross less unexplained historical execution burden.
            // The currently executable floor is charged separately. Never
            // use favorable financing as evidence of negative excess cost.
            if(transfer)n=g-Math.Max(0m,g-n-row.Context!.CostRiskFraction);
            var key=(row.ClosedAt/Day,row.Context!.Symbol);
            Blocks[key]=Blocks.GetValueOrDefault(key).Add(g,n,row.NetEur>0m);Samples++;Latest=Math.Max(Latest,row.AvailableAt);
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
    sealed record ValidationRow(long At,string Symbol,decimal Observed,decimal? Fine,decimal? Broad);
    sealed record RankingReceipt(int MatchedClocks,int MatchedDays,decimal? MeanTopMinusBottomR,int PositivePredictions,decimal? PositiveObservedR,int NonpositivePredictions,decimal? NonpositiveObservedR);
    sealed record Group(Dictionary<Key,NativeEurPayoff> Cells,bool BroadFirst,int ValidationDays,decimal? FineLoss,decimal? BroadLoss,RankingReceipt? FineRanking,RankingReceipt? BroadRanking);
    readonly Dictionary<(string Family,int Side),Group> groups;
    readonly long through;
    readonly int originalLabels,uniqueLabels,redundantLabels,conflictingGroups;
    readonly bool transfer;
    NativeHierarchicalOpportunityModel(long through,Dictionary<(string,int),Group> groups,int originalLabels,int uniqueLabels,int redundantLabels,int conflictingGroups,bool transfer)
    {this.through=through;this.groups=groups;this.originalLabels=originalLabels;this.uniqueLabels=uniqueLabels;
        this.redundantLabels=redundantLabels;this.conflictingGroups=conflictingGroups;this.transfer=transfer;}
    static IEnumerable<Key> Keys(NativeEurDecisionContext c,int side,bool transfer=false)
    {
        if(c.CostRiskFraction<0m)yield break;
        int Dir(NativeBarTimeframe tf)=>c.ClosedStates.SingleOrDefault(x=>x.Timeframe==tf) is { } s?s.Direction*side:2;
        int h=Dir(NativeBarTimeframe.H1),m=Dir(NativeBarTimeframe.M15),f=Dir(NativeBarTimeframe.M5);
        int peer=c.MarketState is {Length:16} state&&state[15] is decimal p?Math.Sign(p):2;
        int cost=transfer?-1:NativeCenteredLifecycle.CostBand(c.CostRiskFraction),session=c.UtcMinute/360;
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
    static Dictionary<Key,NativeEurPayoff> Build(IEnumerable<NativeEurCalibrationOutcome> rows,int minEpisodes,int minDays,decimal penalty,bool transfer=false)
    {
        var cells=new Dictionary<Key,Accumulator>();
        foreach(var row in rows)
            foreach(var key in Keys(row.Context!,row.Side,transfer))
            {
                if(!cells.TryGetValue(key,out var a))cells.Add(key,a=new());
                a.Add(row,transfer);
            }
        var result=new Dictionary<Key,NativeEurPayoff>();
        foreach(var (key,cell) in cells)
            if(cell.Finish(key,minEpisodes,minDays,penalty) is { } payoff)result.Add(key,payoff);
        return result;
    }
    static NativeEurPayoff? Predict(Dictionary<Key,NativeEurPayoff> cells,NativeEurDecisionContext ctx,int side,bool broad,bool transfer=false)
    {
        var keys=Keys(ctx,side,transfer);
        if(broad)keys=keys.OrderBy(k=>k.Level<5?1:0).ThenBy(k=>k.Level);
        foreach(var key in keys)if(cells.TryGetValue(key,out var payoff))return payoff;
        return null;
    }
    static RankingReceipt Rank(ValidationRow[] rows,bool broad)
    {
        decimal? Score(ValidationRow r)=>broad?r.Broad:r.Fine;
        var scored=rows.Where(r=>Score(r).HasValue).ToArray();
        var contrasts=new List<(long Day,decimal Delta)>();
        foreach(var clock in scored.GroupBy(r=>r.At))
        {
            var high=clock.Max(r=>Score(r)!.Value);var low=clock.Min(r=>Score(r)!.Value);
            if(high==low)continue;
            contrasts.Add((clock.Key/Day,clock.Where(r=>Score(r)==high).Average(r=>r.Observed)-
                clock.Where(r=>Score(r)==low).Average(r=>r.Observed)));
        }
        var days=contrasts.GroupBy(r=>r.Day).Select(g=>g.Average(r=>r.Delta)).ToArray();
        decimal? Mean(ValidationRow[] subset)=>subset.Length==0?null:subset.GroupBy(r=>r.At/Day).Average(g=>
            g.GroupBy(r=>r.Symbol).Average(s=>s.Average(r=>r.Observed)));
        var positive=scored.Where(r=>Score(r)>0m).ToArray();var other=scored.Where(r=>Score(r)<=0m).ToArray();
        return new(contrasts.Count,days.Length,days.Length==0?null:days.Average(),positive.Length,Mean(positive),other.Length,Mean(other));
    }
    internal static NativeHierarchicalOpportunityModel Fit(NativeEurCalibration calibration,int minEpisodes,int minDays,decimal penalty,bool transfer=false)
    {
        if(minDays<2||minEpisodes<minDays||penalty<0m)throw new ArgumentException("HIERARCHICAL_SUPPORT_PARAMETERS");
        var mature=calibration.Outcomes.Where(o=>o.Context is not null&&o.DecisionAt is long d&&d<o.ClosedAt&&
            o.ClosedAt<=o.AvailableAt&&o.AvailableAt<=calibration.ObservationThrough&&o.RiskEur>0m&&o.Side is -1 or 1).ToArray();
        var eligible=new List<NativeEurCalibrationOutcome>();int redundant=0,conflicts=0;
        foreach(var duplicate in mature.GroupBy(o=>(o.Family,o.Side,o.Context!.Symbol,o.DecisionAt)))
        {
            var first=duplicate.First();var keys=Keys(first.Context!,first.Side,transfer).ToArray();
            // Repeated equivalent evidence contributes one observation. Distinct
            // monetary outcomes at the same opportunity are not interchangeable.
            if(duplicate.Any(o=>o.ClosedAt!=first.ClosedAt||o.GrossEur!=first.GrossEur||o.NetEur!=first.NetEur||
                o.RiskEur!=first.RiskEur||o.EconomicManagement!=first.EconomicManagement||
                o.Context!.CostRiskFraction!=first.Context!.CostRiskFraction&&transfer||!Keys(o.Context!,o.Side,transfer).SequenceEqual(keys))) {conflicts++;continue;}
            eligible.Add(first with {AvailableAt=duplicate.Max(o=>o.AvailableAt)});redundant+=duplicate.Count()-1;
        }
        var fitted=new Dictionary<(string,int),Group>();
        foreach(var family in eligible.GroupBy(o=>(o.Family,o.Side)))
        {
            var days=family.Select(o=>o.DecisionAt!.Value/Day).Distinct().OrderBy(x=>x).ToArray();
            bool broad=false;int validationDays=0;decimal? fineLoss=null,broadLoss=null;
            RankingReceipt? fineRanking=null,broadRanking=null;
            if(days.Length>=2*minDays)
            {
                long split=days[Math.Max(minDays,days.Length*2/3)]*Day;
                var train=Build(family.Where(o=>o.AvailableAt<split),minEpisodes,minDays,penalty,transfer);
                var validation=family.Where(o=>o.DecisionAt>=split&&o.Context!.CostRiskFraction>=0m).Select(o=>new ValidationRow(o.DecisionAt!.Value,o.Context!.Symbol,
                    o.NetEur/o.RiskEur,Predict(train,o.Context!,o.Side,false,transfer)?.NetMeanEur-(transfer?o.Context!.CostRiskFraction:0m),
                    Predict(train,o.Context!,o.Side,true,transfer)?.NetMeanEur-(transfer?o.Context!.CostRiskFraction:0m))).ToArray();
                fineRanking=Rank(validation,false);broadRanking=Rank(validation,true);
                var comparison=validation.Where(x=>x.Fine.HasValue&&x.Broad.HasValue).Select(x=>(Day:x.At/Day,x.Symbol,
                    Fine:Math.Abs(x.Fine!.Value-x.Observed),Broad:Math.Abs(x.Broad!.Value-x.Observed))).GroupBy(x=>x.Day).Select(g=>
                {
                    var symbols=g.GroupBy(x=>x.Symbol).Select(s=>(Fine:s.Average(x=>x.Fine),Broad:s.Average(x=>x.Broad))).ToArray();
                    return (Fine:symbols.Average(x=>x.Fine),Broad:symbols.Average(x=>x.Broad));
                }).ToArray();
                validationDays=comparison.Length;
                if(validationDays>=minDays)
                {fineLoss=comparison.Average(x=>x.Fine);broadLoss=comparison.Average(x=>x.Broad);broad=broadLoss<fineLoss;}
            }
            fitted.Add(family.Key,new(Build(family,minEpisodes,minDays,penalty,transfer),broad,validationDays,fineLoss,broadLoss,fineRanking,broadRanking));
        }
        return new(calibration.ObservationThrough,fitted,mature.Length,eligible.Count,redundant,conflicts,transfer);
    }
    internal NativeEurPayoff? Estimate(string family,int side,NativeEurDecisionContext ctx,long at)
    {
        if(at<=through||!groups.TryGetValue((family,side),out var group))return null;
        var estimate=Predict(group.Cells,ctx,side,group.BroadFirst,transfer);
        return estimate is null?null:estimate with {Cohort=estimate.Cohort+(group.BroadFirst?"/BROAD_VALIDATED":"/FINE_OR_SUPPORT_BACKOFF")};
    }
    internal object Receipt()=>new {CostTransfer=transfer,OriginalMatureLabels=originalLabels,UniqueLabels=uniqueLabels,RedundantLabels=redundantLabels,ConflictingGroups=conflictingGroups,
        Families=groups.Select(x=>new {x.Key.Family,x.Key.Side,SupportedCells=x.Value.Cells.Count,
        x.Value.BroadFirst,x.Value.ValidationDays,x.Value.FineLoss,x.Value.BroadLoss,x.Value.FineRanking,x.Value.BroadRanking}).ToArray()};
}
