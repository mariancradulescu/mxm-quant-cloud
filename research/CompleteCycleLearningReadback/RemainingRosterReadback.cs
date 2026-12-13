using Mxm.Core;
using System.Security.Cryptography;
using System.Text.Json;

static partial class Program
{
    const string RRecipe="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1";
    sealed record RRAction(decimal ClosedUnits,decimal ResidualUnits,string Status,NativeObservedRemainingLabel? Label);
    sealed record RRRow(string Source,string Policy,int Cost,string PositionIdentity,string Symbol,int Side,
        long OpenedAt,long Origin,long At,int HorizonHours,decimal OriginalUnits,decimal? MinimumUnits,decimal? UnitStep,
        decimal? EntryPrice,decimal Stop,decimal Target,decimal? CurrentExitSide,decimal?[]? ClosedBarFeatures,
        string Status,RRAction[] Actions);
    sealed record RRResult(string Source,int Cost,string PositionIdentity,string Symbol,long Origin,long At,string Information,
        bool HasReduce,bool Supported,bool ActualComplete,int Origins,int Days,long? LatestAvailableAt,
        decimal? FullPriorResidual,decimal? BinaryPriorResidual,decimal? FullContextResidual,decimal? BinaryContextResidual,
        decimal? ActualFullPriorMinusClose,decimal? ActualBinaryPriorMinusClose,
        decimal? ActualFullContextMinusClose,decimal? ActualBinaryContextMinusClose);
    static string RRKey(RRRow r)=>NativeActionTargets.Hash(new {Recipe=RRecipe,r.Symbol,r.Side,Units=r.OriginalUnits,
        Minimum=r.MinimumUnits,Step=r.UnitStep,HorizonHours=r.HorizonHours,r.Cost});
    static bool RRDomain(RRRow r)
    {
        if(r.Status!="ACTION_DOMAIN_EVALUATED")return false;
        Need(r.Side is 1 or -1&&r.Origin<r.At&&r.OpenedAt<r.At&&r.MinimumUnits is >0m&&
            r.UnitStep is >0m&&r.OriginalUnits>=r.MinimumUnits.Value,"ROSTER_DOMAIN_IDENTITY");
        decimal min=r.MinimumUnits.Value,step=r.UnitStep.Value;
        var expected=new HashSet<decimal>{0m,r.OriginalUnits};
        for(decimal c=decimal.Ceiling(min/step)*step;r.OriginalUnits-c>=min;c+=step)
            expected.Add(r.OriginalUnits-c);
        Need(r.Actions.Length==expected.Count&&expected.SetEquals(r.Actions.Select(a=>a.ResidualUnits))&&
            r.Actions.All(a=>a.ResidualUnits+a.ClosedUnits==r.OriginalUnits),"ROSTER_LEGAL_VOLUME_SET");
        return r.EntryPrice.HasValue&&r.CurrentExitSide.HasValue&&r.ClosedBarFeatures is not null&&r.Target!=r.Stop;
    }
    static NativeRemainingPairState RRState(RRRow r,decimal residual)
    {
        decimal span=Math.Abs(r.Target-r.Stop);
        return new(NativeActionTargets.Hash(new {r.Source,r.Policy,r.Cost,r.PositionIdentity,r.At,r.HorizonHours,residual}),
            r.PositionIdentity,RRKey(r),r.Origin,r.At,r.OriginalUnits,residual,
            new[]{r.Side*(r.CurrentExitSide!.Value-r.Stop)/span,r.Side*(r.CurrentExitSide.Value-r.EntryPrice!.Value)/span,
                (r.At-r.OpenedAt)/3600000m},r.ClosedBarFeatures!);
    }
    static Dictionary<decimal,NativeObservedRemainingLabel>? RRComplete(RRRow r)
    {
        var labels=new Dictionary<decimal,NativeObservedRemainingLabel>();
        foreach(var a in r.Actions)
        {
            if(a.Label is not {} l||l.IncrementalNet is null)return null;
            Need(l.PositionIdentity==r.PositionIdentity&&l.ComparisonKey==RRKey(r)&&l.Origin==r.Origin&&
                l.DecisionAt==r.At&&l.AvailableAt>r.At&&l.ResidualUnits==a.ResidualUnits&&l.ClosedUnits==a.ClosedUnits&&
                l.Action==(a.ResidualUnits==0m?"CLOSE":a.ClosedUnits==0m?"HOLD":"REDUCE"),"ROSTER_LABEL_IDENTITY");
            labels.Add(a.ResidualUnits,l);
        }
        return labels;
    }
    static decimal RRSelect(Dictionary<decimal,decimal> values,decimal units,bool binary)=>
        values.Where(k=>!binary||k.Key==0m||k.Key==units).OrderByDescending(k=>k.Value).ThenBy(k=>k.Key).First().Key;
    static int RemainingRosterReadback(string root,string output)
    {
        Directory.CreateDirectory(output);
        using var source=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"summary.json")));
        var s=source.RootElement;
        Need(s.GetProperty("Study").GetString()=="OWNER_NATIVE_ADAPTIVE_FUNDED_REMAINING_LABELS_1"&&
            s.GetProperty("FrozenCommit").GetString()=="1b15c61045d54656821fd8f8b1a9bf2f61329d9d"&&
            s.GetProperty("OriginalPoliciesReplayed").GetInt32()==0&&s.GetProperty("Orders").GetInt32()==0&&
            !s.GetProperty("CloudActivated").GetBoolean(),"ROSTER_ORIGINAL_SCOPE");
        var reports=new List<object>();var results=new List<RRResult>();var hashes=new Dictionary<string,string>();
        int totalReduce=0;
        foreach(var book in s.GetProperty("Books").EnumerateArray())
        {
            string file=book.GetProperty("RowFile").GetString()!;
            Need(Path.GetFileName(file)==file&&!hashes.ContainsKey(file),"ROSTER_SOURCE_MEMBER");
            byte[] raw=File.ReadAllBytes(Path.Combine(root,file));hashes.Add(file,Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant());
            var rows=JsonSerializer.Deserialize<RRRow[]>(raw,J)!;
            Need(rows.Length==book.GetProperty("DiagnosticHorizonRows").GetInt32()&&
                rows.All(r=>r.Source==book.GetProperty("Source").GetString()&&r.Policy==book.GetProperty("Policy").GetString()&&
                    r.Cost==book.GetProperty("Cost").GetInt32())&&
                rows.Select(r=>(r.PositionIdentity,r.At,r.HorizonHours)).Distinct().Count()==rows.Length,"ROSTER_ORIGINAL_ROWS");
            int reduce=rows.Count(r=>r.Actions.Any(a=>a.ClosedUnits>0m&&a.ResidualUnits>0m));
            Need(reduce==book.GetProperty("ContractReductionVolumeRows").GetInt32(),"ROSTER_REDUCTION_COUNT");
            totalReduce+=reduce;
            var domains=rows.Where(RRDomain).ToArray();
            // The complete joint outcome roster is required only in the matured
            // training bank; a query is forecast even if its own outcome is absent.
            var bank=domains.Select(r=>(Row:r,Labels:RRComplete(r))).Where(x=>x.Labels is not null)
                .GroupBy(x=>RRKey(x.Row)).ToDictionary(g=>g.Key,g=>g.ToArray());
            var local=new List<RRResult>();
            foreach(var q in domains.OrderBy(x=>x.At).ThenBy(x=>x.PositionIdentity,StringComparer.Ordinal).ThenBy(x=>x.HorizonHours))
            {
                bool hasReduce=q.Actions.Any(a=>a.ClosedUnits>0m&&a.ResidualUnits>0m);
                var compatible=bank.GetValueOrDefault(RRKey(q))?.Where(x=>x.Row.Origin<q.Origin&&
                    x.Row.PositionIdentity!=q.PositionIdentity&&x.Labels!.Values.All(l=>l.AvailableAt<q.At)).ToArray();
                foreach(var mode in new[]{NativeEconomicActionInformation.Prior,NativeEconomicActionInformation.Local,NativeEconomicActionInformation.Relational})
                {
                    var prior=new Dictionary<decimal,decimal>{{0m,0m}};
                    var context=new Dictionary<decimal,decimal>{{0m,0m}};
                    NativeRemainingPairEstimate? support=null;
                    bool supported=compatible is not null;
                    foreach(var action in q.Actions.Where(a=>a.ResidualUnits>0m))
                    {
                        if(!supported)break;
                        var feedback=compatible!.Select(x=>
                        {
                            var labels=x.Labels!;
                            var pair=NativeRemainingPairFeedback.FromLabels(RRState(x.Row,action.ResidualUnits),
                                labels[0m],labels[action.ResidualUnits]);
                            // All alternatives inherit the later availability
                            // of the complete roster; never change originals.
                            return pair is null?null:pair with {AvailableAt=labels.Values.Max(l=>l.AvailableAt)};
                        }).ToArray();
                        Need(feedback.All(x=>x is not null),"ROSTER_MATURE_PAIRED_LABEL");
                        var estimate=NativeRemainingActionLearning.Estimate(feedback.OfType<NativeRemainingPairFeedback>(),
                            RRState(q,action.ResidualUnits),mode);
                        if(estimate is null){supported=false;break;}
                        Need(estimate.LatestAvailableAt<q.At,"ROSTER_STRICT_CAUSALITY");
                        if(support is not null)Need(estimate.Rows==support.Rows&&estimate.DistinctOrigins==support.DistinctOrigins&&
                            estimate.Days==support.Days&&estimate.LatestAvailableAt==support.LatestAvailableAt,"ROSTER_MATCHED_SUPPORT");
                        support=estimate;prior.Add(action.ResidualUnits,estimate.MatchedPrior.MeanAdvantage);
                        context.Add(action.ResidualUnits,estimate.Contextual.MeanAdvantage);
                    }
                    // No outcome from the current row participates in selection.
                    decimal? fp=null,bp=null,fc=null,bc=null;
                    if(supported&&support is not null)
                    {
                        fp=RRSelect(prior,q.OriginalUnits,false);bp=RRSelect(prior,q.OriginalUnits,true);
                        fc=RRSelect(context,q.OriginalUnits,false);bc=RRSelect(context,q.OriginalUnits,true);
                    }
                    var actual=RRComplete(q);
                    decimal? Outcome(decimal? v)=>v.HasValue&&actual is not null?actual[v.Value].IncrementalNet!.Value-
                        actual[0m].IncrementalNet!.Value:null;
                    local.Add(new(q.Source,q.Cost,q.PositionIdentity,q.Symbol,q.Origin,q.At,mode.ToString(),hasReduce,
                        fp.HasValue,actual is not null,fp.HasValue?support!.DistinctOrigins:0,fp.HasValue?support!.Days:0,
                        fp.HasValue?support!.LatestAvailableAt:null,fp,bp,fc,bc,Outcome(fp),Outcome(bp),Outcome(fc),Outcome(bc)));
                }
            }
            results.AddRange(local);
            reports.Add(new{Source=book.GetProperty("Source").GetString(),Cost=book.GetProperty("Cost").GetInt32(),
                SourceRows=rows.Length,DomainRows=domains.Length,ReduceDomainRows=reduce,
                CompleteRosterFeedback=bank.Values.Sum(x=>x.Length),Metrics=local.GroupBy(x=>(x.Information,x.HasReduce))
                    .Select(g=>RRMetrics(g)).ToArray()});
        }
        Need(reports.Count==4,"ROSTER_FOUR_ORIGINAL_BOOKS");
        File.WriteAllBytes(Path.Combine(output,"forecasts.json"),JsonSerializer.SerializeToUtf8Bytes(results,J));
        var summary=new{Study="OWNER_MATCHED_NATIVE_REMAINING_ROSTER_1",OriginalArtifact=16207785962,
            SourceMembersSha256=hashes,ReduceDomainRows=totalReduce,Reports=reports,
            All=results.GroupBy(x=>(x.Information,x.HasReduce)).Select(g=>RRMetrics(g)).ToArray(),
            NativePairEstimatorConsumed=true,AllActionsSameMaturePhysicalRoster=true,SamePositionExcludedFromTraining=true,
            ConditionalIsolatedLabelsOnly=true,CapitalOpportunityPriced=false,CommonCorrelationBoundCertified=false,
            NewPortfolioExecuted=false,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=false,ManagementQualified=false};
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(summary,J));
        Console.WriteLine(JsonSerializer.Serialize(summary,J));return 0;
    }
    static object RRMetrics(IEnumerable<RRResult> source)
    {
        var a=source.ToArray();var paired=a.Where(x=>x.Supported&&x.ActualComplete).ToArray();
        decimal? Mean(Func<RRResult,decimal> f)=>paired.Length==0?null:
            paired.GroupBy(x=>x.Origin/Day).Average(d=>d.GroupBy(x=>x.Origin).Average(o=>o.Average(f)));
        return new{Information=a[0].Information,a[0].HasReduce,Rows=a.Length,Supported=a.Count(x=>x.Supported),
            Comparable=paired.Length,OriginDays=paired.Select(x=>x.Origin/Day).Distinct().Count(),
            FullPriorVsBinaryChanges=paired.Count(x=>x.FullPriorResidual!=x.BinaryPriorResidual),
            FullContextVsBinaryChanges=paired.Count(x=>x.FullContextResidual!=x.BinaryContextResidual),
            MeanFullPriorMinusClose=Mean(x=>x.ActualFullPriorMinusClose!.Value),
            MeanBinaryPriorMinusClose=Mean(x=>x.ActualBinaryPriorMinusClose!.Value),
            MeanFullPriorMinusBinary=Mean(x=>x.ActualFullPriorMinusClose!.Value-x.ActualBinaryPriorMinusClose!.Value),
            MeanFullContextMinusClose=Mean(x=>x.ActualFullContextMinusClose!.Value),
            MeanFullContextMinusBinary=Mean(x=>x.ActualFullContextMinusClose!.Value-x.ActualBinaryContextMinusClose!.Value)};
    }
}
