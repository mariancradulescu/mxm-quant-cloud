using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;

internal static class RelationalForwardLife
{
    const string Study="OWNER_RELATIONAL_FORWARD_LIFETIME_1";
    record Series(string Symbol,string Timeframe,NativeClosedMarketBar[] Bars);
    record Input(string Study,long From,long End,Series[] Series);
    static int[] Horizons={1,2,4,8};
    public static int Run(string path,string output)
    {
        byte[] raw=File.ReadAllBytes(path);
        var input=JsonSerializer.Deserialize<Input>(raw,new JsonSerializerOptions{NumberHandling=JsonNumberHandling.AllowReadingFromString})!;
        string[] names={"QQQ.US","SPY.US","US500","NAS100","US2000"};
        if(input.Study!=Study||input.End<=input.From||input.Series.Length!=10||
            !input.Series.Select(s=>(s.Symbol,s.Timeframe)).ToHashSet().SetEquals(names.SelectMany(s=>new[]{"M15","H1"}.Select(tf=>(s,tf)))))
            throw new InvalidDataException("RELATIONAL_FORWARD_REGISTERED_SOURCE");
        foreach(var s in input.Series)
        {
            long width=s.Timeframe=="M15"?900_000L:3_600_000L;
            if(s.Bars.Any(b=>b.CloseAt-b.OpenAt!=width||b.OpenAt<input.From||b.CloseAt>input.End||b.Low<=0m||
                b.Low>Math.Min(b.Open,b.Close)||b.High<Math.Max(b.Open,b.Close))||
                s.Bars.Zip(s.Bars.Skip(1)).Any(p=>p.First.CloseAt>p.Second.OpenAt))
                throw new InvalidDataException("RELATIONAL_FORWARD_CLOSED_CANONICAL_BARS");
        }
        var results=new List<object>();
        foreach(string tf in new[]{"M15","H1"})foreach(string target in names.Skip(2))foreach(string leader in names.Take(2))
        foreach(int horizon in Horizons)foreach(int delay in new[]{0,1}.Where(d=>d<horizon))
        {
            long width=tf=="M15"?900_000L:3_600_000L;
            var local=input.Series.Single(s=>s.Symbol==target&&s.Timeframe==tf).Bars;
            var peer=input.Series.Single(s=>s.Symbol==leader&&s.Timeframe==tf).Bars.ToDictionary(b=>b.CloseAt);
            string domain=target+"/"+leader+"/"+tf;
            var labels=new List<NativeRelationalRewardLabel>();int missingPeer=0,gaps=0;
            for(int i=1;i+horizon<local.Length;i++)
            {
                var b=local[i];
                if(local[i-1].CloseAt!=b.OpenAt||local[i+horizon].CloseAt-b.CloseAt!=horizon*width||
                    Enumerable.Range(i+1,horizon).Any(k=>local[k-1].CloseAt!=local[k].OpenAt)){gaps++;continue;}
                if(!peer.TryGetValue(b.CloseAt,out var p)){missingPeer++;continue;}
                decimal range=Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-local[i-1].Close),Math.Abs(b.Low-local[i-1].Close)));
                decimal peerRange=p.High-p.Low;
                if(range<=0m||peerRange<=0m)continue;
                // Delayed entry is a distinct price-information target. No
                // future entry price is passed into a current forecast feature.
                decimal reward=(local[i+horizon].Close-local[i+delay].Close)/range;
                labels.Add(new(domain+"/"+b.CloseAt,domain,b.CloseAt+1,local[i+horizon].CloseAt+1,
                    horizon*width,delay,(b.Close-b.Open)/range,(p.Close-p.Open)/peerRange,reward));
            }
            var fits=new Dictionary<(long,bool),NativeRelationalRewardForecast?>();
            foreach(bool relational in new[]{false,true})
            {
                int scored=0,hits=0;decimal errors=0m,signed=0m,forecastSum=0m;long last=0;
                var daily=new Dictionary<long,(int Count,int Hits,decimal Error,decimal Signed)>();
                // Same matched rows and temporal support for local/relational
                // comparisons. Every model is reconstructed from past labels.
                foreach(var row in labels)
                {
                    long cutoff=row.At/86_400_000L*86_400_000L;
                    var key=(cutoff,relational);
                    if(!fits.TryGetValue(key,out var forecast))
                    {
                        forecast=NativeRelationalForwardReward.Predict(labels,new(domain,cutoff,horizon*width,delay,
                            0m,0m,relational));fits.Add(key,forecast);
                    }
                    if(forecast is null)continue;
                    forecast=NativeRelationalForwardReward.WithFeatures(forecast,row.LocalImpulse,row.LeaderImpulse);
                    if(forecast.LatestAvailableAt>=row.At)throw new InvalidDataException("RELATIONAL_FORWARD_FUTURE_LABEL");
                    scored++;errors+=Math.Abs(forecast.Mean-row.Reward);forecastSum+=forecast.Mean;
                    signed+=Math.Sign(forecast.Mean)*row.Reward;
                    if(Math.Sign(forecast.Mean)*row.Reward>0m)hits++;
                    daily.TryGetValue(cutoff,out var d);
                    daily[cutoff]=(d.Count+1,d.Hits+(Math.Sign(forecast.Mean)*row.Reward>0m?1:0),
                        d.Error+Math.Abs(forecast.Mean-row.Reward),d.Signed+Math.Sign(forecast.Mean)*row.Reward);
                    last=Math.Max(last,forecast.LatestAvailableAt);
                }
                results.Add(new{Target=target,Leader=leader,Timeframe=tf,HorizonBars=horizon,EntryDelayBars=delay,
                    Model=relational?"LOCAL_AND_LEADER":"MATCHED_LOCAL",Eligible=labels.Count,Scored=scored,MissingPeer=missingPeer,
                    GapsExcluded=gaps,DirectionHits=hits,MeanAbsoluteError=scored>0?(decimal?)(errors/scored):null,
                    MeanSignedObservedPriceReward=scored>0?(decimal?)(signed/scored):null,
                    MeanForecast=scored>0?(decimal?)(forecastSum/scored):null,LatestTrainingMaturity=last,
                    Daily=daily.OrderBy(x=>x.Key).Select(x=>new{OriginDay=x.Key,Scored=x.Value.Count,
                        DirectionHits=x.Value.Hits,MeanAbsoluteError=x.Value.Error/x.Value.Count,
                        MeanSignedObservedPriceReward=x.Value.Signed/x.Value.Count}).ToArray()});
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study,SourceSha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(),
            input.From,input.End,Results=results,HistoricalAsPresent=true,ReconstructedFromClosedSources=true,
            PreviousLocalModelRequired=false,PriceInformationOnly=true,PortfolioEvaluated=false,
            WaitingTargetIsNotExecutableFill=true,Selection=false,IndependentConfirmationCertified=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
