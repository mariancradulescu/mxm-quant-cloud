using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

static void Need(bool b,string msg){if(!b)throw new InvalidDataException(msg);}
const long day=86_400_000;
if(args.Length!=3)throw new ArgumentException("source surface output");
var opt=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString};
var raw=File.ReadAllBytes(args[0]);var source=JsonSerializer.Deserialize<Source>(raw,opt)!;
Need(source.Schema=="mxm-auction-inventory-v1"&&source.SourceRunId==41735441128&&source.RawReadbackMatched&&
    source.OrdersSubmitted==0&&!source.CloudActivated&&!source.IndependentConfirmation&&!source.EconomicQualification&&!source.CostsAreHistoricalBound&&source.Forecasts.Length==646,"SOURCE_IDENTITY");
var rows=source.Forecasts.OrderBy(x=>x.At).ThenBy(x=>x.Symbol,StringComparer.Ordinal).ToArray();
string[] names={"AUS200","JPN225","GER40","UK100","US500","NAS100"};
Need(rows.All(x=>names.Contains(x.Symbol)&&x.At>0&&x.Exit-x.At==7_200_000&&x.ScaleBps>0&&x.CostBps>=0&&x.Side is -1 or 1)&&
    rows.Select(x=>(x.Symbol,x.At)).Distinct().Count()==rows.Length,"SOURCE_ROWS");
var facts=rows.Select(x=>new NativeRegionalSessionFact(x.Symbol,x.At,x.Exit,x.OutcomeBps,x.ScaleBps)).ToArray();
// Self-check strict maturity and reconstruction. Future values cannot alter
// a current prediction; equal-clock records are excluded.
var test=new[]{new NativeRegionalSessionFact("A",day+1,day+2,10m,10m),new NativeRegionalSessionFact("B",day+1,day+2,-2m,10m)};
var f=NativeRegionalSessionTransmission.Predict(test,"T",day+3,new[]{"A","B"})!;
Need(f.Side==1&&f.NormalizedImpulse==.4m&&NativeRegionalSessionTransmission.Predict(test,"T",day+2,new[]{"A","B"}) is null,"CAUSAL_MATURITY");
var future=test.Append(new("A",day+3,day+4,-999m,1m)).ToArray();
Need(NativeRegionalSessionTransmission.Predict(future,"T",day+3,new[]{"A","B"})!.NormalizedImpulse==f.NormalizedImpulse,"FUTURE_MUTATION");
var rules=new[]{new Route("ASIA_EUROPE",new[]{"AUS200","JPN225"},new[]{"GER40","UK100"}),
    new Route("ASIA_US",new[]{"AUS200","JPN225"},new[]{"US500","NAS100"}),
    new Route("EUROPE_US",new[]{"GER40","UK100"},new[]{"US500","NAS100"})};
var traces=new List<object>();var scored=new List<Scored>();var coverage=new List<object>();
const long boundary=1785715200000;
foreach(var route in rules)foreach(string phase in new[]{"SELECTION","LATER"})
{
    var targets=rows.Where(x=>route.Targets.Contains(x.Symbol)&&(x.At<boundary?"SELECTION":"LATER")==phase).ToArray();
    int missing=0,zero=0,priorMissing=0,unknown=0;
    foreach(var t in targets)
    {
        var prediction=NativeRegionalSessionTransmission.Predict(facts,t.Symbol,t.At,route.Peers);
        if(prediction is null){missing++;continue;}
        if(prediction.Side==0){zero++;continue;}
        var prior=rows.Where(x=>x.Symbol==t.Symbol&&x.Exit<t.At&&x.OutcomeBps.HasValue).ToArray();
        if(prior.Length==0){priorMissing++;continue;}
        int priorSide=prior.Average(x=>x.OutcomeBps!.Value)>=0?1:-1;
        if(t.OutcomeBps is null||t.CostBps is null){unknown++;continue;}
        // All active comparators use exactly the same matched targets.
        var alternatives=new Dictionary<string,int>{{"FOLLOW",prediction.Side},{"REVERSE",-prediction.Side},
            {"ALWAYS_LONG",1},{"ALWAYS_SHORT",-1},{"CAUSAL_OWN_PRIOR_MEAN",priorSide},{"FROZEN_AIP1_SIDE",t.Side},{"CASH",0}};
        foreach(var (name,side) in alternatives)
        {
            decimal g=side*t.OutcomeBps.Value,c=side==0?0m:t.CostBps.Value;
            scored.Add(new(route.Id,phase,name,t.Symbol,t.At,t.Week,side,g,g-c,g-2*c));
        }
        traces.Add(new{Route=route.Id,Phase=phase,Target=t.Symbol,t.At,t.Exit,Prediction=prediction,PriorRows=prior.Length,
            PriorLatest=prior.Max(x=>x.Exit),TargetOutcomeBps=t.OutcomeBps,OriginalCurrentCostProxyBps=t.CostBps});
    }
    coverage.Add(new{Route=route.Id,Phase=phase,TargetRows=targets.Length,MissingPeer=missing,ZeroImpulse=zero,PriorMissing=priorMissing,UnknownTargetOutcomeOrCost=unknown});
}
var report=scored.GroupBy(x=>(x.Route,x.Phase,x.Rule)).Select(g=>new{
    g.Key.Route,g.Key.Phase,g.Key.Rule,Rows=g.Count(),Active=g.Count(x=>x.Side!=0),Days=g.Select(x=>x.At/day).Distinct().Count(),
    EqualDayGrossBps=g.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Gross)),
    EqualDayCentralNetProxyBps=g.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Net1)),
    EqualDayAdverseNetProxyBps=g.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Net2)),
    Weekly=g.GroupBy(x=>x.Week).OrderBy(x=>x.Key).Select(w=>new{Week=w.Key,Rows=w.Count(),Active=w.Count(x=>x.Side!=0),
        GrossBps=w.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Gross)),
        CentralNetProxyBps=w.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Net1)),
        AdverseNetProxyBps=w.GroupBy(x=>x.At/day).Average(d=>d.Average(x=>x.Net2))}).ToArray()}).ToArray();
