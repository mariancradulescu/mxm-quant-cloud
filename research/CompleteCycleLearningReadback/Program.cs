using Mxm.Core;
using Mxm.Cloud;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
static partial class Program
{
    static readonly JsonSerializerOptions J=new(){NumberHandling=JsonNumberHandling.AllowReadingFromString};
    const long Day=86400000L;
    static void Need([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    static void Check()
    {
        var rows=Enumerable.Range(1,30).Select(i=>new NativeCompleteCycleOutcome("s"+i,"S",1,1,i*Day,i*Day+1,i*Day+2,
            i*Day+2,1,1,i%3-1,0,0,0,0,0,i%3-1,NativeResearchMonetaryScenario.Domain,"FIXTURE",new string('a',64),true,false)).ToArray();
        var query=new NativeCycleGrossQuery("S",1,1,40*Day,40*Day+1,2,NativeResearchMonetaryScenario.Domain);
        var a=NativePrequentialCycleTransfer.Forecast(rows,query,Array.Empty<NativeCycleGrossCalibration>(),24,5);
        var future=rows.Select(x=>x with{Id=x.Id+"future",GrossEur=999999,AvailableAt=50*Day});
        var b=NativePrequentialCycleTransfer.Forecast(rows.Concat(future),query,Array.Empty<NativeCycleGrossCalibration>(),24,5);
        Need(a is not null&&a==b,"FUTURE_FEEDBACK_MUST_NOT_CHANGE_FORECAST");
        var duplicates=rows.Concat(rows.Select(x=>x with{Id=x.Id+"policy",CurrentPolicy=true}));
        var c=NativePrequentialCycleTransfer.Forecast(duplicates,query,Array.Empty<NativeCycleGrossCalibration>(),24,5);
        Need(c is not null&&c.MeanGrossEur==a.MeanGrossEur&&c.PoolOrigins==a.PoolOrigins,"DUPLICATE_POLICY_VISITS_MUST_NOT_ADD_ORIGINS");
        var releasedTogether=rows.Select(x=>x with{AvailableAt=35*Day}).ToArray();
        var d=NativePrequentialCycleTransfer.Forecast(releasedTogether,query,Array.Empty<NativeCycleGrossCalibration>(),24,5);
        Need(d?.PoolOriginDays==30,"LATE_BATCH_AVAILABILITY_MUST_NOT_COLLAPSE_ECONOMIC_DAYS");
        Need(NativePrequentialCycleTransfer.Forecast(rows,query with{OriginAt=5*Day,DecisionAt=5*Day+1},
            Array.Empty<NativeCycleGrossCalibration>(),24,5) is null,"INSUFFICIENT_SUPPORT_MUST_REMAIN_UNSUPPORTED");
        var paired=new[]{new NativeCycleGrossCalibration("low",31*Day,31*Day+1,1,0,0,1),
            new NativeCycleGrossCalibration("high",32*Day,32*Day+1,1,0,1,10)};
        var unweighted=NativePrequentialCycleTransfer.Forecast(rows.Take(2),query,paired,2,2,false);
        var monetary=NativePrequentialCycleTransfer.Forecast(rows.Take(2),query,paired,2,2,true);
        Need(unweighted?.LocalMixtureWeight==.5m&&monetary?.LocalMixtureWeight==100m/101m,
            "CALIBRATION_MUST_MATCH_EUR_SQUARED_ERROR_OBJECTIVE");
        Console.WriteLine("CYCLE_GROSS_TRANSFER_CAUSALITY_ORIGIN_CLUSTER_SUPPORT_AND_MONETARY_OBJECTIVE_PASS");
    }
    static int Main(string[] args)
    {
        if(args is ["--remaining-roster-readback",var labelRoot,var labelOutput])return RemainingRosterReadback(labelRoot,labelOutput);
        if(args is ["--funding-risk-restatement",var riskWork,var riskOutput])return FundingRiskRestatement(riskWork,riskOutput);
        Check();if(args is ["--check"])return 0;
        Need(args.Length==2,"CYCLE_GROSS_ARGS");
        byte[] raw=File.ReadAllBytes(args[0]);
        var rows=JsonSerializer.Deserialize<NativeCompleteCycleOutcome[]>(raw,J)!;
        Need(rows.Length==541&&rows.Select(x=>x.Id).Distinct().Count()==541,"AUTHENTIC_REFERENCE_541_FULL_CYCLES");
        var calibration=new List<NativeCycleGrossCalibration>();var records=new List<object>();
        var score=new List<(NativeCompleteCycleOutcome Row,NativeCycleGrossForecast Forecast)>();
        var legacyScore=new List<(NativeCompleteCycleOutcome Row,NativeCycleGrossForecast Forecast)>();
        var adapter=new NativeUnifiedCloudParityAdapter();
        foreach(var r in rows.OrderBy(x=>x.OriginAt).ThenBy(x=>x.Id,StringComparer.Ordinal))
        {
            // Initial risk was bound to the actual original opening-fill record.
            // Terminal gross is used only below as subsequently released truth.
            var query=new NativeCycleGrossQuery(r.Symbol,r.Side,r.Horizon,r.OriginAt,r.OpenedAt,r.InitialRiskEur,r.BookDomain);
            var legacy=NativePrequentialCycleTransfer.Forecast(rows,query,calibration,24,5,false);
            var f=NativePrequentialCycleTransfer.Forecast(rows,query,calibration,24,5,true);
            var native=adapter.ForecastCompleteCycleGross(rows,query,calibration,24,5);
            Need(JsonSerializer.Serialize(f,J)==JsonSerializer.Serialize(native,J),"CORE_NATIVE_FORECAST_PARITY");
            if(f is null){records.Add(new{r.Id,r.Symbol,r.OriginAt,Supported=false});continue;}
            Need(f.LatestAvailableAt<query.DecisionAt,"AUTHENTIC_FORECAST_STRICT_MATURITY");
            score.Add((r,f));legacyScore.Add((r,legacy!));
            records.Add(new{r.Id,r.Symbol,r.Side,r.Horizon,r.OriginAt,DecisionAt=query.DecisionAt,r.AvailableAt,
                Supported=true,Forecast=f,PreservedNormalizedCalibrationForecast=legacy,ActualCompleteCycleGrossEur=r.GrossEur,ActualNetEur=r.NetEur,
                Target="COMPLETE_POLICY_CYCLE_GROSS_NOT_ENDPOINT_OR_NET"});
            if(f.LocalMeanGrossEur is decimal local)
                calibration.Add(new(r.Id,r.OriginAt,r.AvailableAt,local/r.InitialRiskEur,
                    f.PooledMeanGrossEur/r.InitialRiskEur,r.GrossEur/r.InitialRiskEur,r.InitialRiskEur));
        }
        object Metrics(IEnumerable<(NativeCompleteCycleOutcome Row,NativeCycleGrossForecast Forecast)> source)
        {
            var a=source.ToArray();
            if(a.Length==0)return new{Rows=0};
            decimal Mean(Func<(NativeCompleteCycleOutcome Row,NativeCycleGrossForecast Forecast),decimal> measure)=>
                a.GroupBy(x=>x.Row.OriginAt/Day).Average(d=>d.GroupBy(x=>x.Row.OriginAt).Average(o=>o.Average(measure)));
            decimal Square(decimal x)=>x*x;
            return new{Rows=a.Length,OriginDays=a.Select(x=>x.Row.OriginAt/Day).Distinct().Count(),
                GrossMseEur=Mean(x=>Square(x.Forecast.MeanGrossEur-x.Row.GrossEur)),
                ZeroGrossMseEur=Mean(x=>Square(x.Row.GrossEur)),
                GrossBrier=Mean(x=>Square(x.Forecast.PositiveGrossProbability-(x.Row.GrossEur>0?1m:0m))),
                NeutralGrossBrier=.25m,MeanPredictedGrossEur=Mean(x=>x.Forecast.MeanGrossEur),
                MeanActualGrossEur=Mean(x=>x.Row.GrossEur),
                LocalGrossMseEur=a.All(x=>x.Forecast.LocalMeanGrossEur.HasValue)?
                    (decimal?)Mean(x=>Square(x.Forecast.LocalMeanGrossEur!.Value-x.Row.GrossEur)):null,
                PooledGrossMseEur=Mean(x=>Square(x.Forecast.PooledMeanGrossEur-x.Row.GrossEur))};
        }
        Directory.CreateDirectory(args[1]);
        File.WriteAllBytes(Path.Combine(args[1],"prequential-forecasts.json"),JsonSerializer.SerializeToUtf8Bytes(records,J));
        var summary=new{Study="OWNER_PREQUENTIAL_COMPLETE_CYCLE_GROSS_TRANSFER_1",
            SourceSha256=Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant(),SourceCycles=rows.Length,
            SupportedForecasts=score.Count,UnsupportedForecasts=rows.Length-score.Count,
            NonzeroLearnedLocalMixtures=score.Count(x=>x.Forecast.LocalMixtureWeight>0m),
            UnconditionalPoolForecasts=score.Count(x=>x.Forecast.LocalMixtureWeight==0m),
            AllSupported=Metrics(score),MatchedLocalSupport=Metrics(score.Where(x=>x.Forecast.LocalMeanGrossEur.HasValue)),
            PreservedNormalizedCalibration=new{AllSupported=Metrics(legacyScore),
                MatchedLocalSupport=Metrics(legacyScore.Where(x=>x.Forecast.LocalMeanGrossEur.HasValue))},
            CalibrationObjective="PAST_MATURE_DAY_ORIGIN_BALANCED_EUR_SQUARED_ERROR",
            EarlierNormalizedCalibrationRevision="8307e24c2164a8ad9c9de736e3df5e19468fbdd9",
            RevisedAfterViewingNormalizedPredictiveResults=true,SelectionByFutureResults=false,
            PredictiveTarget="ACTUAL_COMPLETE_REFERENCE_POLICY_CYCLE_GROSS",
            OriginDaysDifferFromCausalAvailability=true,NativeCoreParity=true,OriginalStrategiesReplayed=0,ModelsRefitted=0,
            NewGrossPredictorFittedPrequentially=true,CurrentV2FillAuthorityChanged=false,NetAdvantageDemonstrated=false,
            TransferAssumptionCertified=false,HistoricalTariffCertified=false,AnnualQualification=false,
            PortfolioQualified=false,Orders=0,CloudActivated=false};
        File.WriteAllBytes(Path.Combine(args[1],"summary.json"),JsonSerializer.SerializeToUtf8Bytes(summary,J));
        Console.WriteLine(JsonSerializer.Serialize(summary,J));return 0;
    }
}
