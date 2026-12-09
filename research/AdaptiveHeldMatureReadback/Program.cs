using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

static class Program
{
    const string Study="OWNER_ADAPTIVE_HELD_MATURE_READBACK_1";
    const string Recipe="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1";
    const string Policy="ADAPTIVE_DOMAIN_VOLUME_REGIME_COMPONENT_UTILITY_RISK";
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true,NumberHandling=JsonNumberHandling.AllowReadingFromString};
    sealed record ActionRow(decimal ClosedUnits,decimal ResidualUnits,string Status,NativeObservedRemainingLabel? Label);
    sealed record Row(string Source,string Policy,int Cost,string PositionIdentity,string Symbol,int Side,long OpenedAt,
        long Origin,long At,int HorizonHours,decimal OriginalUnits,decimal? MinimumUnits,decimal? UnitStep,
        decimal? EntryPrice,decimal Stop,decimal Target,decimal? CurrentExitSide,decimal?[]? ClosedBarFeatures,string Status,ActionRow[] Actions);
    sealed record Original(string Identity,long At,int HorizonHours,decimal ResidualUnits,string Information,
        NativeRemainingPairEstimate? Estimate,decimal? ActualAdvantage,long? ActualAvailableAt);
    sealed record Candidate(NativeRemainingPairState State,int Horizon,NativeRemainingPairFeedback? Feedback);
    sealed record Score(string Source,int Cost,int Horizon,string Information,string Action,string Id,long At,decimal? Actual,
        NativeRemainingPairEstimate? Old,NativeRemainingPairEstimate? Full,NativePooledRemainingEstimate? OriginBalanced);
    static void Need(bool b,string msg){if(!b)throw new InvalidDataException(msg);}
    static T Read<T>(string p)=>JsonSerializer.Deserialize<T>(File.ReadAllBytes(p),Json)!;
    public static int Main(string[] args)
    {
        Need(args.Length==2,"HELD_READBACK_ARGS");
        var scores=new List<Score>();int labels=0;
        foreach(string source in new[]{"CURRENT_EXPOSED","EARLIER_13W_EXPOSED"})
        foreach(int cost in new[]{0,2})
        {
            string file=Path.Combine(args[0],source+"-"+Policy+"-S"+cost);
            var rows=Read<Row[]>(file+".json");
            Need(rows.All(r=>r.Source==source&&r.Policy==Policy&&r.Cost==cost),"HELD_READBACK_BOOK_IDENTITY");
            labels+=rows.Sum(r=>r.Actions.Count(a=>a.Label?.IncrementalNet.HasValue==true));
            var original=Read<Original[]>(file+"-prequential.json").ToDictionary(x=>(x.Identity,x.Information));
            var candidates=new List<Candidate>();
            foreach(var r in rows.Where(r=>r.Status=="ACTION_DOMAIN_EVALUATED"&&r.ClosedBarFeatures is not null))
            {
                decimal span=Math.Abs(r.Target-r.Stop);
                if(span<=0m||r.CurrentExitSide is not decimal now||r.EntryPrice is not decimal entry)continue;
                string key=NativeActionTargets.Hash(new {Recipe,r.Symbol,r.Side,Units=r.OriginalUnits,
                    Minimum=r.MinimumUnits,Step=r.UnitStep,r.HorizonHours,r.Cost});
                var close=r.Actions.FirstOrDefault(x=>x.ResidualUnits==0m)?.Label;
                foreach(var alt in r.Actions.Where(x=>x.ResidualUnits>0m))
                {
                    string id=NativeActionTargets.Hash(new {r.Source,r.Policy,r.Cost,r.PositionIdentity,r.At,r.HorizonHours,alt.ResidualUnits});
                    var state=new NativeRemainingPairState(id,r.PositionIdentity,key,r.Origin,r.At,r.OriginalUnits,alt.ResidualUnits,
                        new[]{r.Side*(now-r.Stop)/span,r.Side*(now-entry)/span,(r.At-r.OpenedAt)/3600000m},r.ClosedBarFeatures!);
                    var feedback=close is not null&&alt.Label is { } label?NativeRemainingPairFeedback.FromLabels(state,close,label):null;
                    if(close is not null&&alt.Label is not null)
                        Need(close.ComparisonKey==key&&alt.Label.ComparisonKey==key,"HELD_READBACK_COMPARISON_KEY");
                    candidates.Add(new(state,r.HorizonHours,feedback));
                }
            }
            var banks=candidates.Where(x=>x.Feedback is not null).Select(x=>x.Feedback!)
                .GroupBy(x=>(x.State.ComparisonKey,x.State.AlternativeResidualUnits)).ToDictionary(g=>g.Key,g=>g.ToArray());
            Need(candidates.Select(c=>c.State.Identity).Distinct().Count()==candidates.Count,"HELD_READBACK_DUPLICATE_IDENTITY");
            foreach(var c in candidates)
            foreach(var info in new[]{NativeEconomicActionInformation.Local,NativeEconomicActionInformation.Relational})
            {
                var s=c.State;var infoName=info.ToString();
                Need(original.Remove((s.Identity,infoName),out var prior)&&prior.At==s.DecisionAt&&prior.HorizonHours==c.Horizon&&
                    prior.ResidualUnits==s.AlternativeResidualUnits&&prior.ActualAdvantage==c.Feedback?.Advantage&&
                    prior.ActualAvailableAt==c.Feedback?.AvailableAt,"HELD_READBACK_ORIGINAL_SCORE_IDENTITY");
                var bank=banks.GetValueOrDefault((s.ComparisonKey,s.AlternativeResidualUnits))??Array.Empty<NativeRemainingPairFeedback>();
                var full=NativeRemainingActionLearning.Estimate(bank,s,info);
                var pooled=NativePooledRemainingLearning.Estimate(bank.Select(x=>new NativePooledRemainingFeedback(new(source,x.State),x.AvailableAt,x.CloseNet,x.AlternativeNet)),new(source,s),info);
                Need((full is null||full.LatestAvailableAt<s.DecisionAt)&&(pooled is null||pooled.LatestAvailableAt<s.DecisionAt),"HELD_READBACK_CAUSALITY");
                scores.Add(new(source,cost,c.Horizon,infoName,s.AlternativeResidualUnits==s.OriginalUnits?"HOLD":"REDUCE",
                    s.Identity,s.DecisionAt,c.Feedback?.Advantage,prior!.Estimate,full,pooled));
            }
            Need(original.Count==0,"HELD_READBACK_UNUSED_ORIGINAL_SCORE");
        }
        Need(labels==1582,"HELD_READBACK_LABEL_COUNT");
        object Metrics(IEnumerable<Score> input)
        {
            var a=input.ToArray();
            var common=a.Where(x=>x.Actual.HasValue&&x.Old is not null&&x.Full is not null&&x.OriginBalanced is not null).ToArray();
            decimal Sq(decimal x)=>x*x;
            decimal? Mse(Func<Score,decimal> p)=>common.Length==0?null:common.Average(x=>Sq(p(x)-x.Actual!.Value));
            return new{Rows=a.Length,Known=a.Count(x=>x.Actual.HasValue),OriginalForecasts=a.Count(x=>x.Old is not null),
                FullCompatibleForecasts=a.Count(x=>x.Full is not null),OriginBalancedForecasts=a.Count(x=>x.OriginBalanced is not null),
                NewlySupported=a.Count(x=>x.Old is null&&x.Full is not null),LostSupport=a.Count(x=>x.Old is not null&&x.Full is null),
                CommonScored=common.Length,OriginalPriorMse=Mse(x=>x.Old!.MatchedPrior.MeanAdvantage),
                FullPriorMse=Mse(x=>x.Full!.MatchedPrior.MeanAdvantage),OriginBalancedPriorMse=Mse(x=>x.OriginBalanced!.Prior.Advantage),
                OriginalContextMse=Mse(x=>x.Old!.Contextual.MeanAdvantage),FullContextMse=Mse(x=>x.Full!.Contextual.MeanAdvantage),
                OriginBalancedContextMse=Mse(x=>x.OriginBalanced!.Context.Advantage),
                ChangedFullSign=common.Count(x=>(x.Old!.Contextual.MeanAdvantage>0m)!=(x.Full!.Contextual.MeanAdvantage>0m)),
                ChangedOriginBalancedSign=common.Count(x=>(x.Old!.Contextual.MeanAdvantage>0m)!=(x.OriginBalanced!.Context.Advantage>0m))};
        }
        Directory.CreateDirectory(args[1]);
        var result=new{Study,OriginalLabels=labels,Overall=Metrics(scores),
            ByAction=scores.GroupBy(x=>(x.Source,x.Cost,x.Horizon,x.Information,x.Action)).Select(g=>new{g.Key.Source,g.Key.Cost,g.Key.Horizon,g.Key.Information,g.Key.Action,Results=Metrics(g)}),
            OriginalLabelsRegenerated=0,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            CapitalOpportunityPriceKnown=false,PortfolioEvaluated=false,IndependentConfirmation=false};
        File.WriteAllBytes(Path.Combine(args[1],"summary.json"),JsonSerializer.SerializeToUtf8Bytes(result,Json));
        Console.WriteLine("ADAPTIVE_HELD_MATURE_READBACK "+JsonSerializer.Serialize(new{result.OriginalLabels,result.Overall}));
        return 0;
    }
}
