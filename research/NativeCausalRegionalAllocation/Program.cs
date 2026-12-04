using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;
static void Need(bool b,string m){if(!b)throw new InvalidDataException(m);}
if(args.Length!=3)throw new ArgumentException("source preserved-control output");
var raw=File.ReadAllBytes(args[0]);
var opt=new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString,PropertyNameCaseInsensitive=true};
var source=JsonSerializer.Deserialize<Source>(raw,opt)!;
Need(source.Schema=="mxm-auction-inventory-v1"&&source.SourceRunId==41735441128&&source.RawReadbackMatched&&source.OrdersSubmitted==0&&!source.CloudActivated&&!source.CostsAreHistoricalBound&&source.Forecasts.Length==646,"SOURCE");
string hash=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant();
var controlRaw=File.ReadAllBytes(args[1]);using var control=JsonDocument.Parse(controlRaw);
Need(control.RootElement.GetProperty("Study").GetString()=="REGIONAL_MINIMUM_CONTRACT_CONDITIONAL_EUR_1"&&control.RootElement.GetProperty("SourceSha256").GetString()==hash,"PRESERVED_CONTROL");
var rows=source.Forecasts.OrderBy(x=>x.At).ThenBy(x=>x.Symbol,StringComparer.Ordinal).ToArray();
var terms=source.CostContexts.ToDictionary(x=>x.Symbol,StringComparer.Ordinal);
var units=source.Pilot.InstrumentAdmission.ToDictionary(x=>x.Symbol,x=>x.MinimumUnits,StringComparer.Ordinal);
var facts=rows.Select(x=>new NativeRegionalSessionFact(x.Symbol,x.At,x.Exit,x.OutcomeBps,x.ScaleBps)).ToArray();
var routes=new[]{new Route("ASIA_EUROPE",new[]{"AUS200","JPN225"},new[]{"GER40","UK100"}),new Route("ASIA_US",new[]{"AUS200","JPN225"},new[]{"US500","NAS100"}),new Route("EUROPE_US",new[]{"GER40","UK100"},new[]{"US500","NAS100"})};
var candidates=new List<NativeRegionalMoneyCandidate>();
foreach(var route in routes)foreach(var row in rows.Where(x=>route.Targets.Contains(x.Symbol)))
{
    var f=NativeRegionalSessionTransmission.Predict(facts,row.Symbol,row.At,route.Peers);
    if(f is null||f.Side==0)continue;
    var c=terms[row.Symbol];Need(c.Samples>=2&&c.CurrentFundingScheduleKnown,"TERMS");
    candidates.Add(new(route.Id,new(route.Id+"/"+row.Symbol+"/"+row.At,row.Symbol,row.At,row.Exit,row.Week,f.Side,
        units[row.Symbol],c.MinimumNotionalEur,c.CurrentMinimumMarginEur,row.ScaleBps,row.OutcomeBps,row.FinancingScenarioCovered?row.CostBps:null)));
}
const long boundary=1785715200000;var reports=new List<object>();var traces=new List<object>();
foreach(string phase in new[]{"EARLIER_DEVELOPMENT","LATER_EXPOSED_DEVELOPMENT"})
foreach(decimal stress in new[]{1m,1.5m,2m})
{
    var queries=candidates.Where(x=>(x.Opportunity.At<boundary?"EARLIER_DEVELOPMENT":"LATER_EXPOSED_DEVELOPMENT")==phase).ToArray();
    var choices=queries.Select(x=>NativeCausalRegionalAllocation.Assess(x,candidates,stress)).ToArray();
    var choiceById=choices.ToDictionary(x=>x.OpportunityId,StringComparer.Ordinal);
    var selected=queries.Where(x=>choiceById[x.Opportunity.Id].Eligible)
        .GroupBy(x=>(x.Opportunity.Symbol,x.Opportunity.At)).Select(g=>g.OrderByDescending(x=>choiceById[x.Opportunity.Id].ExpectedNetBps)
            .ThenBy(x=>x.Route,StringComparer.Ordinal).First().Opportunity).ToArray();
    var projected=NativeRegionalMonetaryResearch.Project(selected,stress,.05m);
    var benchmark=control.RootElement.GetProperty("Profiles").EnumerateArray().Single(p=>
        p.GetProperty("Phase").GetString()==phase&&p.GetProperty("Route").GetString()=="JOINT"&&
        p.GetProperty("Rule").GetString()=="FOLLOW"&&p.GetProperty("CostMultiplier").GetDecimal()==stress);
    reports.Add(new{Phase=phase,CostMultiplier=stress,CandidateRows=queries.Length,EligibleBeforeDedup=choices.Count(x=>x.Eligible),
        Report=projected with{Episodes=Array.Empty<RegionalMoneyEpisode>()},
        PreservedFixedControl=benchmark.Clone(),DeltaClosedGrossEur=projected.ClosedGrossEur-benchmark.GetProperty("Report").GetProperty("ClosedGrossEur").GetDecimal(),
        DeltaClosedNetEur=projected.ClosedNetEur-benchmark.GetProperty("Report").GetProperty("ClosedNetEur").GetDecimal(),
        Weekly=projected.Episodes.GroupBy(x=>x.Week).Select(g=>new{Week=g.Key,ModeledClosedLabels=g.Count(),NetEur=g.Sum(x=>x.NetEur)}).ToArray()});
    traces.Add(new{Phase=phase,CostMultiplier=stress,Decisions=choices,Episodes=projected.Episodes});
}
// Current/future target labels cannot enter the current allocation estimator.
var q=candidates.OrderByDescending(x=>x.Opportunity.At).First();
var reference=NativeCausalRegionalAllocation.Assess(q,candidates,2m);
var poison=candidates.Select(x=>x.Opportunity.Through>=q.Opportunity.At?x with{Opportunity=x.Opportunity with{PriceOutcomeBps=99999m}}:x);
Need(reference==NativeCausalRegionalAllocation.Assess(q,poison,2m),"FUTURE_LABEL_EXCLUSION");
Need(reference==NativeCausalRegionalAllocation.Assess(q,candidates.AsEnumerable().Reverse(),2m),"STATELESS_ORDER_PARITY");
Directory.CreateDirectory(args[2]);
var result=new{Study="REGIONAL_CAUSAL_SHARED_ALLOCATION_EUR_1",Revision=Environment.GetEnvironmentVariable("GITHUB_SHA"),SourceSha256=hash,
    PreservedControlSha256=Convert.ToHexString(SHA256.HashData(controlRaw)).ToLowerInvariant(),Reports=reports,
    ExposedDevelopment=true,UsesMaturedCounterfactualPriceLabels=true,CounterfactualBrokerFillsClaimed=false,
    CurrentTermsProjectedBackwards=true,FloatingEquityKnown=false,OwnerRiskCertified=false,SystemHard21Certified=false,
    IndependentConfirmation=false,NativeCliOptimizationExecuted=false,OriginalControlRerun=false,
    Orders=0,CloudActivated=false,Promoted=false};
File.WriteAllText(Path.Combine(args[2],"adaptive-monetary-result.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true})+"\n");
File.WriteAllText(Path.Combine(args[2],"adaptive-monetary-trace.json"),JsonSerializer.Serialize(traces)+"\n");
Console.WriteLine("ADAPTIVE_CONDITIONAL_EUR_RESULT "+JsonSerializer.Serialize(result));
record Source(string Schema,long SourceRunId,bool RawReadbackMatched,int OrdersSubmitted,bool CloudActivated,bool CostsAreHistoricalBound,Row[] Forecasts,Cost[] CostContexts,Pilot Pilot);
record Row(string Symbol,long At,long Exit,int Week,int Side,decimal ScaleBps,decimal? OutcomeBps,decimal? CostBps,bool FinancingScenarioCovered);
record Cost(string Symbol,decimal MinimumNotionalEur,decimal CurrentMinimumMarginEur,int Samples,bool CurrentFundingScheduleKnown);
record Admission(string Symbol,decimal MinimumUnits);
record Pilot(Admission[] InstrumentAdmission);
record Route(string Id,string[] Peers,string[] Targets);