var surface=JsonDocument.Parse(File.ReadAllBytes(args[1])).RootElement;
Need(surface.GetProperty("Study").GetString()=="ORIGINAL_STAGE_INTERACTION_SURFACE_1"&&!surface.GetProperty("IndependentConfirmation").GetBoolean()&&
    !surface.GetProperty("Promoted").GetBoolean()&&surface.GetProperty("Orders").GetInt32()==0,"SURFACE_IDENTITY");
// Noncompensatory research objective: cross-scenario worst closed gross/net;
// exclude any observed risk violation; separate unknown continuous risk.
// This is NOT a qualification score, native optimizer or a funded rerun.
var points=surface.GetProperty("Points").EnumerateArray().Where(x=>x.GetProperty("Coordinates").GetProperty("Window").GetString()=="Full").ToArray();
var candidates=new List<ResearchPoint>();
string[] unknownReasons={"HARD21_NOT_MET","EQUITY_PATH_UNKNOWN","CONTINUOUS_DRAWDOWN_UNCERTIFIED","INDEPENDENT_CONFIRMATION_ABSENT"};
foreach(var group in points.GroupBy(x=>x.GetProperty("Coordinates").GetProperty("Policy").GetString()!))
{
    var p=group.ToArray();Need(p.Length==3&&p.Select(x=>x.GetProperty("Coordinates").GetProperty("Scenario").GetString()).ToHashSet().SetEquals(new[]{"S0","S1","S2"}),"SCENARIO_MATCH");
    var reasons=p.SelectMany(x=>x.GetProperty("MandatoryRejections").EnumerateArray().Select(v=>v.GetString()!)).Distinct().OrderBy(x=>x).ToArray();
    decimal? Read(JsonElement x,string k){var v=x.GetProperty("Objectives").GetProperty(k);return v.ValueKind==JsonValueKind.Null?null:v.GetDecimal();}
    var gross=p.Select(x=>Read(x,"ClosedGrossEur")).ToArray();var net=p.Select(x=>Read(x,"ClosedNetEur")).ToArray();var dd=p.Select(x=>Read(x,"SampledDrawdown")).ToArray();
    bool safe=dd.All(x=>x.HasValue&&x.Value>=0m&&x.Value<.30m)&&reasons.All(unknownReasons.Contains)&&gross.All(x=>x.HasValue)&&net.All(x=>x.HasValue);
    candidates.Add(new(group.Key,safe,safe?gross.Min():null,safe?net.Min():null,safe?dd.Max():null,reasons));
}
bool Dominates(ResearchPoint a,ResearchPoint b)=>a.DiagnosticComparable&&b.DiagnosticComparable&&
    a.Rejections.SequenceEqual(b.Rejections)&&a.WorstGross>=b.WorstGross&&a.WorstNet>=b.WorstNet&&a.WorstSampledDrawdown<=b.WorstSampledDrawdown&&
    (a.WorstGross>b.WorstGross||a.WorstNet>b.WorstNet||a.WorstSampledDrawdown<b.WorstSampledDrawdown);
var frontier=candidates.Where(x=>x.DiagnosticComparable&&!candidates.Any(y=>Dominates(y,x))).Select(x=>x.Policy).ToArray();
var result=new{Study="REGIONAL_SESSION_TRANSMISSION_AND_RESEARCH_FRONTIER_1",SourceSha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(),
    SurfaceSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[1]))).ToLowerInvariant(),
    OriginalRows=rows.Length,Coverage=coverage,Reports=report,ResearchCandidates=candidates,DiagnosticFrontier=frontier,
    ClosedPriceSourceDistinctFromPreviousGrossClassifier=true,NewBrokerDataCollected=false,CloudAvailabilityNotVerified=true,
    SameActivityMatchedComparisons=true,CostProxyNotHistorical=true,NativeOptimizerExecuted=false,OriginalPortfolioRerun=false,
    NewFundedPortfolioEvaluated=false,IndependentConfirmation=false,ContinuousDrawdownCertified=false,Promotion=false,Orders=0,CloudActivated=false};
Directory.CreateDirectory(args[2]);
File.WriteAllText(Path.Combine(args[2],"regional-result.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true})+"\n");
File.WriteAllText(Path.Combine(args[2],"regional-trace.json"),JsonSerializer.Serialize(traces)+"\n");
Console.WriteLine("REGIONAL_SESSION_RESULT "+JsonSerializer.Serialize(result));
record Source(string Schema,long SourceRunId,bool RawReadbackMatched,int OrdersSubmitted,bool CloudActivated,bool IndependentConfirmation,bool EconomicQualification,bool CostsAreHistoricalBound,Row[] Forecasts);
record Row(string Symbol,long At,long Exit,int Week,int Side,decimal ScaleBps,decimal? OutcomeBps,decimal? CostBps);
record Route(string Id,string[] Peers,string[] Targets);
record Scored(string Route,string Phase,string Rule,string Symbol,long At,int Week,int Side,decimal Gross,decimal Net1,decimal Net2);
record ResearchPoint(string Policy,bool DiagnosticComparable,decimal? WorstGross,decimal? WorstNet,decimal? WorstSampledDrawdown,string[] Rejections);
