using System.Text.Json;
using Mxm.Core;

// Research-only distribution attribution on conserved forecasts. No policy change,
// no refitting the monetary mean and no future label in the forecast distribution.
internal static class ManagementDistributionAttribution
{
    const long Day=86400000L, Split=1789344000000L;
    record StateRow(NativeManagementDynamicState State,string Action,NativeOriginalManagementLabel? Label);
    record PriorForecast(long Sequence,string Episode,long At,string Action,string Mode,NativeManagementDynamicForecast Forecast,decimal? Outcome,decimal Margin,decimal Risk);
    record History(string Episode,long OpenedAt,long AvailableAt,decimal Risk,decimal Y,decimal? Forecast);
    record DistributionPoint(decimal Residual,decimal Weight);
    record Dist(decimal P,decimal N,decimal Z,decimal Positive,decimal Adverse,decimal Exceptional);
    record Obs(string Mode,long At,long OpenedAt,string Episode,decimal Risk,decimal RiskMedian,decimal NetMark,decimal Mean,decimal? Y,Dist Distribution,int PriorEpisodes,decimal PriorResidualMean);
    static void Need(bool b,string code){if(!b)throw new InvalidDataException(code);}
    static decimal Sq(decimal x)=>x*x;
    static (History Row,decimal W)[] Weighted(IEnumerable<History> input)
        =>input.GroupBy(x=>x.Episode,StringComparer.Ordinal).SelectMany(g=>g.Select(x=>(x,1m/g.Count()))).ToArray();
    static bool Supported(IEnumerable<History> a)=>a.Select(x=>x.Episode).Distinct().Count()>=5&&a.Select(x=>x.OpenedAt/Day).Distinct().Count()>=5;
    sealed class Empirical
    {
        readonly DistributionPoint[] a;
        readonly decimal total;
        public decimal Center {get;}
        public Empirical((History Row,decimal W)[] w,Func<History,decimal> residual,bool center)
        {
            total=w.Sum(x=>x.W);Need(total>0m,"DIST_WEIGHT");
            Center=w.Sum(x=>x.W*residual(x.Row))/total;
            a=w.Select(x=>new DistributionPoint(residual(x.Row)-(center?Center:0m),x.W)).ToArray();
        }
        public Dist Evaluate(decimal mean,decimal scale,decimal risk)
        {
            Need(scale>0m&&risk>0m,"DIST_SCALE");
            decimal p=0m,n=0m,z=0m,positive=0m,adverse=0m,exceptional=0m;
            foreach(var x in a)
            {
                decimal y=mean+scale*x.Residual;
                if(y>0m){p+=x.Weight;positive+=x.Weight*y;if(y>risk)exceptional+=x.Weight;}
                else if(y<0m){n+=x.Weight;adverse-=x.Weight*y;}
                else z+=x.Weight;
            }
            return new(p/total,n/total,z/total,positive/total,adverse/total,exceptional/total);
        }
    }
    static decimal MedianRisk((History Row,decimal W)[] a)
    {
        decimal s=0m,t=a.Sum(x=>x.W)/2m;
        foreach(var x in a.OrderBy(x=>x.Row.Risk)){s+=x.W;if(s>=t)return x.Row.Risk;}
        return a.Max(x=>x.Row.Risk);
    }
    static decimal? Ratio(decimal a,decimal b)=>b==0m?null:a/b;
    static object Metrics(IEnumerable<Obs> source)
    {
        var all=source.ToArray();var known=all.Where(x=>x.Y.HasValue).ToArray();
        if(known.Length==0)return new{Queries=all.Length,Known=0,Unknown=all.Length};
        var a=known.GroupBy(x=>x.Episode,StringComparer.Ordinal).SelectMany(g=>g.Select(x=>(O:x,W:1m/g.Count()))).ToArray();
        decimal total=a.Sum(x=>x.W);
        decimal Avg(Func<Obs,decimal> f)=>a.Sum(x=>x.W*f(x.O))/total;
        decimal Y(Obs o)=>o.Y!.Value;
        decimal p=Avg(x=>x.Distribution.P),n=Avg(x=>x.Distribution.N),z=Avg(x=>x.Distribution.Z);
        decimal ap=Avg(x=>Y(x)>0m?1m:0m),an=Avg(x=>Y(x)<0m?1m:0m);
        decimal pos=Avg(x=>x.Distribution.Positive),neg=Avg(x=>x.Distribution.Adverse);
        decimal apos=Avg(x=>Math.Max(0m,Y(x))),aneg=Avg(x=>Math.Max(0m,-Y(x)));
        // Cross-episode ranking only; weighted AUC is descriptive, not an iid test.
        decimal concordance=0m,pairs=0m;
        var winners=a.Where(x=>Y(x.O)>0m).ToArray();var others=a.Where(x=>Y(x.O)<=0m).ToArray();
        foreach(var win in winners)foreach(var loss in others)
        {
            if(win.O.Episode==loss.O.Episode)continue;
            decimal w=win.W*loss.W;pairs+=w;
            concordance+=w*(win.O.Distribution.P>loss.O.Distribution.P?1m:win.O.Distribution.P==loss.O.Distribution.P ? 0.5m : 0m);
        }
        return new{Queries=all.Length,Known=known.Length,Unknown=all.Length-known.Length,
            Episodes=a.Select(x=>x.O.Episode).Distinct().Count(),Days=a.Select(x=>x.O.At/Day).Distinct().Count(),
            PredictedMean=Avg(x=>x.Mean),ActualMean=Avg(Y),MeanRisk=Avg(x=>x.Risk),
            PredictedPositiveProbability=p,ActualPositiveProbability=ap,PredictedAdverseProbability=n,ActualAdverseProbability=an,
            PredictedZeroProbability=z,ActualZeroProbability=1m-ap-an,
            PositiveContribution=pos,ActualPositiveContribution=apos,AdverseContribution=neg,ActualAdverseContribution=aneg,
            PositiveConditional=Ratio(pos,p),ActualPositiveConditional=Ratio(apos,ap),
            AdverseConditional=Ratio(neg,n),ActualAdverseConditional=Ratio(aneg,an),
            BrierPositive=Avg(x=>Sq(x.Distribution.P-(Y(x)>0m?1m:0m))),
            BrierAdverse=Avg(x=>Sq(x.Distribution.N-(Y(x)<0m?1m:0m))),
            CrossEpisodeWeightedAuc=Ratio(concordance,pairs),CrossEpisodePairWeight=pairs,
            ExceptionalDefinition="REMAINING_NET_GT_ONE_PLAN_RISK_DIAGNOSTIC_ONLY",
            ExceptionalProbability=Avg(x=>x.Distribution.Exceptional),ActualExceptionalProbability=Avg(x=>Y(x)>x.Risk?1m:0m),
            BrierExceptional=Avg(x=>Sq(x.Distribution.Exceptional-(Y(x)>x.Risk?1m:0m))),
            ActualExceptionalShareOfPositive=Ratio(Avg(x=>Y(x)>x.Risk?Y(x):0m),apos),
            DistributionMinusMean=pos-neg-Avg(x=>x.Mean),
            MeanPriorResidual=Avg(x=>x.PriorResidualMean),MinimumPriorEpisodes=all.Min(x=>x.PriorEpisodes)};
    }
    public static void Check()
    {
        var h=new[]{new History("A",0,1,1m,-1m,null),new History("B",0,1,1m,0m,null),new History("C",0,1,1m,2m,null)};
        var e=new Empirical(Weighted(h),x=>x.Y,false).Evaluate(0m,1m,1m);
        Need(e.P==1m/3m&&e.N==1m/3m&&e.Z==1m/3m&&e.Positive==2m/3m&&e.Adverse==1m/3m&&e.Exceptional==1m/3m,"DIST_LITERAL");
        var c=new Empirical(Weighted(h),x=>x.Y,true).Evaluate(5m,2m,1m);
        Need(Math.Abs(c.Positive-c.Adverse-5m)<0.00000000000000000001m,"DIST_CENTER");
        Console.WriteLine("MANAGEMENT_DISTRIBUTION_ATTRIBUTION_LITERAL_OK");
    }
    public static void Run(string input,string id,string output)
    {
        using var file=File.OpenRead(input);using var doc=JsonDocument.Parse(file);
        var states=doc.RootElement.GetProperty("States").Deserialize<StateRow[]>()!;
        var forecasts=doc.RootElement.GetProperty("Forecasts").Deserialize<PriorForecast[]>()!.Where(x=>x.Mode=="RISK_NORMALIZED").ToArray();
        Need(states.Length>0&&states.Select(x=>x.State.Mark.Sequence).Distinct().Count()==states.Length&&
            states.Select(x=>x.State.Mark.Book).Distinct().Count()==1&&forecasts.Select(x=>x.Sequence).Distinct().Count()==forecasts.Length,"DIST_ROSTER");
        var by=states.ToDictionary(x=>x.State.Mark.Sequence);
        var original=forecasts.ToDictionary(x=>x.Sequence);
        var history=states.Where(x=>x.Label?.RemainingNetVsLiquidateEur is not null).Select(x=>{
            var m=x.State.Mark;var l=x.Label!;
            Need(m.Risk>0m&&l.AvailableAt>=m.At&&l.Target==NativeOriginalManagementLearning.Target&&
                l.FundingScope==NativeOriginalManagementEstimator.QualifiedFundingScope,"DIST_LABEL");
            if(original.TryGetValue(m.Sequence,out var f))Need(f.At==m.At&&f.Episode==m.Episode&&f.Risk==m.Risk&&f.Outcome==l.RemainingNetVsLiquidateEur,"DIST_PRIOR_ID");
            return new History(m.Episode,m.OpenedAt,l.AvailableAt,m.Risk,l.RemainingNetVsLiquidateEur!.Value,
                original.TryGetValue(m.Sequence,out var p)?p.Forecast.Mean:null);
        }).ToArray();
        var rows=new List<Obs>();int unsupported=0,originalParity=0;decimal maxParityError=0m;
        foreach(var day in forecasts.GroupBy(x=>x.At/Day).OrderBy(g=>g.Key))
        {
            long cutoff=day.Key*Day;
            var mature=history.Where(x=>x.AvailableAt<cutoff).ToArray();
            Need(Supported(mature),"DIST_ORIGINAL_SUPPORT");
            var weighted=Weighted(mature);decimal median=MedianRisk(weighted);
            decimal norm=mature.GroupBy(x=>x.Episode).Average(g=>g.Average(x=>x.Y/x.Risk));
            var inSample=new Empirical(weighted,x=>x.Y-norm*x.Risk,false);
            var prior=mature.Where(x=>x.Forecast.HasValue).ToArray();
            bool support=Supported(prior);
            var pre=Weighted(prior);
            var eur=support?new Empirical(pre,x=>x.Y-x.Forecast!.Value,true):null;
            var risk=support?new Empirical(pre,x=>(x.Y-x.Forecast!.Value)/x.Risk,true):null;
            int episodes=prior.Select(x=>x.Episode).Distinct().Count();
            foreach(var f in day)
            {
                var m=by[f.Sequence].State.Mark;Need(f.At==m.At&&f.Episode==m.Episode&&f.Risk==m.Risk&&f.Forecast.LatestAvailableAt<cutoff&&f.Forecast.Mean==norm*m.Risk,"DIST_MEAN_BINDING");
                var d=inSample.Evaluate(f.Forecast.Mean,1m,m.Risk);
                decimal err=new[]{Math.Abs(d.P-f.Forecast.PositiveProbability),Math.Abs(d.Positive-f.Forecast.ExpectedPositive),Math.Abs(d.Adverse-f.Forecast.ExpectedAdverse)}.Max();
                maxParityError=Math.Max(maxParityError,err);Need(err<0.00000000000000000001m,"DIST_ORIGINAL_DISTRIBUTION_PARITY");originalParity++;
                if(!support){unsupported++;continue;}
                void Add(string mode,Dist distribution,decimal drift)=>rows.Add(new(mode,m.At,m.OpenedAt,m.Episode,m.Risk,median,m.NetMark,f.Forecast.Mean,f.Outcome,distribution,episodes,drift));
                Add("ORIGINAL_IN_SAMPLE_EUR",d,inSample.Center);
                Add("PREQUENTIAL_CENTERED_EUR",eur!.Evaluate(f.Forecast.Mean,1m,m.Risk),eur.Center);
                Add("PREQUENTIAL_CENTERED_RISK",risk!.Evaluate(f.Forecast.Mean,m.Risk,m.Risk),risk.Center);
            }
        }
        Need(originalParity==forecasts.Length&&rows.Count==3*(forecasts.Length-unsupported),"DIST_COMPARABLE_ROSTER");
        string Phase(Obs x)=>x.At<Split?"EARLIER_EXPOSED":"LATER_EXPOSED";
        var reports=rows.GroupBy(x=>(x.Mode,Phase:Phase(x))).Select(g=>new{g.Key.Mode,g.Key.Phase,Metrics=Metrics(g),
            RiskCohorts=g.GroupBy(x=>x.Risk<=x.RiskMedian?"LE_PRIOR_MEDIAN":"GT_PRIOR_MEDIAN").Select(v=>new{Cohort=v.Key,Metrics=Metrics(v)}),
            MonetaryState=g.GroupBy(x=>x.NetMark>=0m?"NONNEGATIVE":"NEGATIVE").Select(v=>new{Cohort=v.Key,Metrics=Metrics(v)}),
            WeeklyEntryBlocks=g.GroupBy(x=>x.OpenedAt/(7*Day)).Select(v=>new{Block=v.Key,Metrics=Metrics(v)})}).ToArray();
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Id=id,CausalMarks=states.Length,OriginalForecasts=forecasts.Length,
            OriginalDistributionComparisons=originalParity,MaxOriginalDistributionAbsoluteError=maxParityError,Unsupported=unsupported,
            MatchedQueries=rows.Count/3,Reports=reports,NoIidInference=true,NoInstrumentOrSideInCompactMark=true,
            MeanUnchanged=true,PolicyUnchanged=true,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            IndependentConfirmation=false,PortfolioEconomicEffectCertified=false}));
    }
}
