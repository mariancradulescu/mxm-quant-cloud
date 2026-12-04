using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;
static void Need(bool b,string msg){if(!b)throw new InvalidDataException(msg);}
const long day=86_400_000;
const long boundary=1785715200000;
if(args.Length!=3)throw new ArgumentException("source stage-recovery-directory output-directory");
var opts=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString};
var raw=File.ReadAllBytes(args[0]);var src=JsonSerializer.Deserialize<Source>(raw,opts)!;
Need(src.SourceRunId==41735441128&&src.RawReadbackMatched&&src.OrdersSubmitted==0&&!src.CloudActivated&&src.Forecasts.Length==646,"SOURCE");
var rows=src.Forecasts.OrderBy(x=>x.At).ThenBy(x=>x.Symbol,StringComparer.Ordinal).ToArray();
Need(rows.Select(x=>(x.Symbol,x.At)).Distinct().Count()==rows.Length&&rows.All(x=>x.Exit-x.At==7200000&&x.ScaleBps>0&&x.CostBps>=0),"ROW_IDENTITY");
var routes=new[]{new Route("ASIA_EUROPE",new[]{"AUS200","JPN225"},new[]{"GER40","UK100"}),new Route("ASIA_US",new[]{"AUS200","JPN225"},new[]{"US500","NAS100"}),new Route("EUROPE_US",new[]{"GER40","UK100"},new[]{"US500","NAS100"})};
var facts=new List<NativeRegionalAdaptiveRow>();var coverage=new List<object>();
foreach(var route in routes)
{
    int missed=0;var targets=rows.Where(x=>route.Targets.Contains(x.Symbol)).ToArray();
    foreach(var t in targets)
    {
        var peers=route.Peers.Select(s=>rows.Where(x=>x.Symbol==s&&x.Exit/day==t.At/day&&x.Exit<t.At).ToArray()).ToArray();
        if(peers.Any(x=>x.Length!=1||x[0].OutcomeBps is null)){missed++;continue;}
        decimal[] impulse=peers.Select(x=>x[0].OutcomeBps!.Value/x[0].ScaleBps).ToArray();
        facts.Add(new(route.Id,t.Symbol,t.At,t.Exit,impulse.Average(),Math.Abs(impulse[0]-impulse[1]),t.ScaleBps,t.OutcomeBps,t.CostBps));
    }
    coverage.Add(new{route.Id,Targets=targets.Length,MissingPeer=missed});
}
var variants=new[]{new Variant("LOCAL_ALL",0,0),new Variant("IMPULSE_ALL",0,1),new Variant("DISPERSION_ALL",0,2),
    new Variant("IMPULSE_30D",30,1),new Variant("DISPERSION_30D",30,2),new Variant("IMPULSE_15D",15,1),new Variant("DISPERSION_15D",15,2)};
