using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string InformationQualificationStudy="OWNER_INFORMATION_QUALIFICATION_2";
    static readonly string[] QualificationModes={"RAW72","RAW36","ELAPSED72H","VALID72"};
    sealed record QualificationLoss(string Phase,int H,string Model,string Symbol,long At,long AvailableAt,
        decimal Loss,decimal? Signed=null,decimal? Brier=null);
    sealed record QualificationParam(string Phase,int H,string Target,int Mask,string Mode,string Symbol,long At,long AvailableAt,
        decimal? Error,NativePartialPriceForecast? Forecast,int RawCount,int EligibleCount,int EligibleDays,decimal? OldestHours);
    static decimal? BalancedLoss(IEnumerable<QualificationLoss> values)
    {
        var days=values.GroupBy(x=>x.At/InfoDay).ToArray();
        return days.Length==0?null:days.Average(d=>d.GroupBy(x=>x.Symbol,StringComparer.Ordinal).Average(s=>s.Average(x=>x.Loss)));
    }
    static object BlockUncertainty(IEnumerable<QualificationLoss> values)
    {
        var daily=values.GroupBy(x=>x.At/InfoDay).Select(d=>(Day:d.Key,
            Loss:d.GroupBy(x=>x.Symbol,StringComparer.Ordinal).Average(s=>s.Average(x=>x.Loss)))).OrderBy(d=>d.Day).ToArray();
        var weekly=daily.GroupBy(d=>d.Day/7).Select(g=>g.Average(d=>d.Loss)).ToArray();
        decimal? Se(decimal[] blocks)
        {
            if(blocks.Length<2)return null;decimal mean=blocks.Average();
            return (decimal)Math.Sqrt((double)(blocks.Sum(x=>(x-mean)*(x-mean))/(blocks.Length*(blocks.Length-1m))));
        }
        return new{Days=daily.Length,SevenDayBlocks=weekly.Length,DayBalancedMean=daily.Length==0?(decimal?)null:daily.Average(x=>x.Loss),
            DayBlockSe=Se(daily.Select(x=>x.Loss).ToArray()),SevenDayBlockSe=Se(weekly),
            Scope="DESCRIPTIVE_BLOCK_UNCERTAINTY_ALL_INSTRUMENTS_WITHIN_DAY; NO_IID_ROW_OR_CROSS_HORIZON_CLAIM"};
    }
    static decimal ScalePrediction(string mode,decimal alpha,decimal p)=>mode switch
    {
        "RAW"=>p,"ZERO"=>0m,"SHRINK_ABS_NO_INVERSION"=>Math.Min(1m,Math.Abs(alpha))*p,
        "SHRINK_NONNEGATIVE"=>Math.Clamp(alpha,0m,1m)*p,
        "SHRINK_SIGNED"=>Math.Sign(alpha)*Math.Min(1m,Math.Abs(alpha))*p,
        "SIGN_ONLY"=>alpha<0m?-p:p,"SIGNED_ALPHA"=>alpha*p,
        _=>throw new ArgumentException("QUALIFICATION_SCALE_MODE")
    };
    public static int InformationQualificationProof()
    {
        if(ScalePrediction("SHRINK_ABS_NO_INVERSION",-.25m,2m)!=.5m||
            ScalePrediction("SHRINK_NONNEGATIVE",-.25m,2m)!=0m||
            ScalePrediction("SHRINK_SIGNED",-.25m,2m)!=-.5m||
            ScalePrediction("SIGN_ONLY",-.25m,2m)!=-2m||
            ScalePrediction("SIGNED_ALPHA",2m,2m)!=4m)
            throw new InvalidDataException("QUALIFICATION_SCALE_LITERAL");
        var rows=new[]{new QualificationLoss("X",1,"A","A",InfoDay,InfoDay+1,1m),
            new QualificationLoss("X",1,"A","A",InfoDay+1,InfoDay+2,3m),
            new QualificationLoss("X",1,"A","B",InfoDay,InfoDay+1,4m),
            new QualificationLoss("X",1,"A","A",2*InfoDay,2*InfoDay+1,1m)};
        if(BalancedLoss(rows)!=2m)throw new InvalidDataException("QUALIFICATION_DAY_SYMBOL_WEIGHT");
        Console.WriteLine("QUALIFICATION_LITERAL_PROOF_OK");return 0;
    }
    static int RunInformationQualification(PavMarketPlan p,EerInput input,NativeSourceSeries[] series,
        List<AmplitudePair> pairs,string sourcePath,string planPath,string output)
    {
        var amplitude=new List<object>();var calibration=new List<object>();var heterogeneity=new List<object>();
        var drift=pairs.Where(x=>x.Model=="PAST_DRIFT").ToDictionary(x=>(x.Horizon,x.Symbol,x.At));
        string[] variants={"RAW","ZERO","DRIFT","SHRINK_ABS_NO_INVERSION","SHRINK_NONNEGATIVE","SHRINK_SIGNED","SIGN_ONLY","SIGNED_ALPHA"};
        foreach(var model in pairs.Where(x=>x.Model!="ZERO_MOVEMENT_PRIOR_FREQUENCY").GroupBy(x=>(x.Horizon,x.Model)))
        {
            var scored=new List<(AmplitudePair Row,string Mode,decimal Prediction)>();
            foreach(var day in model.GroupBy(x=>x.At/InfoDay).OrderBy(g=>g.Key))
            {
                long cut=day.Key*InfoDay;
                var train=model.Where(x=>x.AvailableAt<cut&&x.At<cut).ToArray();
                if(train.Length==0)continue;
                var t=AmplitudeAverage(train);if(t.P2==0m)continue;
                decimal alpha=t.PY/t.P2;
                calibration.Add(new{model.Key.Horizon,model.Key.Model,Day=day.Key,Alpha=alpha,
                    Inverted=alpha<0m,Training=train.Length,TrainingDays=train.Select(x=>x.At/InfoDay).Distinct().Count(),
                    LatestMaturity=train.Max(x=>x.AvailableAt)});
                foreach(var row in day)
                {
                    if(!drift.TryGetValue((row.Horizon,row.Symbol,row.At),out var reference)||reference.Outcome!=row.Outcome)
                        throw new InvalidDataException("QUALIFICATION_DRIFT_COMMON_SUPPORT");
                    foreach(string mode in variants)
                        scored.Add((row,mode,mode=="DRIFT"?reference.Prediction:ScalePrediction(mode,alpha,row.Prediction)));
                }
            }
            foreach(var phase in scored.GroupBy(x=>x.Row.Phase))
            {
                foreach(var mode in phase.GroupBy(x=>x.Mode))
                {
                    var r=mode.Select(x=>x.Row with{Prediction=x.Prediction}).ToArray();var a=AmplitudeAverage(r);
                    QualificationLoss Delta(AmplitudePair x,decimal reference)=>new(x.Phase,x.Horizon,mode.Key,x.Symbol,x.At,x.AvailableAt,
                        (x.Prediction-x.Outcome)*(x.Prediction-x.Outcome)-(reference-x.Outcome)*(reference-x.Outcome));
                    var zero=r.Select(x=>Delta(x,0m));var d=r.Select(x=>Delta(x,drift[(x.Horizon,x.Symbol,x.At)].Prediction));
                    var raw=mode.Select(x=>Delta(x.Row with{Prediction=x.Prediction},x.Row.Prediction));
                    amplitude.Add(new{Phase=phase.Key,model.Key.Horizon,model.Key.Model,Mode=mode.Key,Observations=r.Length,
                        Mse=a.Mse,MeanPrediction=a.P,MeanOutcome=a.Y,PredictionVariance=a.P2-a.P*a.P,
                        Covariance=a.PY-a.P*a.Y,Bias=a.P-a.Y,SignedPrice=a.Signed,DeltaVsZero=BlockUncertainty(zero),
                        DeltaVsDrift=BlockUncertainty(d),DeltaVsRaw=BlockUncertainty(raw)});
                    foreach(var g in r.GroupBy(x=>x.Symbol,StringComparer.Ordinal))
                    {
                        var v=AmplitudeAverage(g);
                        heterogeneity.Add(new{Phase=phase.Key,model.Key.Horizon,model.Key.Model,Mode=mode.Key,Symbol=g.Key,
                            Observations=g.Count(),Days=g.Select(x=>x.At/InfoDay).Distinct().Count(),Mse=v.Mse,ZeroMse=v.Y2,SignedPrice=v.Signed});
                    }
                }
            }
        }
        var panel=new NativePartialPricePanel(series);var parameters=new List<QualificationParam>();
        var rawDaily=new Dictionary<(string Phase,int H,string Target,int Mask,long Day,string Symbol),PartialPriceScore>();
        var cpu=QualificationModes.ToDictionary(x=>x,x=>0L);long parity=0,paritySupported=0;
        foreach(var local in series)
        {
            var states=local.Bars.OrderBy(b=>b.CloseAt).Select(b=>panel.State(local.Symbol,b.CloseAt,b.CloseAt+EurOffset))
                .OfType<NativePartialPriceState>().ToArray();
            foreach(int h in new[]{1,2})
            {
                var history=states.Where(s=>s.Origin+h*InfoHour<input.End)
                    .Select(s=>new NativePartialPriceRow(s,panel.Label(s,h,s.Origin+h*InfoHour))).ToArray();
                for(int i=0;i<states.Length;i++)
                {
                    var state=states[i];long at=state.Origin+EurOffset,end=state.Origin+h*InfoHour;
                    if(at<p.SelectionFrom||at>=p.End||end>=p.End||at<p.EvaluationFrom&&end>=p.EvaluationFrom)continue;
                    string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                    var matured=history.Take(i).Where(x=>x.Label.AvailableAt<at).ToArray();
                    var legacy=states.Skip(Math.Max(0,i-74)).Take(Math.Min(i,74)).Where(s=>s.Origin+h*InfoHour<at)
                        .Select(s=>new NativePartialPriceRow(s,panel.Label(s,h,at-1))).ToArray();
                    foreach(var target in Enum.GetValues<NativePriceComponent>())
                    {
                        if(h==1&&target==NativePriceComponent.ObservedBarExtremaOrder)continue;
                        foreach(int mask in new[]{0,7})
                        {
                            var eligible=matured.Where(x=>NativePartialPriceModel.Supports(x.State,mask)&&x.Label.Value(target).HasValue).TakeLast(72).ToArray();
                            var predictions=new List<(string Mode,NativePartialPriceForecast? F,int Raw,int Eligible,int Days,decimal? Oldest)>();
                            foreach(var (mode,rows) in new[]{("RAW72",matured.TakeLast(72).ToArray()),("RAW36",matured.TakeLast(36).ToArray()),
                                ("ELAPSED72H",matured.Where(x=>x.State.Origin>=state.Origin-72*InfoHour).ToArray()),("VALID72",eligible)})
                            {
                                long started=Stopwatch.GetTimestamp();
                                var forecast=NativePartialPriceModel.Estimate(rows,state,at,target,mask,mask,NativePartialHistorySelection.HistoricalRaw72);
                                cpu[mode]+=Stopwatch.GetTimestamp()-started;
                                if(mode=="RAW72")
                                {
                                    var original=NativePartialPriceModel.Estimate(legacy,state,at,target,mask,mask,NativePartialHistorySelection.HistoricalRaw72);
                                    if(forecast!=original)throw new InvalidDataException("QUALIFICATION_RAW72_NATIVE_PARITY");
                                    parity++;if(forecast is not null)paritySupported++;
                                }
                                var used=rows.OrderBy(x=>x.State.Origin).TakeLast(72)
                                    .Where(x=>NativePartialPriceModel.Supports(x.State,mask)&&x.Label.Value(target).HasValue).ToArray();
                                if(forecast is not null&&(forecast.Samples!=used.Length||forecast.Days!=used.Select(x=>x.Label.AvailableAt/InfoDay).Distinct().Count()))
                                    throw new InvalidDataException("QUALIFICATION_SUPPORT_COUNT");
                                predictions.Add((mode,forecast,rows.Length,used.Length,used.Select(x=>x.Label.AvailableAt/InfoDay).Distinct().Count(),
                                    used.Length==0?null:(decimal?)(at-used.Min(x=>x.State.Origin))/InfoHour));
                            }
                            var outcome=panel.Label(state,h,end).Value(target);if(outcome is not decimal y)continue;
                            foreach(var q in predictions)
                            {
                                decimal? error=q.F is not { } f?null:target switch
                                {
                                    NativePriceComponent.Endpoint=>(f.Mean-y)*(f.Mean-y),
                                    NativePriceComponent.ObservedBarExtremaOrder=>(f.PositiveProbability-y)*(f.PositiveProbability-y),
                                    _=>Math.Abs(f.Mean-y)
                                };
                                parameters.Add(new(phase,h,target.ToString(),mask,q.Mode,local.Symbol,at,end,error,q.F,q.Raw,q.Eligible,q.Days,q.Oldest));
                                if(q.Mode=="RAW72"&&q.F is { } raw)
                                {
                                    var k=(phase,h,target.ToString(),mask,at/InfoDay,local.Symbol);
                                    if(!rawDaily.TryGetValue(k,out var score))rawDaily.Add(k,score=new());
                                    score.Add(raw,y,false);
                                }
                            }
                        }
                    }
                }
            }
            Console.WriteLine("QUALIFICATION_PARTIAL_SYMBOL_COMPLETE");
        }
        var rawSummary=rawDaily.GroupBy(x=>(x.Key.Phase,x.Key.H,x.Key.Target,x.Key.Mask)).Select(g=>
        {
            var days=g.GroupBy(x=>x.Key.Day).ToArray();
            decimal Average(Func<PartialPriceScore,decimal> v)=>days.Average(d=>d.Average(x=>v(x.Value)/x.Value.N));
            return new{g.Key.Phase,g.Key.H,g.Key.Target,g.Key.Mask,Days=days.Length,Observations=g.Sum(x=>x.Value.N),
                TrainingAppearances=g.Sum(x=>x.Value.Training),PartialPathEndpointTrainingAppearances=g.Sum(x=>x.Value.PartialTraining),
                DayBalancedMse=Average(x=>x.Mse),DayBalancedMae=Average(x=>x.Mae),DayBalancedPinball=Average(x=>x.Pinball),
                DayBalancedBrier=Average(x=>x.Brier),DayBalancedCoverage=Average(x=>x.Covered),DayBalancedSignedPrice=Average(x=>x.SignedPrice)};
        }).ToArray();
        var sensitivity=new List<object>();var selections=new List<object>();var selectedResults=new List<object>();
        QualificationLoss Loss(QualificationParam x)=>new(x.Phase,x.H,x.Mode,x.Symbol,x.At,x.AvailableAt,x.Error!.Value);
        foreach(var g in parameters.GroupBy(x=>(x.H,x.Target,x.Mask)))
        {
            var cells=g.GroupBy(x=>(x.Phase,x.Symbol,x.At)).ToArray();
            var common=cells.Where(c=>c.Count()==4&&c.All(x=>x.Error.HasValue)).SelectMany(x=>x).ToArray();
            foreach(var phase in g.GroupBy(x=>x.Phase))
                foreach(var mode in phase.GroupBy(x=>x.Mode))
                {
                    var known=mode.Where(x=>x.Error.HasValue).ToArray();
                    var paired=common.Where(x=>x.Phase==phase.Key&&x.Mode==mode.Key).ToArray();
                    sensitivity.Add(new{Phase=phase.Key,g.Key.H,g.Key.Target,g.Key.Mask,Mode=mode.Key,Requested=mode.Count(),
                        Supported=known.Length,CommonSupport=paired.Length,OwnLoss=BalancedLoss(known.Select(Loss)),PairedLoss=BalancedLoss(paired.Select(Loss)),
                        MeanRaw=mode.Average(x=>(decimal)x.RawCount),MeanEligible=mode.Average(x=>(decimal)x.EligibleCount),
                        MeanDistinctMaturityDays=mode.Average(x=>(decimal)x.EligibleDays),MeanOldestHours=mode.Average(x=>x.OldestHours)});
                }
            var evaluated=new List<(QualificationParam Selected,QualificationParam Raw,bool Common)>();
            int noPrior=0;
            foreach(var day in cells.GroupBy(x=>(x.Key.Phase,Day:x.Key.At/InfoDay)).OrderBy(x=>x.Key.Day))
            {
                // All parameter ranking uses earlier exposed data only. Freeze
                // the later phase choice at its boundary, not on its outcomes.
                long cut=day.Key.Phase=="LATER_EXPOSED"?p.EvaluationFrom:day.Key.Day*InfoDay;
                var train=common.Where(x=>x.Phase=="EARLIER_EXPOSED"&&x.AvailableAt<cut&&x.At<cut).ToArray();
                int days=train.Select(x=>x.At/InfoDay).Distinct().Count();
                if(days<3){noPrior+=day.Count();continue;}
                var ranking=QualificationModes.Select((mode,index)=>(Mode:mode,Index:index,
                    Error:BalancedLoss(train.Where(x=>x.Mode==mode).Select(Loss)))).OrderBy(x=>x.Error).ThenBy(x=>x.Index).ToArray();
                string chosen=ranking[0].Mode;
                selections.Add(new{g.Key.H,g.Key.Target,g.Key.Mask,day.Key.Phase,day.Key.Day,Selected=chosen,TrainingDays=days,
                    TrainingCommonObservations=train.Length/4,LatestMaturity=train.Max(x=>x.AvailableAt),Cut=cut,
                    FrozenLater=day.Key.Phase=="LATER_EXPOSED"});
                foreach(var cell in day)
                {
                    var a=cell.Single(x=>x.Mode==chosen);var b=cell.Single(x=>x.Mode=="RAW72");
                    evaluated.Add((a,b,cell.All(x=>x.Error.HasValue)));
                }
            }
            foreach(var phase in evaluated.GroupBy(x=>x.Selected.Phase))
            {
                var known=phase.Where(x=>x.Selected.Error.HasValue).ToArray();
                var paired=known.Where(x=>x.Raw.Error.HasValue).ToArray();
                var allCommon=paired.Where(x=>x.Common).ToArray();
                selectedResults.Add(new{g.Key.H,g.Key.Target,g.Key.Mask,Phase=phase.Key,Requested=phase.Count(),Supported=known.Length,
                    OwnLoss=BalancedLoss(known.Select(x=>Loss(x.Selected))),PairedRawObservations=paired.Length,
                    PairedRawLoss=BalancedLoss(paired.Select(x=>Loss(x.Raw))),PairedSelectedLoss=BalancedLoss(paired.Select(x=>Loss(x.Selected))),
                    CommonAllFourObservations=allCommon.Length,
                    DeltaVsRawBlocks=BlockUncertainty(paired.Select(x=>Loss(x.Selected) with{Loss=x.Selected.Error!.Value-x.Raw.Error!.Value})),
                    NoFallbackOnUnsupported=true,EarlierCellsWithoutPriorSupport=noPrior});
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=InformationQualificationStudy,
            SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(planPath),
            Amplitude=amplitude,PriorCalibration=calibration,InstrumentHeterogeneity=heterogeneity,
            Raw72NativeParityChecks=parity,Raw72NativeSupportedParity=paritySupported,Raw72OriginalScopeSummary=rawSummary,
            ParameterSensitivity=sensitivity,ParameterSelection=selections,WalkForward=selectedResults,
            EstimateTiming=cpu.Select(x=>new{Mode=x.Key,Seconds=(decimal)x.Value/Stopwatch.Frequency}).ToArray(),
            ParameterSelectedOnLaterEvaluation=false,CalibrationUsesOnlyPriorMatured=true,
            AllPeriodsAlreadyExposed=true,SeparateHorizons=true,MonetaryAttributionCertified=false,
            OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false},Json));
        return 0;
    }
}
