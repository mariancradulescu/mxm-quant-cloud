using System.Text.Json;
using Mxm.Core;

static void Need(bool b,string code){if(!b)throw new InvalidDataException(code);}
static object Loss(IEnumerable<Scored> data)
{
    var a=data.ToArray();
    decimal Sq(decimal x)=>x*x;
    if(a.Length==0)return new{N=0,DistinctEpisodes=0,DistinctDays=0,Mse=(decimal?)null,Mae=(decimal?)null,ZeroMse=(decimal?)null,
        GlobalMse=(decimal?)null,EpisodeBalancedMse=(decimal?)null,EpisodeBalancedZeroMse=(decimal?)null,EpisodeBalancedGlobalMse=(decimal?)null,SignCorrect=0};
    var groups=a.GroupBy(x=>x.Episode).ToArray();
    return new{N=a.Length,DistinctEpisodes=groups.Length,DistinctDays=a.Select(x=>x.At/86400000L).Distinct().Count(),
        Mse=(decimal?)a.Average(x=>Sq(x.Prediction-x.Actual)),Mae=(decimal?)a.Average(x=>Math.Abs(x.Prediction-x.Actual)),
        ZeroMse=(decimal?)a.Average(x=>Sq(x.Actual)),GlobalMse=(decimal?)a.Average(x=>Sq(x.Global-x.Actual)),
        EpisodeBalancedMse=(decimal?)groups.Average(g=>g.Average(x=>Sq(x.Prediction-x.Actual))),
        EpisodeBalancedZeroMse=(decimal?)groups.Average(g=>g.Average(x=>Sq(x.Actual))),
        EpisodeBalancedGlobalMse=(decimal?)groups.Average(g=>g.Average(x=>Sq(x.Global-x.Actual))),
        SignCorrect=a.Count(x=>Math.Sign(x.Prediction)==Math.Sign(x.Actual))};
}
if(args is ["--check"])
{
    var s=new NativeManagementMonetaryState("B","X","F",20,10,2m,1m);
    var m=NativeOriginalManagementEstimator.Fit("B",20,Array.Empty<NativeManagementMonetarySample>());
    Need(m.Estimate(s,NativeOriginalManagementEstimator.Modes[0]) is null,"VALUE_EMPTY_FIT");
    Console.WriteLine("MANAGEMENT_VALUE_NATIVE_LITERAL_OK");return;
}
if(args.Length!=4)throw new ArgumentException("MANAGEMENT_VALUE_ARGS");
try
{
    using var stream=File.OpenRead(args[0]);
    var book=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(stream);
    var strict=book.OriginalManagementLabels(incrementalFundingScope:true);
    var by=strict.ToDictionary(x=>x.DecisionSequence);
    var trips=book.CompleteModelTrips.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
    var outcomes=book.ReconciledModelEpisodes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
    var states=new List<StateRow>();
    var methodCounts=new Dictionary<(string Method,string Target),int>();
    var sampleMarks=new Dictionary<string,List<decimal>>(StringComparer.Ordinal);
    foreach(var receipt in book.ReadOriginalDecisions())
    {
        if(!by.TryGetValue(receipt.Sequence,out var label))continue;
        var d=NativeOriginalDecisionMemory.Read(receipt);
        Need(d.Stage=="MANAGEMENT"&&d.EpisodeId==label.EpisodeId&&d.At==label.At&&receipt.Hash==label.ReceiptHash,"VALUE_RECEIPT_IDENTITY");
        var b=d.ManagementBasis!;
        var p=b.Position;var q=b.Quote;var prediction=d.Prediction;
        var key=(prediction?.Method??"NONE",prediction?.Target??"NONE");
        methodCounts[key]=methodCounts.GetValueOrDefault(key)+1;
        if(!b.AccruedFundingKnown||!b.PriorPathComplete||p.MonetaryDomain!="MODEL_REPLAY"||p.EntryPrice is null||
            q.Symbol!=d.Symbol||q.At!=d.At||q.Bid<=0m||q.Ask<q.Bid||q.EurCredit<=0m||q.EurDebit<q.EurCredit||
            q.ExitFeePerUnit<0m||q.SellFeePerUnit is <0m||q.ExitFeeFloor<0m||q.LiquidationSlippagePerSide is <0m||d.RiskEur<=0m)continue;
        decimal exit=NativeExecutableEconomics.ExitPrice(d.Side>0?q.Bid:q.Ask,d.Side,q.LiquidationSlippagePerSide??p.SlippagePerSide);
        decimal now=NativeFundedLedger.ConvertQuote(q,d.Side*d.Units*(exit-p.EntryPrice.Value))-NativeFundedLedger.Fee(q,d.Units,-d.Side);
        if(label.RemainingNetVsLiquidateEur.HasValue)Need(label.LiquidateNowCashEur==now&&label.FundingScope==NativeOriginalManagementEstimator.QualifiedFundingScope,"VALUE_LABEL_MARK");
        var state=new NativeManagementMonetaryState(d.BookDomain,d.EpisodeId!,d.Family,d.At,p.EntryAt,d.RiskEur,now);
        states.Add(new(state,receipt.Sequence,d.Decision.Split('/')[0],label,prediction?.Method,prediction?.Target,prediction?.NetEur));
        if(trips.TryGetValue(d.EpisodeId!,out var trip)&&trip.Integrated?.PartialReduction==false&&d.Units==trip.Units)
        {
            // Whole-episode sampled cash at original management clocks only;
            // accrued funding known, actual modeled exit fee and entry cost.
            decimal net=now-p.EntryFeeRemaining-p.EntryConversionRemaining+p.FinancingRemaining;
            if(!sampleMarks.TryGetValue(d.EpisodeId!,out var list))sampleMarks[d.EpisodeId!]=list=new();
            list.Add(net);
        }
    }
    var allSamples=states.Where(x=>x.Label.RemainingNetVsLiquidateEur.HasValue).Select(x=>new NativeManagementMonetarySample(
        x.State,x.Sequence,x.Label.AvailableAt,x.Label.RemainingNetVsLiquidateEur!.Value,x.Label.Target,x.Label.FundingScope!)).ToArray();
    Need(allSamples.Length==strict.Count(x=>x.RemainingNetVsLiquidateEur.HasValue),"VALUE_SAMPLE_ROSTER");
    var scored=new List<Scored>();var forecasts=new List<object>();var coverage=new Dictionary<(string Mode,string Phase),int>();
    const long day=86400000L;const long boundary=1789344000000L;
    foreach(var g in states.OrderBy(x=>x.State.At).ThenBy(x=>x.Sequence).GroupBy(x=>x.State.At/day))
    {
        long cutoff=g.Key*day;
        var estimator=NativeOriginalManagementEstimator.Fit(g.First().State.BookDomain,cutoff,allSamples);
        foreach(var row in g)
        {
            string phase=row.State.At<boundary?"EARLIER_EXPOSED":"LATER_EXPOSED";
            var global=estimator.Estimate(row.State,NativeOriginalManagementEstimator.Modes[0]);
            foreach(string mode in NativeOriginalManagementEstimator.Modes)
            {
                var fit=estimator.Estimate(row.State,mode);
                if(fit is null)continue;
                Need(fit.LatestAvailableAt<cutoff&&cutoff<=row.State.At,"VALUE_NO_LOOKAHEAD");
                coverage[(mode,phase)]=coverage.GetValueOrDefault((mode,phase))+1;
                if(row.Label.RemainingNetVsLiquidateEur is decimal actual&&global is not null)
                    scored.Add(new(mode,phase,row.Sequence,row.State.EpisodeId,row.State.At,row.Action,fit.MeanEur,global.MeanEur,actual));
                forecasts.Add(new{row.Sequence,row.State.EpisodeId,row.State.At,Mode=mode,Estimate=fit,LabelKnown=row.Label.RemainingNetVsLiquidateEur.HasValue});
            }
        }
    }
    var summaries=scored.GroupBy(x=>(x.Mode,x.Phase)).Select(g=>new{g.Key.Mode,g.Key.Phase,Metrics=Loss(g),
        OriginalHoldNegativeEstimate=g.Count(x=>x.Action=="HOLD"&&x.Prediction<0m),
        OriginalHoldNegativeEstimateNegativeLabel=g.Count(x=>x.Action=="HOLD"&&x.Prediction<0m&&x.Actual<0m)}).ToArray();
    var common=scored.GroupBy(x=>x.Sequence).Where(g=>g.Select(x=>x.Mode).Distinct().Count()==NativeOriginalManagementEstimator.Modes.Length)
        .SelectMany(g=>g).ToArray();
    var marks=sampleMarks.Where(x=>outcomes.GetValueOrDefault(x.Key)?.Evidence.ClosedNetEur is not null)
        .Select(x=>new{Episode=x.Key,Samples=x.Value.Count,Max=x.Value.Max(),Min=x.Value.Min(),
            Final=outcomes[x.Key].Evidence.ClosedNetEur!.Value,Exit=trips[x.Key].ExitReason}).ToArray();
    var report=new{Id=args[1],Cost=int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture),TerminalLedgerEventHash=book.ModelSummary.EventChainHash,
        StrictLabels=strict.Length,QualifiedLabels=allSamples.Length,DistinctQualifiedEpisodes=allSamples.Select(x=>x.State.EpisodeId).Distinct().Count(),
        DistinctQualifiedEntryDays=allSamples.Select(x=>x.State.OpenedAt/day).Distinct().Count(),
        Statuses=strict.GroupBy(x=>x.Status).ToDictionary(g=>g.Key,g=>g.Count()),CausalStates=states.Count,
        StatesByPhase=states.GroupBy(x=>x.State.At<boundary?"EARLIER_EXPOSED":"LATER_EXPOSED").Select(g=>new{Phase=g.Key,Rows=g.Count(),
            Known=g.Count(x=>x.Label.RemainingNetVsLiquidateEur.HasValue),Episodes=g.Select(x=>x.State.EpisodeId).Distinct().Count()}).ToArray(),
        OriginalPredictionMethods=methodCounts.Select(x=>new{x.Key.Method,x.Key.Target,Rows=x.Value}).ToArray(),
        ForecastCoverage=coverage.Select(x=>new{x.Key.Mode,x.Key.Phase,Rows=x.Value}).ToArray(),OwnSupport=summaries,
        AllModesCommonSupport=common.GroupBy(x=>(x.Mode,x.Phase)).Select(g=>new{g.Key.Mode,g.Key.Phase,Metrics=Loss(g)}).ToArray(),
        SampledExecutableNetAtManagementClocks=new{Episodes=marks.Length,TotalMarks=marks.Sum(x=>x.Samples),
            PositiveSampledNet=marks.Count(x=>x.Max>0m),PositiveSampledNetThenFinalNegative=marks.Count(x=>x.Max>0m&&x.Final<0m),
            StopPositiveSampledNetThenFinalNegative=marks.Count(x=>x.Exit.Contains("NATIVE_TRADE_STOP",StringComparison.Ordinal)&&x.Max>0m&&x.Final<0m),
            PositiveMaximumSum=marks.Where(x=>x.Max>0m).Sum(x=>x.Max),FinalNetOnPositiveMaximumSum=marks.Where(x=>x.Max>0m).Sum(x=>x.Final),
            FullTickPathCertified=false,AlternativeExecutionCertified=false},
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false,
        DecisionChanges=0,PortfolioEconomicEffectCertified=false,PredictionTargetOfOriginalMechanismsUnchanged=true};
    File.WriteAllBytes(args[3],JsonSerializer.SerializeToUtf8Bytes(report));
    File.WriteAllBytes(args[3]+".private",JsonSerializer.SerializeToUtf8Bytes(new{Labels=strict,Forecasts=forecasts,Scored=scored,SampledNet=marks}));
}
catch(Exception e){Console.Error.WriteLine("MANAGEMENT_VALUE_FAILURE_TYPE="+e.GetType().Name);Environment.ExitCode=1;}
record StateRow(NativeManagementMonetaryState State,long Sequence,string Action,NativeOriginalManagementLabel Label,string? Method,string? Target,decimal? OriginalEstimate);
record Scored(string Mode,string Phase,long Sequence,string Episode,long At,string Action,decimal Prediction,decimal Global,decimal Actual);
