using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

internal static class BondCurveRecovery
{
    const long H=3_600_000L,D=86_400_000L;
    static readonly string[] Methods={"CASH","OWN_MOMENTUM","OTHER_MOMENTUM","RELATIVE_CONVERGENCE","CAUSAL_RIDGE"};
    record Registration(string Study,string[] Symbols,long HistoricalStart,long HistoricalEnd,long NewSourceEnd,
        long SelectionStart,long EvaluationStart,int[] HorizonsHours,string[] Methods,int MinimumTrainingDays,decimal RidgePenalty);
    record Market(string Symbol,NativeClosedMarketBar[] Bars);
    record Input(Registration Registration,Market[] Markets);
    record Feature(long At,double Own,double Other);
    record Label(long Mature,long Day,double Own,double Other,double Move);
    record Forecast(long At,long LatestMature,int TrainingDays,int[] Sides,double? Move,string Phase);
    sealed class Fit
    {
        readonly HashSet<long> days=new();
        long n;double sx,sz,sy,sxx,szz,sxz,sxy,szy;
        public long Latest {get;private set;}
        public int Days=>days.Count;
        public void Add(Label l)
        {
            days.Add(l.Day);Latest=l.Mature;n++;
            sx+=l.Own;sz+=l.Other;sy+=l.Move;sxx+=l.Own*l.Own;szz+=l.Other*l.Other;
            sxz+=l.Own*l.Other;sxy+=l.Own*l.Move;szy+=l.Other*l.Move;
        }
        public int Side(Feature f,int minimum,double penalty)
        {
            if(Days<minimum||n<3)return 0;
            double mx=sx/n,mz=sz/n,my=sy/n;
            double vx=sxx/n-mx*mx,vz=szz/n-mz*mz;
            if(vx<=0||vz<=0)return 0;
            double ax=Math.Sqrt(vx),az=Math.Sqrt(vz),c=(sxz/n-mx*mz)/(ax*az);
            double a=1+penalty,b=(sxy/n-mx*my)/ax,d=(szy/n-mz*my)/az;
            double det=a*a-c*c;if(det<=0)return 0;
            double w=(a*b-c*d)/det,v=(a*d-c*b)/det;
            return Math.Sign(my+w*(f.Own-mx)/ax+v*(f.Other-mz)/az);
        }
    }
    static string Phase(Registration p,long at)=>at<p.SelectionStart?"DEVELOPMENT":
        at<p.EvaluationStart?"SELECTION":at<p.HistoricalEnd?"LATER_EXPOSED":"FINAL_SOURCE_EXPOSED";
    static Forecast[] Forecasts(Registration p,NativeClosedMarketBar[] own,NativeClosedMarketBar[] other,int horizon)
    {
        var a=own.ToDictionary(b=>b.CloseAt);var b=other.ToDictionary(x=>x.CloseAt);
        var features=new List<Feature>();var labels=new List<Label>();var outcomes=new Dictionary<long,double>();
        foreach(var at in a.Keys.Intersect(b.Keys).Order())
        {
            if(!a.TryGetValue(at-H,out var x)||!b.TryGetValue(at-H,out var y))continue;
            var u=a[at];var v=b[at];
            if(u.OpenAt!=x.CloseAt||v.OpenAt!=y.CloseAt)continue;
            var f=new Feature(at+1,(double)(u.Close/x.Close-1m),(double)(v.Close/y.Close-1m));
            features.Add(f); // decision exists independently of future coverage
            long end=at+horizon*H;
            if(Phase(p,f.At)!=Phase(p,end+1))continue;
            if(!Enumerable.Range(1,horizon).All(k=>a.ContainsKey(at+k*H)&&b.ContainsKey(at+k*H)))continue;
            double move=(double)(a[end].Close/u.Close-1m);
            outcomes[f.At]=move;labels.Add(new(end+1,(end+1)/D,f.Own,f.Other,move));
        }
        var maturity=labels.OrderBy(x=>x.Mature).ToArray();int index=0;var fit=new Fit();var output=new List<Forecast>();
        foreach(var f in features)
        {
            long cutoff=f.At/D*D;
            while(index<maturity.Length&&maturity[index].Mature<cutoff)fit.Add(maturity[index++]);
            if(fit.Latest>=cutoff&&fit.Latest!=0)throw new InvalidDataException("BCF1_CURVE_CAUSALITY");
            int[] sides={0,Math.Sign(f.Own),Math.Sign(f.Other),Math.Sign(f.Other-f.Own),
                fit.Side(f,p.MinimumTrainingDays,(double)p.RidgePenalty)};
            output.Add(new(f.At,fit.Latest,fit.Days,sides,outcomes.TryGetValue(f.At,out double move)?move:null,Phase(p,f.At)));
        }
        return output.ToArray();
    }
    public static int Run(string source,string output)
    {
        byte[] bytes=File.ReadAllBytes(source);
        var data=JsonSerializer.Deserialize<Input>(bytes,new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString})!;
        var p=data.Registration;
        if(p.Study!="BCF1_CURVE_PRICE_RECOVERY_1"||!p.Symbols.SequenceEqual(new[]{"EUBobl-F","EUBund-F"})||
            !p.HorizonsHours.SequenceEqual(new[]{1,3})||!p.Methods.SequenceEqual(Methods)||p.MinimumTrainingDays!=20||
            p.RidgePenalty!=.1m||p.HistoricalStart>=p.SelectionStart||p.SelectionStart>=p.EvaluationStart||
            p.EvaluationStart>=p.HistoricalEnd||p.HistoricalEnd>=p.NewSourceEnd||
            !data.Markets.Select(x=>x.Symbol).Order(StringComparer.Ordinal).SequenceEqual(p.Symbols))
            throw new InvalidDataException("BCF1_CURVE_REGISTRATION");
        foreach(var m in data.Markets)
        {
            if(m.Bars.Any(x=>x.OpenAt<p.HistoricalStart||x.CloseAt>p.NewSourceEnd||x.CloseAt-x.OpenAt!=H||
                x.Low<=0||x.Low>Math.Min(x.Open,x.Close)||x.High<Math.Max(x.Open,x.Close)||x.TickVolume<0)||
                m.Bars.Zip(m.Bars.Skip(1)).Any(x=>x.First.CloseAt>x.Second.OpenAt))
                throw new InvalidDataException("BCF1_CURVE_BAR_GEOMETRY");
        }
        var results=new List<object>();
        foreach(var m in data.Markets)
        {
            var other=data.Markets.Single(x=>x.Symbol!=m.Symbol);
            foreach(int h in p.HorizonsHours)
            {
                var rows=Forecasts(p,m.Bars,other.Bars,h);
                foreach(var phase in rows.GroupBy(x=>x.Phase))
                for(int i=0;i<Methods.Length;i++)
                {
                    var decisions=phase.ToArray();var active=decisions.Where(x=>x.Sides[i]!=0).ToArray();
                    var known=active.Where(x=>x.Move.HasValue).ToArray();
                    results.Add(new {m.Symbol,HorizonHours=h,Phase=phase.Key,Method=Methods[i],
                        Decisions=decisions.Length,Active=active.Length,KnownActive=known.Length,
                        MissingActive=active.Length-known.Length,
                        Hits=known.Count(x=>x.Sides[i]*x.Move!.Value>0),
                        MeanSignedPriceReturn=known.Length==0?(double?)null:known.Average(x=>x.Sides[i]*x.Move!.Value),
                        MeanPerDecisionOnKnownLabels=decisions.Any(x=>x.Move.HasValue)?
                            decisions.Where(x=>x.Move.HasValue).Average(x=>x.Sides[i]*x.Move!.Value):(double?)null,
                        LatestMature=decisions.Max(x=>x.LatestMature),MinimumTrainingDays=p.MinimumTrainingDays});
                }
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new {Study=p.Study,
            SourceSha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),Results=results,
            PriceInformationOnly=true,MissingLabelsNotZero=true,AllTrialsDisclosed=true,
            PortfolioEvaluated=false,FundedNetEur=(decimal?)null,HistoricalCostsCertified=false,
            IndependentConfirmation=false,EconomicPromotion=false,Orders=0,CloudActivated=false}));
        return 0;
    }
    public static int SelfTest()
    {
        long start=1762128000000;int n=40*24;
        NativeClosedMarketBar[] Bars(int variant)=>Enumerable.Range(0,n).Select(i=>{
            long at=start+i*H;decimal x=100m+(i%31)*.01m+i*.001m+variant*(i%17)*.001m;
            return new NativeClosedMarketBar(at,at+H,x,x+.01m,x-.01m,x,10);
        }).ToArray();
        var p=new Registration("BCF1_CURVE_PRICE_RECOVERY_1",new[]{"EUBobl-F","EUBund-F"},start,
            start+39*D,start+40*D,start+10*D,start+20*D,new[]{1,3},Methods,20,.1m);
        var a=Bars(0);var b=Bars(1);long cutoff=start+30*D;
        var full=Forecasts(p,a,b,3).Where(x=>x.At<cutoff).ToArray();
        var truncated=Forecasts(p,a.Where(x=>x.CloseAt<cutoff).ToArray(),b.Where(x=>x.CloseAt<cutoff).ToArray(),3);
        if(!full.Select(x=>(x.At,x.LatestMature,x.TrainingDays,string.Join(",",x.Sides))).SequenceEqual(
            truncated.Select(x=>(x.At,x.LatestMature,x.TrainingDays,string.Join(",",x.Sides))))||
            !full.Any(x=>x.TrainingDays>=20)||!truncated.Any(x=>x.Move is null))
            throw new InvalidDataException("BCF1_CURVE_FUTURE_CENSORING");
        Console.WriteLine("BCF1_CURVE_CAUSAL_FUTURE_CENSORING_PASS");return 0;
    }
}