var trace=new List<Score>();int unmatched=0,unknown=0;
foreach(var t in facts.OrderBy(x=>x.At))
{
    var forecasts=variants.Select(v=>NativeRegionalAdaptiveFit.Predict(facts,t,v.Lookback,v.Mode)).ToArray();
    if(forecasts.Any(x=>x is null)){unmatched++;continue;}
    Need(forecasts.All(x=>x!.LatestMaturity<t.At),"STRICT_CAUSALITY");
    if(t.OutcomeBps is null){unknown++;continue;}
    // No target outcome is read by Predict; mutation test on exact observed origin.
    var mutated=facts.Select(x=>x.AvailableAt>=t.At?x with{OutcomeBps=99999m}:x).ToArray();
    Need(variants.Select(v=>NativeRegionalAdaptiveFit.Predict(mutated,t,v.Lookback,v.Mode)).SequenceEqual(forecasts),"FUTURE_MUTATION");
    string phase=t.At<boundary?"SELECTION":"LATER";
    void Add(string name,decimal? pred,decimal? p,int side)
    {
        decimal gross=side*t.OutcomeBps.Value,cost=side==0?0:2*t.CostBps;
        trace.Add(new(t.Route,t.Symbol,t.At,phase,name,pred,p,side,t.OutcomeBps.Value,gross,gross-cost));
    }
    for(int i=0;i<variants.Length;i++)
    {
        var f=forecasts[i]!;Add(variants[i].Id+"_DIRECTION",f.MeanBps,f.PositiveProbability,Math.Sign(f.MeanBps));
        Add(variants[i].Id+"_COST",f.MeanBps,f.PositiveProbability,Math.Abs(f.MeanBps)>2*t.CostBps?Math.Sign(f.MeanBps):0);
    }
    Add("FOLLOW",null,null,Math.Sign(t.Impulse));Add("CASH",null,null,0);
}
var reports=trace.GroupBy(x=>(x.Route,x.Phase,x.Rule)).Select(g=>new{
    g.Key.Route,g.Key.Phase,g.Key.Rule,Rows=g.Count(),Active=g.Count(x=>x.Side!=0),Days=g.Select(x=>x.At/day).Distinct().Count(),
    GrossBps=g.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Gross)),
    AdverseNetProxyBps=g.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Net)),
    MaeBps=g.All(x=>x.Pred.HasValue)?g.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>Math.Abs(x.Pred!.Value-x.Actual))):(decimal?)null,
    Brier=g.All(x=>x.Probability.HasValue)?g.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>{decimal e=x.Probability!.Value-(x.Actual>0?1m:0m);return e*e;})):(decimal?)null
}).ToArray();
// The independent robustness component resamples whole original common-book
// weekly closed-cash increments, using identical sampled week indices across
// all alternatives and cost scenarios. It does NOT simulate trades or equity.
var books=new Dictionary<string,decimal[]>();string[]? calendar=null;var hashes=new List<string>();
for(int s=0;s<3;s++)
{
    byte[] b=File.ReadAllBytes(Path.Combine(args[1],"S"+s,"comparison.json"));
    hashes.Add(Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant());
    using var j=JsonDocument.Parse(b);var root=j.RootElement;
    Need(root.GetProperty("EachBookInitialCapitalEur").GetDecimal()==300&&root.GetProperty("Orders").GetInt32()==0&&!root.GetProperty("CloudActivated").GetBoolean(),"COMMON_BOOK_IDENTITY");
    foreach(var book in root.GetProperty("Books").EnumerateObject())
    {
        var full=book.Value.GetProperty("Full");var weeks=full.GetProperty("Weekly").EnumerateArray().ToArray();
        Need(weeks.Length==12&&full.GetProperty("UnknownWeeks").GetInt32()==0&&weeks.All(w=>w.GetProperty("FullCalendarWeek").GetBoolean()),"COMMON_WEEKS");
        string[] clock=weeks.Select(w=>w.GetProperty("FromUtc").GetString()!).ToArray();
        calendar??=clock;Need(calendar.SequenceEqual(clock),"COMMON_CLOCKS");
        var net=weeks.Select(w=>w.GetProperty("NetEur").GetDecimal()).ToArray();
        Need(Math.Abs(net.Sum()-full.GetProperty("NetClosedEur").GetDecimal())<.000001m,"WEEK_SUM");
        books.Add("S"+s+"/"+book.Name,net);
    }
}
Need(books.Count==33,"COMMON_BOOK_COUNT");
var mc=new List<object>();const int iterations=2000;
foreach(int block in new[]{2,4})
{
    // Deterministic circular block-bootstrap. Wraparound is a declared
    // sensitivity assumption; twelve weeks are not independent confirmation.
    var rng=new Random(20261204+block);
    var paths=Enumerable.Range(0,iterations).Select(_=>{
        var indices=new List<int>();while(indices.Count<12){int i=rng.Next(12);for(int k=0;k<block&&indices.Count<12;k++)indices.Add((i+k)%12);}return indices.ToArray();
    }).ToArray();
    foreach(var (id,values) in books)
    {
        var totals=new decimal[iterations];int cashBelow210=0;
        for(int i=0;i<iterations;i++)
        {
            decimal cash=300;bool below=false;
            foreach(int k in paths[i]){cash+=values[k];if(cash<210)below=true;}
            totals[i]=cash-300;if(below)cashBelow210++;
        }
        Array.Sort(totals);
        mc.Add(new{Book=id,BlockWeeks=block,Iterations=iterations,Seed=20261204+block,
            ObservedNet=values.Sum(),P05=totals[99],Median=totals[999],P95=totals[1899],
            NegativeNetFraction=totals.Count(x=>x<0)/(decimal)iterations,
            WeeklyClosedCashBelow210Fraction=cashBelow210/(decimal)iterations});
    }
}
Directory.CreateDirectory(args[2]);
var output=new{Study="REGIONAL_ADAPTIVE_DISPERSION_AND_COMMON_BOOK_BLOCK_DIAGNOSTIC_1",OriginalRows=rows.Length,
    MatchedFacts=facts.Count,UnmatchedWarmup=unmatched,UnknownTarget=unknown,Coverage=coverage,RegisteredVariants=variants,
    Reports=reports,CommonBookSourceHashes=hashes,CommonBookBlocks=mc,SourceSha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(),
    NewBrokerDataCollected=false,NewFundedPortfolioEvaluated=false,PolicyMonteCarlo=false,NativeCtraderMonteCarlo=false,
    WeeklyClosedCashIsNotEquity=true,IndependentConfirmation=false,ContinuousDrawdownCertified=false,Promotion=false,Orders=0,CloudActivated=false};
File.WriteAllText(Path.Combine(args[2],"result.json"),JsonSerializer.Serialize(output,new JsonSerializerOptions{WriteIndented=true})+"\n");
File.WriteAllText(Path.Combine(args[2],"trace.json"),JsonSerializer.Serialize(trace)+"\n");
Console.WriteLine("ADAPTIVE_BLOCK_SUMMARY "+JsonSerializer.Serialize(new{output.MatchedFacts,output.UnmatchedWarmup,output.UnknownTarget,output.Reports,output.CommonBookBlocks}));
record Source(long SourceRunId,bool RawReadbackMatched,int OrdersSubmitted,bool CloudActivated,Row[] Forecasts);
record Row(string Symbol,long At,long Exit,decimal ScaleBps,decimal? OutcomeBps,decimal CostBps);
record Route(string Id,string[] Peers,string[] Targets);
record Variant(string Id,int Lookback,int Mode);
record Score(string Route,string Symbol,long At,string Phase,string Rule,decimal? Pred,decimal? Probability,int Side,decimal Actual,decimal Gross,decimal Net);
