using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

static void Need(bool b,string m){if(!b)throw new InvalidDataException(m);}
if(args.Length!=2)throw new ArgumentException("source output");
var raw=File.ReadAllBytes(args[0]);
var opt=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString,PropertyNameCaseInsensitive=true};
var source=JsonSerializer.Deserialize<Source>(raw,opt)!;
Need(source.Schema=="mxm-auction-inventory-v1"&&source.SourceRunId==41735441128&&source.RawReadbackMatched&&
    source.OrdersSubmitted==0&&!source.CloudActivated&&!source.CostsAreHistoricalBound&&source.Forecasts.Length==646,"SOURCE");
var rows=source.Forecasts.OrderBy(x=>x.At).ThenBy(x=>x.Symbol,StringComparer.Ordinal).ToArray();
var terms=source.CostContexts.ToDictionary(x=>x.Symbol,StringComparer.Ordinal);
var units=source.Pilot.InstrumentAdmission.ToDictionary(x=>x.Symbol,x=>x.MinimumUnits,StringComparer.Ordinal);
var facts=rows.Select(x=>new NativeRegionalSessionFact(x.Symbol,x.At,x.Exit,x.OutcomeBps,x.ScaleBps)).ToArray();
var routes=new[]{new Route("ASIA_EUROPE",new[]{"AUS200","JPN225"},new[]{"GER40","UK100"}),
    new Route("ASIA_US",new[]{"AUS200","JPN225"},new[]{"US500","NAS100"}),
    new Route("EUROPE_US",new[]{"GER40","UK100"},new[]{"US500","NAS100"})};
