using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;

internal static class InformationResidualCalibration
{
    sealed record Origin(NativeMatchedInformationObservation Observation,long LocalTrainingMaturity,long RelationalTrainingMaturity);
    internal static int Run(string path,string output)
    {
        var all=new List<NativeMatchedInformationObservation>();
        using(var file=File.OpenRead(path))using(var zip=new GZipStream(file,CompressionMode.Decompress))using(var input=new StreamReader(zip))
        {
            while(input.ReadLine() is { } line)
            {
                var row=JsonSerializer.Deserialize<Origin>(line)??throw new InvalidDataException("INFORMATION_ORIGINAL_RECEIPT_REQUIRED");
                if(row.LocalTrainingMaturity>=row.Observation.At||row.RelationalTrainingMaturity>=row.Observation.At)
                    throw new InvalidDataException("INFORMATION_ORIGINAL_FORECAST_NOT_CAUSAL");
                all.Add(row.Observation);
            }
        }
        var results=new List<object>();
        foreach(var domain in all.GroupBy(r=>r.Domain).OrderBy(g=>g.Key,StringComparer.Ordinal))
        foreach(bool regime in new[]{false,true})foreach(int lookback in new[]{0,14})foreach(bool relational in new[]{false,true})
        {
            int count=0,supported=0;decimal signed=0m,rawSigned=0m,mae=0m,rawMae=0m;
            var daily=new Dictionary<long,(int Count,decimal Reward,decimal RawReward,decimal Error,decimal RawError)>();
            foreach(var row in domain.OrderBy(r=>r.At))
            {
                decimal raw=row.Predictions.Single(p=>p.Id=="LOCAL").Mean,leader=row.Predictions.Single(p=>p.Id=="RELATIONAL").Mean;
                var fitted=NativeInformationResidualCalibration.Predict(domain,new(row.Domain,regime?row.Context:null,row.At,raw,leader,relational,LookbackDays:lookback));
                if(fitted?.LatestAvailableAt>=row.At)throw new InvalidDataException("INFORMATION_RESIDUAL_FUTURE_OUTCOME");
                decimal prediction=fitted?.Mean??raw;
                if(fitted is not null)supported++;
                decimal reward=Math.Sign(prediction)*row.PriceReward,control=Math.Sign(raw)*row.PriceReward;
                decimal error=Math.Abs(prediction-row.PriceReward),rawError=Math.Abs(raw-row.PriceReward);
                count++;signed+=reward;rawSigned+=control;mae+=error;rawMae+=rawError;
                long day=row.At/86_400_000L*86_400_000L;daily.TryGetValue(day,out var d);
                daily[day]=(d.Count+1,d.Reward+reward,d.RawReward+control,d.Error+error,d.RawError+rawError);
            }
            results.Add(new{Domain=domain.Key,RegimeConditioned=regime,LookbackDays=lookback,
                Model=relational?"LOCAL_AND_RELATIONAL_INNOVATION_CALIBRATION":"LOCAL_RESIDUAL_CALIBRATION",Scored=count,Supported=supported,
                MeanSignedPriceReward=signed/count,MatchedRawLocalPriceReward=rawSigned/count,MeanAbsoluteError=mae/count,RawLocalMeanAbsoluteError=rawMae/count,
                Daily=daily.OrderBy(x=>x.Key).Select(x=>new{OriginDay=x.Key,Scored=x.Value.Count,PriceReward=x.Value.Reward/x.Value.Count,
                    RawPriceReward=x.Value.RawReward/x.Value.Count,AbsoluteError=x.Value.Error/x.Value.Count,RawAbsoluteError=x.Value.RawError/x.Value.Count}).ToArray()});
        }
        using var source=File.OpenRead(path);
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_INFORMATION_RESIDUAL_CALIBRATION_1",
            OriginObservationsSha256=Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant(),OriginalObservations=all.Count,Results=results,
            RawOriginalForecastResidualBasis=true,OriginalForecastsRefitted=false,CompleteFuturePricePathConditioned=true,
            PriceInformationOnly=true,PortfolioEvaluated=false,IndependentConfirmationCertified=false,Orders=0,CloudActivated=false}));
        return 0;
    }
}
