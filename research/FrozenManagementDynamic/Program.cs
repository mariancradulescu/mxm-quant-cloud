using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;

static void Need(bool b,string code){if(!b)throw new InvalidDataException(code);}
static string Phase(long at)=>at<1789344000000L?"EARLIER_EXPOSED":"LATER_EXPOSED";
static decimal Sq(decimal x)=>x*x;
static object Score(IEnumerable<ForecastRow> source)
{
    var a=source.Where(x=>x.Outcome.HasValue).ToArray();
    decimal Y(ForecastRow x)=>x.Outcome!.Value;
    if(a.Length==0)return new{N=0};
    var g=a.GroupBy(x=>x.Episode).ToArray();
    var close=a.Where(x=>x.Action!="CLOSE"&&x.Forecast.Mean<0m).ToArray();
    var keep=a.Where(x=>x.Action!="CLOSE"&&x.Forecast.Mean>=0m).ToArray();
    return new{N=a.Length,Episodes=g.Length,Days=a.Select(x=>x.At/86400000L).Distinct().Count(),
        Mse=a.Average(x=>Sq(x.Forecast.Mean-Y(x))),EpisodeMse=g.Average(e=>e.Average(x=>Sq(x.Forecast.Mean-Y(x)))),
        Mae=a.Average(x=>Math.Abs(x.Forecast.Mean-Y(x))),
        EpisodeMae=g.Average(e=>e.Average(x=>Math.Abs(x.Forecast.Mean-Y(x)))),
        Mean=a.Average(x=>x.Forecast.Mean),ActualMean=a.Average(Y),Min=a.Min(x=>x.Forecast.Mean),Max=a.Max(x=>x.Forecast.Mean),
        PredictedPositive=a.Count(x=>x.Forecast.Mean>0m),PredictedNegative=a.Count(x=>x.Forecast.Mean<0m),
        ActualPositive=a.Count(x=>Y(x)>0m),ActualNegative=a.Count(x=>Y(x)<0m),SignCorrect=a.Count(x=>Math.Sign(x.Forecast.Mean)==Math.Sign(Y(x))),
        ProbabilityBrier=g.Average(e=>e.Average(x=>Sq(x.Forecast.PositiveProbability-(Y(x)>0m?1m:0m)))),
        MeanPredictedPositiveMagnitude=a.Average(x=>x.Forecast.ExpectedPositive),ActualPositiveMagnitude=a.Average(x=>Math.Max(0m,Y(x))),
        MeanPredictedAdverseMagnitude=a.Average(x=>x.Forecast.ExpectedAdverse),ActualAdverseMagnitude=a.Average(x=>Math.Max(0m,-Y(x))),
        MeanTrainingResidualRms=a.Average(x=>x.Forecast.ResidualRms),
        Calibration=a.GroupBy(x=>Math.Min(4,(int)(x.Forecast.PositiveProbability*5m))).OrderBy(x=>x.Key).Select(e=>new{
            Bin=e.Key,N=e.Count(),MeanProbability=e.Average(x=>x.Forecast.PositiveProbability),ActualFraction=e.Average(x=>Y(x)>0m?1m:0m),
            PredictedMean=e.Average(x=>x.Forecast.Mean),ActualMean=e.Average(Y)}).ToArray(),
        CloseReceiptCount=close.Length,FalseClosePositive=close.Count(x=>Y(x)>0m),FalseClosePositiveEur=close.Sum(x=>Math.Max(0m,Y(x))),
        FalseKeepNegative=keep.Count(x=>Y(x)<0m),FalseKeepNegativeMagnitudeEur=keep.Sum(x=>Math.Max(0m,-Y(x))),
        ReceiptErrorCostsAreNotAdditivePortfolioEffects=true};
}
static IEnumerable<ForecastRow> First(IEnumerable<ForecastRow> source,string rule)
{
    // One first divergence over the ENTIRE original episode, not one per
    // phase, not the best ex-post exit, not the first KNOWN label.
    var seen=new HashSet<string>(StringComparer.Ordinal);
    foreach(var x in source.OrderBy(x=>x.At).ThenBy(x=>x.Sequence))
    {
        if(x.Action=="CLOSE")continue;
        bool select=rule=="ALWAYS_CLOSE"||rule=="NEGATIVE"&&x.Forecast.Mean<0m||
            rule=="NEGATIVE_PLUS_RMS"&&x.Forecast.Mean+x.Forecast.ResidualRms<0m;
        if(select&&seen.Add(x.Episode))yield return x;
    }
}
static object Utility(IEnumerable<ForecastRow> source,string rule)
{
    var a=First(source,rule).ToArray();
    var known=a.Where(x=>x.Outcome.HasValue).ToArray();
    return new{Rule=rule,Divergences=a.Length,Known=known.Length,Unknown=a.Length-known.Length,
        Hold=a.Count(x=>x.Action=="HOLD"),Reduce=a.Count(x=>x.Action=="REDUCE"),
        Improvement=known.Count(x=>x.Outcome<0m),Harm=known.Count(x=>x.Outcome>0m),
        LocalImprovementEur=known.Sum(x=>Math.Max(0m,-x.Outcome!.Value)),
        LocalHarmEur=known.Sum(x=>Math.Max(0m,x.Outcome!.Value)),
        LocalNetDifferenceKnownOnly=known.Sum(x=>-x.Outcome!.Value),
        ByFirstDecisionPhase=a.GroupBy(x=>Phase(x.At)).Select(g=>new{Phase=g.Key,N=g.Count(),
            Known=g.Count(x=>x.Outcome.HasValue),Unknown=g.Count(x=>!x.Outcome.HasValue),
            LocalNetDifferenceKnownOnly=g.Where(x=>x.Outcome.HasValue).Sum(x=>-x.Outcome!.Value)}).ToArray(),
        NominalMarginAtDivergenceSum=a.Sum(x=>x.Margin),PlanRiskAtDivergenceSum=a.Sum(x=>x.Risk),
        TheseAreLocalNonSimultaneousProxies=true,AlternativeExecutionCertified=false,PortfolioEffectCertified=false};
}
static void Check()
{
    const long day=86400000L;
    var prefix=new NativeManagementDynamicPrefix();
    NativeManagementDynamicMark M(long seq,long at,decimal units,decimal net)=>new("B","X",seq,at,0,units,2m,net,net,1m,"A","P",null,net,.5m);
    var a=prefix.Observe(M(1,3600000,2m,1m));Need(a.ChangePerHour is null,"DYNAMIC_FIRST");
    var b=prefix.Observe(M(2,7200000,2m,3m));Need(b.ChangePerHour==2m&&b.Giveback==0m&&b.Favorable==3m&&b.OriginalMeanChange==2m,"DYNAMIC_PREFIX_GAIN");
    var c=prefix.Observe(M(3,10800000,2m,1m));Need(c.ChangePerHour==-2m&&c.Giveback==2m,"DYNAMIC_PREFIX_GIVEBACK");
    Need(prefix.Observe(M(4,14400000,1m,4m)).ChangePerHour is null,"DYNAMIC_REDUCE_BREAK");
    Need(prefix.Observe(M(5,14400000,1m,7m)).ChangePerHour is null,"DYNAMIC_SAME_CLOCK_BREAK");
    Need(prefix.Observe(M(6,18000000,1m,9m)).ChangePerHour is null,"DYNAMIC_NO_AMBIGUOUS_CARRY");
    prefix.Break("B","X",21600000);Need(prefix.Observe(M(7,25200000,1m,2m)).ChangePerHour is null,"DYNAMIC_GAP_BREAK");
    var samples=Enumerable.Range(1,5).Select(i=>new NativeManagementDynamicSample(
        new(new("B","E"+i,i,i*day+20,i*day,1m,i,1m,1m,1m),1m,0m,1m,0m,null,null,i*day+10),
        i*day+30,2m*i+1m,NativeOriginalManagementLearning.Target,NativeOriginalManagementEstimator.QualifiedFundingScope)).ToArray();
    var query=new NativeManagementDynamicState(new("B","Q",100,6*day,6*day,1m,3m,0m,0m,1m),0m,0m,0m,0m,null,null,6*day-1);
    var model=NativeManagementDynamicEstimator.Fit("B",6*day,samples);
    Need(model.Estimate(query,"MEAN_EUR")!.Mean==7m&&model.Estimate(query,"AFFINE_EUR")!.Mean==7m,"DYNAMIC_AFFINE_LITERAL");
    Need(model.Estimate(query,"RISK_MSE")!.Mean==3m*125m/55m||Math.Abs(model.Estimate(query,"RISK_MSE")!.Mean-3m*(125m/55m))==0m,"DYNAMIC_MONETARY_BETA");
    Need(model.Estimate(query,"RISK_NORMALIZED")!.Mean!=model.Estimate(query,"RISK_MSE")!.Mean,"DYNAMIC_DISTINCT_OBJECTIVES");
    Need(NativeManagementDynamicEstimator.Fit("B",5*day+30,samples).Estimate(query,"MEAN_EUR") is null,"DYNAMIC_STRICT_MATURITY");
    Need(model.Estimate(query,"PATH") is not null&&model.Estimate(query,"PATH_FORECAST_DELTA") is null,"DYNAMIC_MATCHED_FEATURE_SUPPORT");
    var sample=new ForecastRow(1,"X",1,"HOLD","M",new(-1m,0m,0m,0m,1m,5,5,0),null,1m,2m);
    Need(First(new[]{sample,sample with{Sequence=2,At=2,Outcome=-3m}},"NEGATIVE").Single().Outcome is null,"DYNAMIC_FIRST_UNKNOWN_NOT_REPLACED");
    Console.WriteLine("MANAGEMENT_DYNAMIC_NATIVE_LITERAL_OK");
}
static void EventCheck()
{
    var prefix=new NativeManagementForecastEventPrefix();
    NativeManagementDynamicState S(long seq,long at,long? prev,decimal? mean,decimal units=1m,string method="M")
        =>new(new("B","X",seq,at,0,units,2m,1m,1m,1m,mean.HasValue?method:null,mean.HasValue?"T":null,3600000,mean,null),
            prev.HasValue?1m:null,prev.HasValue?0m:null,prev.HasValue?1m:null,prev.HasValue?0m:null,null,null,prev);
    Need(prefix.Observe(S(1,10,null,2m)) is null,"EVENT_FIRST");
    Need(prefix.Observe(S(2,20,10,null)) is null,"EVENT_NO_IMPUTATION");
    var e=prefix.Observe(S(3,30,20,3m));
    Need(e?.PreviousForecastAt==10&&e.PreviousForecastSequence==1&&e.State.OriginalMeanChange==1m,"EVENT_SPARSE_PAIR");
    Need(prefix.Observe(S(4,40,null,4m)) is null,"EVENT_GAP");
    Need(prefix.Observe(S(5,50,40,5m,2m)) is null,"EVENT_VOLUME");
    Need(prefix.Observe(S(6,60,50,6m,2m,"OTHER")) is null,"EVENT_METHOD");
    Need(prefix.Observe(S(7,70,60,7m,2m,"OTHER"))?.State.OriginalMeanChange==1m,"EVENT_RESTART");
}
static void EvaluateEvents(string input,string id,string output)
{
    var timer=Stopwatch.StartNew();
    using var file=File.OpenRead(input);using var doc=JsonDocument.Parse(file);
    var rows=doc.RootElement.GetProperty("States").Deserialize<Row[]>()!;
    Need(rows.Length>0&&rows.Select(x=>x.State.Mark.Sequence).Distinct().Count()==rows.Length&&
        rows.Select(x=>x.State.Mark.Book).Distinct().Count()==1,"EVENT_INPUT_ROSTER");
    var prefix=new NativeManagementForecastEventPrefix();
    var events=new List<(NativeManagementForecastEvent Event,Row Row)>();
    foreach(var row in rows.OrderBy(x=>x.State.Mark.Sequence))
    {
        if(prefix.Observe(row.State) is { } e)events.Add((e,row));
    }
    var samples=events.Where(x=>x.Row.Label?.RemainingNetVsLiquidateEur is not null).Select(x=>new NativeManagementDynamicSample(
        x.Event.State,x.Row.Label!.AvailableAt,x.Row.Label.RemainingNetVsLiquidateEur!.Value,x.Row.Label.Target,x.Row.Label.FundingScope!)).ToArray();
    var modes=new[]{"ZERO"}.Concat(NativeManagementDynamicEstimator.ForecastModes).ToArray();
    var forecasts=new List<ForecastRow>();int unsupported=0;
    foreach(var group in events.GroupBy(x=>x.Event.State.Mark.At/86400000L).OrderBy(g=>g.Key))
    {
        var cutoff=group.Key*86400000L;
        var model=NativeManagementDynamicEstimator.Fit(rows[0].State.Mark.Book,cutoff,samples);
        foreach(var x in group)
        {
            var state=x.Event.State;var m=state.Mark;
            var estimates=modes.Select(mode=>(Mode:mode,Fit:model.Estimate(state,mode))).ToArray();
            if(estimates.Any(f=>f.Fit is null)){unsupported++;continue;}
            foreach(var f in estimates)
            {
                Need(f.Fit!.LatestAvailableAt<cutoff&&cutoff<=m.At,"EVENT_MATURITY");
                forecasts.Add(new(m.Sequence,m.Episode,m.At,x.Row.Action,f.Mode,f.Fit,x.Row.Label?.RemainingNetVsLiquidateEur,m.Margin,m.Risk));
            }
        }
    }
    var report=new{Id=id,CausalMarks=rows.Length,Qualified=rows.Count(x=>x.Label?.RemainingNetVsLiquidateEur is not null),
        OriginalForecastLevels=rows.Count(x=>x.State.Mark.OriginalMean.HasValue),ComparableEvents=events.Count,KnownEvents=samples.Length,
        DistinctEventEpisodes=events.Select(x=>x.Event.State.Mark.Episode).Distinct().Count(),
        UnspecifiedHorizonEvents=events.Count(x=>x.Event.State.Mark.Horizon is null),
        EventGaps=events.GroupBy(x=>x.Event.State.Mark.At-x.Event.PreviousForecastAt).Select(g=>new{Milliseconds=g.Key,N=g.Count()}).OrderBy(g=>g.Milliseconds).ToArray(),
        UnsupportedEvents=unsupported,SupportedEvents=forecasts.Count/modes.Length,
        Coverage=events.GroupBy(x=>Phase(x.Event.State.Mark.At)).Select(g=>new{Phase=g.Key,N=g.Count(),Known=g.Count(x=>x.Row.Label?.RemainingNetVsLiquidateEur is not null)}).ToArray(),
        Comparisons=forecasts.GroupBy(x=>(x.Mode,Phase(x.At))).Select(g=>new{Mode=g.Key.Mode,Phase=g.Key.Item2,Queries=g.Count(),Metrics=Score(g)}).ToArray(),
        FirstDivergence=forecasts.GroupBy(x=>x.Mode).SelectMany(g=>new[]{"NEGATIVE","NEGATIVE_PLUS_RMS"}.Select(rule=>new{Mode=g.Key,Metrics=Utility(g,rule)}))
          .Append(new{Mode="CONSTANT_CLOSE",Metrics=Utility(forecasts.Where(x=>x.Mode=="ZERO"),"ALWAYS_CLOSE")}).ToArray(),
        ElapsedMilliseconds=timer.ElapsedMilliseconds,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
        PolicyUnchanged=true,IndependentConfirmation=false,PortfolioEconomicEffectCertified=false};
    File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(report));
    File.WriteAllBytes(output+".private",JsonSerializer.SerializeToUtf8Bytes(new{Events=events.Select(x=>new{x.Event,x.Row.Action,x.Row.Label}),Forecasts=forecasts}));
}
if(args is ["--check"]){Check();EventCheck();return;}
if(args is ["--cutoff-check"]){ManagementCutoffDiscrimination.Check();return;}
if(args is ["--cutoff-witness",var cutIn,var cutId,var cutOut]){ManagementCutoffDiscrimination.Run(cutIn,cutId,cutOut);return;}
if(args is ["--distribution-check"]){ManagementDistributionAttribution.Check();return;}
if(args is ["--distribution-witness",var distributionInput,var distributionId,var distributionOutput]){ManagementDistributionAttribution.Run(distributionInput,distributionId,distributionOutput);return;}
if(args is ["--event-witness",var input,var id,var output]){EvaluateEvents(input,id,output);return;}
if(args.Length!=4)throw new ArgumentException("DYNAMIC_ARGS");
try
{
    var timer=Stopwatch.StartNew();
    using var file=File.OpenRead(args[0]);
    var engine=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(file);
    using var prior=JsonDocument.Parse(File.ReadAllBytes(args[1]));
    var labels=prior.RootElement.GetProperty("Labels").Deserialize<NativeOriginalManagementLabel[]>()!;
    var by=labels.ToDictionary(x=>x.DecisionSequence);
    var old=prior.RootElement.GetProperty("Forecasts").EnumerateArray().Where(x=>x.GetProperty("Mode").GetString()=="GLOBAL_EPISODE_BALANCED")
        .ToDictionary(x=>x.GetProperty("Sequence").GetInt64(),x=>x.GetProperty("Estimate").GetProperty("MeanEur").GetDecimal());
    var observed=new List<Row>();var prefix=new NativeManagementDynamicPrefix();
    var matched=new HashSet<long>();int management=0,invalid=0;
    foreach(var receipt in engine.ReadOriginalDecisions())
    {
        var d=NativeOriginalDecisionMemory.Read(receipt);
        if(d.Stage!="MANAGEMENT")continue;
        management++;if(d.EpisodeId is null||d.ManagementBasis is null)continue;
        var b=d.ManagementBasis;var p=b.Position;var q=b.Quote;var prediction=d.Prediction;
        Need(p.Id==d.EpisodeId&&p.Units==d.Units&&p.Side==d.Side&&p.Symbol==d.Symbol&&p.EntryAt<=d.At,"DYNAMIC_MARK_IDENTITY");
        by.TryGetValue(receipt.Sequence,out var label);
        if(label is not null)
        {
            Need(label.ReceiptHash==receipt.Hash&&label.At==d.At&&label.EpisodeId==d.EpisodeId&&label.BookDomain==d.BookDomain&&
                label.Units==d.Units&&label.RemainingRiskEur==d.RiskEur&&label.Target==NativeOriginalManagementLearning.Target,"DYNAMIC_LABEL_BINDING");
            matched.Add(receipt.Sequence);
        }
        if(!b.AccruedFundingKnown||!b.PriorPathComplete||p.MonetaryDomain!="MODEL_REPLAY"||p.EntryPrice is null||
            q.Symbol!=d.Symbol||q.At!=d.At||q.Bid<=0m||q.Ask<q.Bid||q.EurCredit<=0m||q.EurDebit<q.EurCredit||
            q.ExitFeePerUnit<0m||q.SellFeePerUnit is <0m||q.ExitFeeFloor<0m||q.LiquidationSlippagePerSide is <0m||d.RiskEur<=0m||q.MarginPerUnit<0m)
        {invalid++;prefix.Break(d.BookDomain,d.EpisodeId,d.At);continue;}
        if(p.EntryPrice is not >0m||p.SlippagePerSide<0m||
            NativeExecutableEconomics.LiquidationIncrementalOrUnknown(q,d.Side,d.Units,p.EntryPrice.Value,p.SlippagePerSide) is not decimal now)
        {invalid++;prefix.Break(d.BookDomain,d.EpisodeId,d.At);continue;}
        if(label?.RemainingNetVsLiquidateEur is not null)Need(label.LiquidateNowCashEur==now&&label.FundingScope==NativeOriginalManagementEstimator.QualifiedFundingScope,"DYNAMIC_LABEL_MARK");
        var mark=new NativeManagementDynamicMark(d.BookDomain,d.EpisodeId,receipt.Sequence,d.At,p.EntryAt,d.Units,d.RiskEur,now,
            now-p.EntryFeeRemaining-p.EntryConversionRemaining+p.FinancingRemaining,q.MarginPerUnit*d.Units,
            prediction?.Method,prediction?.Target,prediction?.HorizonMs,prediction?.NetEur,prediction?.PositiveNetProbability);
        var state=prefix.Observe(mark);
        observed.Add(new(state,d.Decision.Split('/')[0],label));
    }
    Need(matched.Count==labels.Length,"DYNAMIC_LABEL_ROSTER");
    var samples=observed.Where(x=>x.Label?.RemainingNetVsLiquidateEur is not null).Select(x=>new NativeManagementDynamicSample(
        x.State,x.Label!.AvailableAt,x.Label.RemainingNetVsLiquidateEur!.Value,x.Label.Target,x.Label.FundingScope!)).ToArray();
    Need(samples.Length==labels.Count(x=>x.RemainingNetVsLiquidateEur.HasValue),"DYNAMIC_ALL_QUALIFIED");
    var modes=NativeManagementDynamicEstimator.BaseModes.Concat(NativeManagementDynamicEstimator.PathModes).Concat(NativeManagementDynamicEstimator.ForecastModes).ToArray();
    var forecasts=new List<ForecastRow>();int parity=0;
    foreach(var group in observed.OrderBy(x=>x.State.Mark.At).ThenBy(x=>x.State.Mark.Sequence).GroupBy(x=>x.State.Mark.At/86400000L))
    {
        long cutoff=group.Key*86400000L;
        var estimator=NativeManagementDynamicEstimator.Fit(group.First().State.Mark.Book,cutoff,samples);
        foreach(var row in group)
        {
            var s=row.State;var m=s.Mark;
            foreach(string mode in modes)
            {
                var fit=estimator.Estimate(s,mode);if(fit is null)continue;
                Need(fit.LatestAvailableAt<cutoff&&cutoff<=m.At&&fit.PositiveProbability>=0m&&fit.PositiveProbability<=1m,"DYNAMIC_FORECAST_CAUSAL");
                if(mode=="RISK_NORMALIZED"&&old.TryGetValue(m.Sequence,out decimal prev))
                {Need(prev==fit.Mean,"DYNAMIC_GLOBAL_ORIGINAL_PARITY");parity++;}
                forecasts.Add(new(m.Sequence,m.Episode,m.At,row.Action,mode,fit,row.Label?.RemainingNetVsLiquidateEur,m.Margin,m.Risk));
            }
        }
    }
    Need(parity==old.Count,"DYNAMIC_ORIGINAL_PARITY_ROSTER");
    var summaries=new List<object>();var first=new List<object>();
    foreach(var family in new[]{(Name:"BASE",Modes:NativeManagementDynamicEstimator.BaseModes),(Name:"PATH",Modes:NativeManagementDynamicEstimator.PathModes),
        (Name:"FORECAST",Modes:NativeManagementDynamicEstimator.ForecastModes),(Name:"ALL",Modes:modes)})
    {
        // Exact query roster, regardless of availability of the future target.
        var common=forecasts.Where(x=>family.Modes.Contains(x.Mode)).GroupBy(x=>x.Sequence)
            .Where(g=>g.Count()==family.Modes.Length).SelectMany(g=>g).ToArray();
        foreach(string mode in family.Modes)
        {
            var query=common.Where(x=>x.Mode==mode).ToArray();
            foreach(var g in query.GroupBy(x=>Phase(x.At)))
                summaries.Add(new{Scope=family.Name,Mode=mode,Phase=g.Key,Queries=g.Count(),Known=g.Count(x=>x.Outcome.HasValue),Metrics=Score(g)});
            foreach(string rule in new[]{"NEGATIVE","NEGATIVE_PLUS_RMS"})
                first.Add(new{Scope=family.Name,Mode=mode,Metrics=Utility(query,rule)});
        }
        if(common.Length>0)first.Add(new{Scope=family.Name,Mode="CONSTANT_CLOSE",Metrics=Utility(common.Where(x=>x.Mode==family.Modes[0]),"ALWAYS_CLOSE")});
    }
    foreach(var g in forecasts.GroupBy(x=>x.Mode))
    {
        foreach(var phase in g.GroupBy(x=>Phase(x.At)))summaries.Add(new{Scope="OWN",Mode=g.Key,Phase=phase.Key,Queries=phase.Count(),Known=phase.Count(x=>x.Outcome.HasValue),Metrics=Score(phase)});
        first.Add(new{Scope="OWN",Mode=g.Key,Metrics=Utility(g,"NEGATIVE")});
    }
    var report=new{Id=args[2],TerminalLedgerEventHash=engine.ModelSummary.EventChainHash,ManagementReceipts=management,PriorLabels=labels.Length,
        Qualified=samples.Length,OriginalGlobalParity=parity,OriginalGlobalRoster=old.Count,CausalMarks=observed.Count,InvalidMarks=invalid,
        PathMarks=observed.Count(x=>x.State.ChangePerHour.HasValue),ForecastChangeMarks=observed.Count(x=>x.State.OriginalMeanChange.HasValue),
        OriginalProbabilityChangeMarks=observed.Count(x=>x.State.OriginalProbabilityChange.HasValue),
        Coverage=observed.GroupBy(x=>Phase(x.State.Mark.At)).Select(g=>new{Phase=g.Key,Marks=g.Count(),
            Known=g.Count(x=>x.Label?.RemainingNetVsLiquidateEur.HasValue==true),Path=g.Count(x=>x.State.ChangePerHour.HasValue),
            PathKnown=g.Count(x=>x.State.ChangePerHour.HasValue&&x.Label?.RemainingNetVsLiquidateEur.HasValue==true)}).ToArray(),
        Comparisons=summaries,FirstDivergence=first,ElapsedMilliseconds=timer.ElapsedMilliseconds,
        TrainingResidualDistributionIsNotIndependentCalibration=true,PolicyUnchanged=true,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=false,IndependentConfirmation=false,PortfolioEconomicEffectCertified=false};
    File.WriteAllBytes(args[3],JsonSerializer.SerializeToUtf8Bytes(report));
    File.WriteAllBytes(args[3]+".private",JsonSerializer.SerializeToUtf8Bytes(new{States=observed,Forecasts=forecasts}));
}
catch(Exception e){Console.Error.WriteLine("DYNAMIC_FAILURE="+e.GetType().Name+" "+(e is InvalidDataException?e.Message:""));Environment.ExitCode=1;}
record Row(NativeManagementDynamicState State,string Action,NativeOriginalManagementLabel? Label);
record ForecastRow(long Sequence,string Episode,long At,string Action,string Mode,NativeManagementDynamicForecast Forecast,decimal? Outcome,decimal Margin,decimal Risk);
