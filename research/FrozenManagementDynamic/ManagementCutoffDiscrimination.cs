using System.Text.Json;
using Mxm.Core;

internal static class ManagementCutoffDiscrimination
{
    const long Day=86400000L, Split=1789344000000L;
    record StateRow(NativeManagementDynamicState State,string Action,NativeOriginalManagementLabel? Label);
    record ForecastRow(long Sequence,string Episode,long At,string Mode,NativeManagementDynamicForecast Forecast,decimal? Outcome,decimal Risk);
    record Hist(string Episode,long OpenedAt,long AvailableAt,decimal Risk,decimal Y,decimal? Mean);
    record Row(string Mode,long At,long OpenedAt,string Episode,decimal Risk,decimal? Y,decimal P,decimal E);
    static void Need(bool b,string code){if(!b)throw new InvalidDataException(code);}
    static bool Support(Hist[] a)=>a.Select(x=>x.Episode).Distinct().Count()>=5&&a.Select(x=>x.OpenedAt/Day).Distinct().Count()>=5;
    static (Hist H,decimal W)[] Weighted(Hist[] a)=>a.GroupBy(x=>x.Episode).SelectMany(g=>g.Select(x=>(x,1m/g.Count()))).ToArray();
    static decimal? Ratio(decimal a,decimal b)=>b==0m?null:a/b;
    sealed class Pairs
    {
        public long Count,Ties;public decimal Mass,TieMass,Concordance;
        public void Add(decimal a,decimal b,decimal w){Count++;Mass+=w;if(a==b){Ties++;TieMass+=w;}Concordance+=w*(a>b?1m:a==b?0.5m:0m);}
        public object Report()=>new{Count,Ties,Mass,TieMass,Concordance,Auc=Ratio(Concordance,Mass)};
    }
    static object Rank(Row[] all,bool exceptional)
    {
        decimal Score(Row x)=>exceptional?x.E:x.P;
        bool Positive(Row x)=>exceptional?x.Y!.Value>x.Risk:x.Y!.Value>0m;
        var known=all.Where(x=>x.Y.HasValue).ToArray();
        var weighted=known.GroupBy(x=>x.Episode).SelectMany(g=>g.Select(x=>(R:x,W:1m/g.Count()))).ToArray();
        var pos=weighted.Where(x=>Positive(x.R)).ToArray();var neg=weighted.Where(x=>!Positive(x.R)).ToArray();
        var within=new Pairs();var between=new Pairs();var sameClock=new Pairs();var pooled=new Pairs();
        foreach(var p in pos)foreach(var n in neg)
        {
            if(p.R.Episode==n.R.Episode)continue;
            decimal a=Score(p.R),b=Score(n.R),w=p.W*n.W;
            pooled.Add(a,b,w);(p.R.At/Day==n.R.At/Day?within:between).Add(a,b,w);
            if(p.R.At==n.R.At)sameClock.Add(a,b,w);
        }
        var daily=all.GroupBy(x=>x.At/Day).OrderBy(g=>g.Key).Select(g=>{
            var k=g.Where(x=>x.Y.HasValue).ToArray();var pair=new Pairs();
            var wg=weighted.Where(x=>x.R.At/Day==g.Key).ToArray();
            foreach(var p in wg.Where(x=>Positive(x.R)))foreach(var n in wg.Where(x=>!Positive(x.R)))
                if(p.R.Episode!=n.R.Episode)pair.Add(Score(p.R),Score(n.R),p.W*n.W);
            return new{Cutoff=g.Key*Day,Queries=g.Count(),Known=k.Length,Distinct=g.Select(Score).Distinct().Count(),
                Positive=k.Count(Positive),NonPositive=k.Count(x=>!Positive(x)),Pair=pair.Report()};
        }).ToArray();
        Need(pooled.Count==within.Count+between.Count&&pooled.Ties==within.Ties+between.Ties&&Math.Abs(pooled.Mass-within.Mass-between.Mass)<1e-18m,"RANK_PARTITION");
        decimal mass=weighted.Sum(x=>x.W);
        return new{Queries=all.Length,Known=known.Length,Unknown=all.Length-known.Length,Cutoffs=daily.Length,
            DistinctAcrossCutoffs=all.Select(Score).Distinct().Count(),ConstantCutoffs=daily.Count(x=>x.Distinct==1),
            BothClassesCutoffs=daily.Count(x=>x.Positive>0&&x.NonPositive>0),
            All=pooled.Report(),WithinCutoff=within.Report(),BetweenCutoff=between.Report(),SameDecisionClock=sameClock.Report(),
            WithinPairWeightFraction=Ratio(within.Mass,pooled.Mass),BetweenPairWeightFraction=Ratio(between.Mass,pooled.Mass),
            Brier=Ratio(weighted.Sum(x=>x.W*(Score(x.R)-(Positive(x.R)?1m:0m))*(Score(x.R)-(Positive(x.R)?1m:0m))),mass),Daily=daily};
    }
    public static void Check()
    {
        var p=new Pairs();p.Add(.4m,.4m,2m);p.Add(.7m,.2m,1m);
        Need(p.Count==2&&p.Ties==1&&p.Concordance==2m&&p.Mass==3m,"RANK_LITERAL");
    }
    public static void Run(string input,string id,string output)
    {
        using var f=File.OpenRead(input);using var doc=JsonDocument.Parse(f);
        var states=doc.RootElement.GetProperty("States").Deserialize<StateRow[]>()!;
        var forecasts=doc.RootElement.GetProperty("Forecasts").Deserialize<ForecastRow[]>()!.Where(x=>x.Mode=="RISK_NORMALIZED").ToArray();
        var by=states.ToDictionary(x=>x.State.Mark.Sequence);var original=forecasts.ToDictionary(x=>x.Sequence);
        var hist=states.Where(x=>x.Label?.RemainingNetVsLiquidateEur is not null).Select(x=>{
            var m=x.State.Mark;var l=x.Label!;
            Need(m.Risk>0m&&l.AvailableAt>=m.At&&l.Target==NativeOriginalManagementLearning.Target&&l.FundingScope==NativeOriginalManagementEstimator.QualifiedFundingScope,"RANK_LABEL");
            return new Hist(m.Episode,m.OpenedAt,l.AvailableAt,m.Risk,l.RemainingNetVsLiquidateEur!.Value,
                original.TryGetValue(m.Sequence,out var p)?p.Forecast.Mean:null);
        }).ToArray();
        var rows=new List<Row>();int unsupported=0,rawMismatch=0,exMismatch=0;decimal maxDiff=0m;
        foreach(var day in forecasts.GroupBy(x=>x.At/Day).OrderBy(g=>g.Key))
        {
            long cut=day.Key*Day;var mature=hist.Where(x=>x.AvailableAt<cut).ToArray();
            var prior=mature.Where(x=>x.Mean.HasValue).ToArray();
            if(!Support(prior)){unsupported+=day.Count();continue;}
            var w=Weighted(prior);decimal mass=w.Sum(x=>x.W);
            decimal beta=mature.GroupBy(x=>x.Episode).Average(g=>g.Average(x=>x.Y/x.Risk));
            decimal center=w.Sum(x=>x.W*(x.H.Y-x.H.Mean!.Value)/x.H.Risk)/mass;
            var residual=w.Select(x=>(R:(x.H.Y-x.H.Mean!.Value)/x.H.Risk-center,x.W)).ToArray();
            decimal canonical=residual.Where(x=>beta+x.R>0m).Sum(x=>x.W)/mass;
            decimal canonicalEx=residual.Where(x=>beta+x.R>1m).Sum(x=>x.W)/mass;
            decimal temporal=w.Where(x=>x.H.Y>0m).Sum(x=>x.W)/mass;
            decimal temporalEx=w.Where(x=>x.H.Y>x.H.Risk).Sum(x=>x.W)/mass;
            decimal median=0m,cum=0m;
            foreach(var x in w.OrderBy(x=>x.H.Risk)){cum+=x.W;if(cum>=mass/2m){median=x.H.Risk;break;}}
            Need(median>0m,"RANK_MEDIAN");
            foreach(var q in day)
            {
                var m=by[q.Sequence].State.Mark;
                Need(m.At==q.At&&m.Episode==q.Episode&&m.Risk==q.Risk&&q.Risk>0m&&q.Forecast.Mean==beta*q.Risk&&q.Forecast.LatestAvailableAt<cut,"RANK_BINDING");
                decimal raw=residual.Where(x=>q.Forecast.Mean+q.Risk*x.R>0m).Sum(x=>x.W)/mass;
                decimal ex=residual.Where(x=>q.Forecast.Mean+q.Risk*x.R>q.Risk).Sum(x=>x.W)/mass;
                if(raw!=canonical)rawMismatch++;if(ex!=canonicalEx)exMismatch++;
                maxDiff=Math.Max(maxDiff,Math.Max(Math.Abs(raw-canonical),Math.Abs(ex-canonicalEx)));
                var cohort=w.Where(x=>(x.H.Risk<=median)==(q.Risk<=median)).ToArray();decimal cw=cohort.Sum(x=>x.W);
                Need(cw>0m,"RANK_COHORT");
                void Add(string mode,decimal p,decimal e)=>rows.Add(new(mode,q.At,m.OpenedAt,q.Episode,q.Risk,q.Outcome,p,e));
                Add("ORIGINAL_POSITIVE",q.Forecast.PositiveProbability,0m);
                Add("RISK_SCALED_RAW",raw,ex);Add("RISK_SCALED_CANONICAL",canonical,canonicalEx);
                Add("TEMPORAL_PRIOR_FREQUENCY",temporal,temporalEx);
                Add("RISK_COHORT_PRIOR_FREQUENCY",cohort.Where(x=>x.H.Y>0m).Sum(x=>x.W)/cw,cohort.Where(x=>x.H.Y>x.H.Risk).Sum(x=>x.W)/cw);
                decimal riskRank=w.Where(x=>x.H.Risk<q.Risk).Sum(x=>x.W)/mass+w.Where(x=>x.H.Risk==q.Risk).Sum(x=>x.W)/(2m*mass);
                Add("RISK_RANK_DIAGNOSTIC",riskRank,riskRank);Add("INVERSE_RISK_RANK_DIAGNOSTIC",1m-riskRank,1m-riskRank);
            }
        }
        Need(rows.Count==7*(forecasts.Length-unsupported),"RANK_ROSTER");
        var reports=rows.GroupBy(x=>(x.Mode,Phase:x.At<Split?"EARLIER_EXPOSED":"LATER_EXPOSED")).Select(g=>new{g.Key.Mode,g.Key.Phase,
            Positive=Rank(g.ToArray(),false),Exceptional=g.Key.Mode=="ORIGINAL_POSITIVE"?null:Rank(g.ToArray(),true)}).ToArray();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Id=id,OriginalForecasts=forecasts.Length,Matched=rows.Count/7,Unsupported=unsupported,
            RawPositiveDiffersFromCanonical=rawMismatch,RawExceptionalDiffersFromCanonical=exMismatch,MaxProbabilityDifference=maxDiff,
            Reports=reports,RiskRankIsNotCalibratedProbability=true,NoIidInference=true,MeanUnchanged=true,PolicyUnchanged=true,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false}));
    }
}
