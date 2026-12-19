using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

internal static class RelationalAdaptiveValue
{
    const string Study="OWNER_CAUSAL_INFORMATION_VALUE_1";
    sealed record Series(string Symbol,string Timeframe,NativeClosedMarketBar[] Bars);
    sealed record Input(string Study,long From,long End,Series[] Series);
    public static int Run(string path,string output,bool marginalDiagnostic=false)
    {
        byte[] raw=File.ReadAllBytes(path);
        var input=JsonSerializer.Deserialize<Input>(raw,new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString})!;
        string[] names={"QQQ.US","SPY.US","US500","NAS100","US2000"};
        if(input.Study!="OWNER_RELATIONAL_FORWARD_LIFETIME_1"||input.End<=input.From||input.Series.Length!=10||
            !input.Series.Select(s=>(s.Symbol,s.Timeframe)).ToHashSet().SetEquals(names.SelectMany(s=>new[]{"M15","H1"}.Select(tf=>(s,tf)))))
            throw new InvalidDataException("ADAPTIVE_INFORMATION_AUTHENTIC_SCOPE");
        foreach(var s in input.Series)
        {
            long width=s.Timeframe=="M15"?900_000L:3_600_000L;
            if(s.Bars.Any(b=>b.CloseAt-b.OpenAt!=width||b.OpenAt<input.From||b.CloseAt>input.End||b.Low<=0m||
                b.Low>Math.Min(b.Open,b.Close)||b.High<Math.Max(b.Open,b.Close))||
                s.Bars.Zip(s.Bars.Skip(1)).Any(p=>p.First.CloseAt>p.Second.OpenAt))
                throw new InvalidDataException("ADAPTIVE_INFORMATION_CLOSED_CANONICAL_BARS");
        }
        var results=new List<object>();var waiting=new List<object>();
        using var originFile=File.Create(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!,"information-origin-observations.jsonl.gz"));
        using var originZip=new System.IO.Compression.GZipStream(originFile,System.IO.Compression.CompressionLevel.Fastest);
        using var origins=new StreamWriter(originZip);
        foreach(string tf in new[]{"M15","H1"})foreach(string target in names.Skip(2))foreach(string leader in names.Take(2))
        foreach(int horizon in new[]{1,2,4,8})
        {
            long width=tf=="M15"?900_000L:3_600_000L;
            var local=input.Series.Single(s=>s.Symbol==target&&s.Timeframe==tf).Bars;
            var peer=input.Series.Single(s=>s.Symbol==leader&&s.Timeframe==tf).Bars.ToDictionary(b=>b.CloseAt);
            string domain=target+"/"+leader+"/"+tf+"/"+horizon;
            var labels=new List<NativeRelationalRewardLabel>();var delays=new Dictionary<string,decimal>();
            int currentGaps=0,futurePathCensored=0,missingPeer=0,zeroRange=0;
            for(int i=1;i+horizon<local.Length;i++)
            {
                var b=local[i];
                if(local[i-1].CloseAt!=b.OpenAt){currentGaps++;continue;}
                if(!peer.TryGetValue(b.CloseAt,out var p)){missingPeer++;continue;}
                if(local[i+horizon].CloseAt-b.CloseAt!=horizon*width||
                    Enumerable.Range(i+1,horizon).Any(k=>local[k-1].CloseAt!=local[k].OpenAt)){futurePathCensored++;continue;}
                decimal range=Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-local[i-1].Close),Math.Abs(b.Low-local[i-1].Close)));
                if(range<=0m||p.High<=p.Low){zeroRange++;continue;}
                string id=domain+"/"+b.CloseAt;
                labels.Add(new(id,domain,b.CloseAt+1,local[i+horizon].CloseAt+1,horizon*width,0,
                    (b.Close-b.Open)/range,(p.Close-p.Open)/(p.High-p.Low),(local[i+horizon].Close-local[i].Close)/range));
                if(horizon>1)delays[id]=(local[i+horizon].Close-local[i+1].Close)/range;
            }
            var fits=new Dictionary<(long,bool),NativeRelationalRewardForecast?>();
            var observations=new List<NativeMatchedInformationObservation>();
            foreach(var row in labels)
            {
                long cutoff=row.At/86_400_000L*86_400_000L;
                NativeRelationalRewardForecast? Fit(bool relational)
                {
                    if(!fits.TryGetValue((cutoff,relational),out var f))
                    {f=NativeRelationalForwardReward.Predict(labels,new(domain,cutoff,horizon*width,0,0m,0m,relational));fits.Add((cutoff,relational),f);}
                    return f is null?null:NativeRelationalForwardReward.WithFeatures(f,row.LocalImpulse,row.LeaderImpulse);
                }
                var direct=Fit(false);var relational=Fit(true);if(direct is null||relational is null)continue;
                string context=Math.Sign(row.LocalImpulse)*Math.Sign(row.LeaderImpulse)>0?"ALIGNED":"DIVERGENT_OR_ZERO";
                var observation=new NativeMatchedInformationObservation(row.Id,domain,context,row.At,row.AvailableAt,
                    new[]{new NativeInformationPrediction("LOCAL",direct.Mean),new NativeInformationPrediction("RELATIONAL",relational.Mean),
                        new NativeInformationPrediction("LOCAL_CONTINUATION",row.LocalImpulse),new NativeInformationPrediction("LOCAL_REVERSAL",-row.LocalImpulse),
                        new NativeInformationPrediction("LEADER_DIVERGENCE",row.LeaderImpulse-row.LocalImpulse)},row.Reward);
                observations.Add(observation);
                origins.WriteLine(JsonSerializer.Serialize(new{Observation=observation,LocalTrainingMaturity=direct.LatestAvailableAt,
                    RelationalTrainingMaturity=relational.LatestAvailableAt,DelayedPriceReward=delays.TryGetValue(row.Id,out var delayed)?(decimal?)delayed:null,
                    OutcomeAvailableOnlyAt=row.AvailableAt,ExecutedFillCertified=false}));
            }
            foreach(string family in new[]{"INFORMATION","MECHANISM"})foreach(bool regime in new[]{false,true})
            foreach(int lookback in new[]{0,14})
            {
                string[] candidates=family=="INFORMATION"?new[]{"LOCAL","RELATIONAL"}:
                    new[]{"LOCAL","LOCAL_CONTINUATION","LOCAL_REVERSAL","LEADER_DIVERGENCE"};
                int count=0,supported=0,changed=0;decimal signed=0m,baseline=0m,mae=0m;long latest=0;
                var selectedCounts=new Dictionary<string,int>(StringComparer.Ordinal);
                var daily=new Dictionary<long,(int Count,decimal Selected,decimal Baseline)>();
                foreach(var row in observations)
                {
                    var query=new NativeInformationValueQuery(domain,regime?row.Context:null,row.At,candidates,LookbackDays:lookback);
                    var choice=marginalDiagnostic?Mxm.PathResearch.MarginalInformationDiagnostic.EvaluateLeaveOneDayOut(observations,query).Choice:NativeCausalInformationValue.Select(observations,query);
                    if(choice.LatestAvailableAt>=row.At)throw new InvalidDataException("ADAPTIVE_INFORMATION_SELECTION_FUTURE");
                    var selected=row.Predictions.Single(p=>p.Id==choice.Selected);var control=row.Predictions.Single(p=>p.Id=="LOCAL");
                    decimal value=Math.Sign(selected.Mean)*row.PriceReward,baseValue=Math.Sign(control.Mean)*row.PriceReward;
                    count++;if(choice.Values.Length>0)supported++;if(choice.Selected!="LOCAL")changed++;
                    signed+=value;baseline+=baseValue;mae+=Math.Abs(selected.Mean-row.PriceReward);
                    latest=Math.Max(latest,choice.LatestAvailableAt??0);selectedCounts[choice.Selected]=selectedCounts.GetValueOrDefault(choice.Selected)+1;
                    long day=row.At/86_400_000L*86_400_000L;daily.TryGetValue(day,out var d);daily[day]=(d.Count+1,d.Selected+value,d.Baseline+baseValue);
                }
                results.Add(new{Target=target,Leader=leader,Timeframe=tf,HorizonBars=horizon,Family=family,RegimeConditioned=regime,LookbackDays=lookback,
                    Scored=count,Supported=supported,Changed=changed,SelectedCounts=selectedCounts,LatestSelectionMaturity=latest,
                    SourceOriginCandidates=Math.Max(0,local.Length-1),IncompleteTerminalHorizon=Math.Min(horizon,Math.Max(0,local.Length-1)),
                    CurrentGaps=currentGaps,FuturePathCensored=futurePathCensored,MissingPeer=missingPeer,ZeroRange=zeroRange,
                    CompletePricePathsAreScoringConditionOnly=true,
                    MeanSignedPriceReward=count==0?(decimal?)null:signed/count,MatchedLocalPriceReward=count==0?(decimal?)null:baseline/count,
                    MeanAbsoluteError=count==0||family!="INFORMATION"?(decimal?)null:mae/count,
                    MechanismAlternativesAreDirectionalScores=family=="MECHANISM",
                    Daily=daily.OrderBy(x=>x.Key).Select(x=>new{OriginDay=x.Key,Scored=x.Value.Count,
                        SelectedPriceReward=x.Value.Selected/x.Value.Count,LocalPriceReward=x.Value.Baseline/x.Value.Count}).ToArray()});
            }
            if(horizon>1)foreach(string model in new[]{"LOCAL","RELATIONAL"})
            {
                var pairs=observations.Where(r=>delays.ContainsKey(r.Id)).ToArray();
                decimal immediate=pairs.Sum(r=>Math.Sign(r.Predictions.Single(p=>p.Id==model).Mean)*r.PriceReward);
                decimal delayed=pairs.Sum(r=>Math.Sign(r.Predictions.Single(p=>p.Id==model).Mean)*delays[r.Id]);
                waiting.Add(new{Target=target,Leader=leader,Timeframe=tf,HorizonBars=horizon,Model=model,Scored=pairs.Length,
                    ImmediatePriceReward=pairs.Length==0?(decimal?)null:immediate/pairs.Length,
                    DelayedPriceReward=pairs.Length==0?(decimal?)null:delayed/pairs.Length,
                    WaitingPriceDifference=pairs.Length==0?(decimal?)null:(delayed-immediate)/pairs.Length,
                    SameOrigin=true,SameFrozenInitialForecast=true,ForecastRefittedAtDelayedEntry=false,
                    EntryDelayBars=1,MonetaryFeasibilityVerified=false,ExecutedFillCertified=false});
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=marginalDiagnostic?"OWNER_CAUSAL_INFORMATION_MARGINAL_DIAGNOSTIC_1":Study,SourceSha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(),
            input.From,input.End,Results=results,WaitingPairs=waiting,HistoricalAsPresent=true,SelectionFromMatureMatchedOrigins=true,
            ModelReconstructibleFromClosedSources=true,PriceInformationOnly=true,PortfolioEvaluated=false,GeneralEtfAdmission=false,
            IndependentConfirmationCertified=false,EconomicPromotionCertified=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
