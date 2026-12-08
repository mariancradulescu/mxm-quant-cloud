using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

public static class NativeMatureHeldChecks
{
    const string Study="OWNER_MATURE_HELD_MATCHED_PROPOSALS_1";
    const string Recipe="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1";
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true,
        NumberHandling=JsonNumberHandling.AllowReadingFromString,WriteIndented=true};
    sealed record ActionRow(decimal ClosedUnits,decimal ResidualUnits,string Status,NativeObservedRemainingLabel? Label);
    sealed record Review(string Source,string Policy,int Cost,string PositionIdentity,string Symbol,int Side,
        long OpenedAt,long Origin,long At,int HorizonHours,decimal OriginalUnits,decimal? MinimumUnits,decimal? UnitStep,
        decimal? EntryPrice,decimal Stop,decimal Target,decimal? CurrentExitSide,decimal?[]? ClosedBarFeatures,
        string Status,ActionRow[] Actions);
    public static void Run(Action<bool,string> check)
    {
        const long day=86400000L;
        NativeObservedRemainingLabel L(string id,long t,decimal residual,decimal net)=>
            new(id,"K","P",t-1,t,t+3600000L,residual==0?"CLOSE":"HOLD",1m-residual,residual,
                residual==0?t+1000L:null,residual==1?t+3600000L:null,0m,net,0m,net,
                residual==0?"CLOSE":"",residual==1?"HOLD":"");
        NativeMatureHeldObservation O(string id,long t,decimal net)=>new("S",id,"K",t-1,t,new[]{L(id+"C",t,0m,0m),L(id+"H",t,1m,net)});
        var a=O("A",day,2m);var b=O("B",2*day,4m);var future=O("F",3*day,999m);
        var fit=NativeMatureHeldManagement.Estimate("S","K",3*day-1,3*day,1m,1m,1m,0m,new[]{a,b,future});
        check(fit is {MatchedStates:2,Days:2,EconomicActionAuthorized:false}&&
            fit.Alternatives.Single(x=>x.Action=="HOLD").AdvantageOverClose==3m,
            "matched mature held money uses equal days and excludes future outcomes");
        check(NativeMatureHeldManagement.Estimate("S","K",3*day-1,3*day,1m,1m,1m,0m,new[]{a,b with{Labels=new[]{b.Labels[0]}}}) is null,
            "missing action is not an economic exclusion or zero");
        check(fit?.Alternatives.Single(x=>x.Action=="HOLD").BreakEvenCapitalEurPerUnitHour>3m,
            "break-even capital rate is a threshold, not an observed capital price");
    }
    public static void ReadFrozen(string root,string output)
    {
        Directory.CreateDirectory(output);
        var all=new List<(Review R,NativeMatureHeldObservation O)>();
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
        foreach(string variant in new[]{"RISK","UTILITY_RISK"})
        foreach(int cost in new[]{0,2})
        {
            string policy=model+"_"+variant;
            var rows=JsonSerializer.Deserialize<Review[]>(File.ReadAllBytes(Path.Combine(root,source+"-"+policy+"-S"+cost+".json")),Json)!;
            foreach(var r in rows.Where(x=>x.Status=="ACTION_DOMAIN_EVALUATED"))
            {
                if(r.Source!=source||r.Cost!=cost||r.Policy!=policy||r.MinimumUnits is not >0m||r.UnitStep is not >0m||
                    r.EntryPrice is not >0m||r.CurrentExitSide is not >0m||r.Origin>=r.At)
                    throw new InvalidDataException("MATURE_HELD_SOURCE_IDENTITY");
                string key=NativeActionTargets.Hash(new {Recipe,r.Symbol,r.Side,Units=r.OriginalUnits,
                    Minimum=r.MinimumUnits,Step=r.UnitStep,HorizonHours=r.HorizonHours,Cost=r.Cost});
                string id=NativeActionTargets.Hash(new{r.Source,r.Cost,r.Symbol,r.Side,r.OpenedAt,r.Origin,r.At,r.HorizonHours,
                    r.OriginalUnits,r.MinimumUnits,r.UnitStep,r.EntryPrice,r.Stop,r.Target,r.CurrentExitSide});
                var labels=r.Actions.Where(x=>x.Label is not null).Select(x=>x.Label!).OrderBy(x=>x.ResidualUnits).ToArray();
                if(labels.Any(x=>x.ComparisonKey!=key||x.PositionIdentity!=r.PositionIdentity))
                    throw new InvalidDataException("MATURE_HELD_LABEL_IDENTITY");
                all.Add((r,new(r.Source,id,key,r.Origin,r.At,labels)));
            }
        }
        string Fingerprint(NativeMatureHeldObservation o)=>JsonSerializer.Serialize(o.Labels.Select(l=>l with
            {Identity="",PositionIdentity=""}),Json);
        var unique=new List<(Review R,NativeMatureHeldObservation O)>();int conflicts=0;
        foreach(var g in all.GroupBy(x=>x.O.PhysicalIdentity))
        {
            if(g.Select(x=>Fingerprint(x.O)).Distinct(StringComparer.Ordinal).Count()!=1){conflicts++;continue;}
            unique.Add(g.First());
        }
        var banks=unique.GroupBy(x=>(x.R.Source,x.O.ComparisonKey)).ToDictionary(g=>g.Key,g=>g.Select(x=>x.O).ToArray());
        var results=unique.Select(x=>new{x.R.Source,x.R.Symbol,x.R.Cost,x.R.HorizonHours,x.R.At,x.O.PhysicalIdentity,
            x.R.OriginalUnits,Review=NativeMatureHeldManagement.Estimate(x.R.Source,x.O.ComparisonKey,x.R.Origin,x.R.At,x.R.OriginalUnits,
                x.R.MinimumUnits!.Value,x.R.UnitStep!.Value,x.O.Labels.FirstOrDefault()?.CurrentLiquidationIncrement,
                banks[(x.R.Source,x.O.ComparisonKey)])}).ToArray();
        if(results.Any(x=>x.Review is not null&&x.Review.LatestAvailableAt>=x.At))throw new InvalidDataException("MATURE_HELD_FUTURE");
        File.WriteAllText(Path.Combine(output,"proposals.json"),JsonSerializer.Serialize(results,Json));
        var summary=new{Study,SourceCommit="34aee96a0ab1fd2b1e68c821092e9903a78d0d9b",Appearances=all.Count,
            Unique=unique.Count,ConflictingIdentities=conflicts,MatchedReviews=results.Count(x=>x.Review is not null),
            ReductionReviews=results.Count(x=>x.Review?.Alternatives.Any(a=>a.Action=="REDUCE")==true),
            BySource=results.GroupBy(x=>(x.Source,x.Cost)).Select(g=>new{g.Key.Source,g.Key.Cost,Reviews=g.Count(),
                Matched=g.Count(x=>x.Review is not null),Reduction=g.Count(x=>x.Review?.Alternatives.Any(a=>a.Action=="REDUCE")==true)}),
            OriginalPoliciesReplayed=0,OriginalLabelsRegenerated=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            CapitalOpportunityPriceKnown=false,FullEconomicManagementEffectCertified=false};
        File.WriteAllText(Path.Combine(output,"summary.json"),JsonSerializer.Serialize(summary,Json));
        Console.WriteLine(JsonSerializer.Serialize(summary));
    }
}