var generated=new List<(string Route,RegionalMoneyOpportunity Opportunity)>();
foreach(var route in routes)foreach(var row in rows.Where(x=>route.Targets.Contains(x.Symbol)))
{
    var f=NativeRegionalSessionTransmission.Predict(facts,row.Symbol,row.At,route.Peers);
    if(f is null||f.Side==0)continue;
    var c=terms[row.Symbol];Need(c.Samples>=2&&c.CurrentFundingScheduleKnown,"TERMS");
    generated.Add((route.Id,new(route.Id+"/"+row.Symbol+"/"+row.At,row.Symbol,row.At,row.Exit,row.Week,f.Side,
        units[row.Symbol],c.MinimumNotionalEur,c.CurrentMinimumMarginEur,row.ScaleBps,row.OutcomeBps,row.FinancingScenarioCovered?row.CostBps:null)));
}
var outputs=new List<object>();var traces=new List<object>();
const long boundary=1785715200000;
foreach(string phase in new[]{"EARLIER_DEVELOPMENT","LATER_EXPOSED_DEVELOPMENT"})
foreach(string route in routes.Select(x=>x.Id).Append("JOINT"))
foreach(string rule in new[]{"FOLLOW","ALWAYS_LONG","CAUSAL_OWN_PRIOR","CASH"})
foreach(decimal stress in new[]{1m,1.5m,2m})
{
    var opportunities=generated.Where(x=>(route=="JOINT"||x.Route==route)&&
        (x.Opportunity.At<boundary?"EARLIER_DEVELOPMENT":"LATER_EXPOSED_DEVELOPMENT")==phase)
        .Select(x=>x.Opportunity).GroupBy(x=>(x.Symbol,x.At)).Select(g=>g.OrderBy(x=>x.Id,StringComparer.Ordinal).First())
        .Select(x=>rule=="ALWAYS_LONG"?x with{Side=1}:rule=="CAUSAL_OWN_PRIOR"?x with{Side=Prior(x)}:x).ToArray();
    int Prior(RegionalMoneyOpportunity x)
    {
        var past=rows.Where(r=>r.Symbol==x.Symbol&&r.Exit<x.At&&r.OutcomeBps.HasValue).ToArray();
        return past.Length==0?0:Math.Sign(past.Average(r=>r.OutcomeBps!.Value));
    }
    var selected=rule=="CASH"?Array.Empty<RegionalMoneyOpportunity>():opportunities.Where(x=>x.Side!=0).ToArray();
    var report=NativeRegionalMonetaryResearch.Project(selected,stress,.05m);
    Need(report.InitialEur==300m&&report.ProjectedCashEur==300m+report.ClosedNetEur&&
        report.ClosedGrossEur-report.ClosedCostsEur==report.ClosedNetEur,"MONEY_IDENTITY");
    outputs.Add(new{Phase=phase,Route=route,Rule=rule,CostMultiplier=stress,RangeBudgetFraction=.05m,
        Candidates=opportunities.Length,Report=report with{Episodes=Array.Empty<RegionalMoneyEpisode>()},
        Weekly=report.Episodes.GroupBy(x=>x.Week).Select(g=>new{Week=g.Key,ModeledClosedLabels=g.Count(),
            GrossEur=g.Sum(x=>x.GrossEur),CostsEur=g.Sum(x=>x.CostsEur),NetEur=g.Sum(x=>x.NetEur)}).ToArray()});
    traces.Add(new{Phase=phase,Route=route,Rule=rule,CostMultiplier=stress,Episodes=report.Episodes});
}
// Complete-state loss of this deterministic projection is reproducible from
// the same source, not a demonstration of broker acquisition or Cloud access.
var probe=generated.Where(x=>x.Route=="ASIA_US").Select(x=>x.Opportunity).ToArray();
var a=NativeRegionalMonetaryResearch.Project(probe,2m,.05m);
var b=NativeRegionalMonetaryResearch.Project(probe.Reverse(),2m,.05m);
Need(JsonSerializer.Serialize(a)==JsonSerializer.Serialize(b),"DETERMINISM");
var unknown=NativeRegionalMonetaryResearch.Project(new[]{new RegionalMoneyOpportunity("unknown","X",1,2,1,1,.1m,100m,10m,1m,null,1m)},1m,.05m);
Need(unknown.Admitted==1&&unknown.Unresolved==1&&unknown.ProjectedCashEur==300m,"UNKNOWN_OUTCOME_NOT_ZERO");
Directory.CreateDirectory(args[1]);
var result=new{Study="REGIONAL_MINIMUM_CONTRACT_CONDITIONAL_EUR_1",Revision=Environment.GetEnvironmentVariable("GITHUB_SHA"),
    SourceRun=source.SourceRunId,SourceSha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(),
    Profiles=outputs,AccountingDecimalPlaces=12,NativeGridGeneticExecuted=false,ConditionalProjectionExecuted=true,CurrentTermsProjectedBackwards=true,
    CostProxyNotHistorical=true,NotionalAndMarginNotHistorical=true,RawBidAskOrExecutableFillsAvailable=false,
    LabelHorizonNotOperationalExit=true,FloatingEquityKnown=false,ContinuousDrawdownCertified=false,
    SystemHard21Certified=false,IndependentConfirmation=false,FinalProductParityCertified=false,
    PolicyMonteCarloExecuted=false,Orders=0,CloudActivated=false,Promoted=false};
File.WriteAllText(Path.Combine(args[1],"monetary-result.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true})+"\n");
File.WriteAllText(Path.Combine(args[1],"monetary-episodes.json"),JsonSerializer.Serialize(traces)+"\n");
Console.WriteLine("CONDITIONAL_EUR_RESULT "+JsonSerializer.Serialize(result));
record Source(string Schema,long SourceRunId,bool RawReadbackMatched,int OrdersSubmitted,bool CloudActivated,bool CostsAreHistoricalBound,Row[] Forecasts,Cost[] CostContexts,Pilot Pilot);
record Row(string Symbol,long At,long Exit,int Week,int Side,decimal ScaleBps,decimal? OutcomeBps,decimal? CostBps,bool FinancingScenarioCovered);
record Cost(string Symbol,decimal MinimumNotionalEur,decimal CurrentMinimumMarginEur,int Samples,bool CurrentFundingScheduleKnown);
record Admission(string Symbol,decimal MinimumUnits);
record Pilot(Admission[] InstrumentAdmission);
record Route(string Id,string[] Peers,string[] Targets);
