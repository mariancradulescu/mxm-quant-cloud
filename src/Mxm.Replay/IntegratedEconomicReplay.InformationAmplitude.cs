using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    sealed record AmplitudePair(string Phase,int Horizon,string Model,string Symbol,long At,long AvailableAt,decimal Prediction,decimal Outcome);
    sealed record AmplitudeMoments(decimal P,decimal Y,decimal P2,decimal PY,decimal Y2,decimal Mse,decimal Signed);
    static AmplitudeMoments AmplitudeAverage(IEnumerable<AmplitudePair> rows)
    {
        // Original #823 weighting: equal clocks per instrument/day, equal
        // instruments per day, then equal days. Never mix horizons.
        var days=rows.GroupBy(x=>x.At/InfoDay).Select(day=>
        {
            var per=day.GroupBy(x=>x.Symbol,StringComparer.Ordinal).Select(g=>new AmplitudeMoments(
                g.Average(x=>x.Prediction),g.Average(x=>x.Outcome),g.Average(x=>x.Prediction*x.Prediction),
                g.Average(x=>x.Prediction*x.Outcome),g.Average(x=>x.Outcome*x.Outcome),
                g.Average(x=>(x.Prediction-x.Outcome)*(x.Prediction-x.Outcome)),
                g.Average(x=>Math.Sign(x.Prediction)*x.Outcome))).ToArray();
            return new AmplitudeMoments(per.Average(x=>x.P),per.Average(x=>x.Y),per.Average(x=>x.P2),per.Average(x=>x.PY),
                per.Average(x=>x.Y2),per.Average(x=>x.Mse),per.Average(x=>x.Signed));
        }).ToArray();
        return new(days.Average(x=>x.P),days.Average(x=>x.Y),days.Average(x=>x.P2),days.Average(x=>x.PY),
            days.Average(x=>x.Y2),days.Average(x=>x.Mse),days.Average(x=>x.Signed));
    }
    public static int AmplitudeProof()
    {
        var p=new[]{new AmplitudePair("X",1,"M","A",InfoDay,InfoDay+1,1m,2m),
            new AmplitudePair("X",1,"M","A",InfoDay+2,InfoDay+3,2m,4m)};
        var a=AmplitudeAverage(p);
        if(a.P2!=2.5m||a.PY!=5m||a.Y2!=10m||a.Mse!=2.5m||a.PY/a.P2!=2m||
            a.Mse-a.Y2!=a.P2-2m*a.PY||AmplitudeAverage(p.Select(x=>x with {Prediction=2*x.Prediction})).Mse!=0m)
            throw new InvalidDataException("AMPLITUDE_LITERAL_ORACLE");
        Console.WriteLine("AMPLITUDE_LITERAL_ORACLE_OK");return 0;
    }
    public static int RunInformationAmplitudeAttribution(string planPath,string sourcePath,string output,bool qualification=false)
    {
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        EerInput input;using(var f=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(f,Json)!;
        if(p.Study!=InformationStudy||p.Start!=input.Start||p.End!=input.End||
            p.SourceProtocolSha256!=input.ProtocolSha256||p.EvidenceManifestSha256!=input.EvidenceManifestSha256)
            throw new InvalidDataException("AMPLITUDE_ORIGINAL_SOURCE_BINDING");
        var series=input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)).ToArray();
        var index=series.ToDictionary(s=>s.Symbol,s=>s.Bars.ToDictionary(b=>b.CloseAt),StringComparer.Ordinal);
        var pairs=new List<AmplitudePair>();
        var missing=new Dictionary<string,int>(StringComparer.Ordinal);
        var coverage=new Dictionary<(string Phase,int Horizon,string Status),int>();
        void Miss(string k)=>missing[k]=missing.GetValueOrDefault(k)+1;
        void Cover(string phase,int h,string k)
        {var key=(phase,h,k);coverage[key]=coverage.GetValueOrDefault(key)+1;}
        int clocks=0;
        var origins=series.SelectMany(s=>s.Bars.Select(b=>b.CloseAt)).Distinct()
            .Where(t=>t+EurOffset>=p.SelectionFrom&&t+EurOffset<p.End).OrderBy(t=>t);
        foreach(long origin in origins)
        {
            long at=origin+EurOffset;
            string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
            var prefix=NativeComplementarySources.ClosedSeries(series,at);
            foreach(var local in prefix)
            {
                if(local.Bars.Length<2||local.Bars[^1].CloseAt!=origin)continue; // no stale repeated anchor
                var b=local.Bars[^1];var prior=local.Bars[^2];
                if(prior.CloseAt!=b.OpenAt||b.Close<=0m){Miss("INVALID_LOCAL_ANCHOR");continue;}
                decimal range=Math.Max(b.High-b.Low,Math.Max(Math.Abs(b.High-prior.Close),Math.Abs(b.Low-prior.Close)));
                if(range<=0m){Miss("ZERO_RANGE");continue;}
                foreach(int h in new[]{1,2})
                {
                    long target=origin+h*InfoHour;
                    if(target>=p.End||at<p.EvaluationFrom&&target>=p.EvaluationFrom){Cover(phase,h,"RIGHT_CENSORED_OR_CROSS_PHASE");continue;}
                    // Fit and freeze all candidate values before reading target label.
                    // This existing native model supplies the identical aligned history to both masks.
                    var data=NativeComplementarySources.Observations(prefix,local.Symbol,at,h);
                    NativeSourceForecast? own=null,full=null;
                    decimal zeroLoss=0m,probability=0m,up=0m,down=0m,drift=0m;
                    string? selected=null;
                    if(data is { } d)
                    {
                        own=NativeComplementarySources.Estimate(d.Rows,d.Target,at,0,h,d.Range);
                        full=NativeComplementarySources.Estimate(d.Rows,d.Target,at,7,h,d.Range);
                        if(own is not null&&full is not null)
                        {
                            var maturedRows=d.Rows.Where(x=>x.At<x.AvailableAt&&x.AvailableAt<at).OrderBy(x=>x.At).TakeLast(72).ToArray();
                            var dates=maturedRows.Select(x=>x.AvailableAt/InfoDay).Distinct().OrderBy(x=>x).ToArray();
                            long split=dates[^2]*InfoDay;
                            var val=maturedRows.Where(x=>x.At>=split&&x.AvailableAt>=split).GroupBy(x=>x.AvailableAt/InfoDay).ToArray();
                            zeroLoss=val.Average(g=>g.Average(x=>x.Outcome*x.Outcome))/h;
                            probability=val.Average(g=>g.Average(x=>x.Outcome>0m?1m:0m));
                            up=val.Average(g=>g.Average(x=>x.Favorable));down=val.Average(g=>g.Average(x=>x.Adverse));
                            drift=maturedRows.GroupBy(x=>x.AvailableAt/InfoDay).Average(g=>g.Average(x=>x.Outcome));
                            if(own.LatestAvailableAt>=at||full.LatestAvailableAt>=at||d.Range!=range)
                                throw new InvalidDataException("INFORMATION_CAUSAL_OR_SCALE_BINDING");
                            selected=ChooseInformation(zeroLoss,own.ValidationLoss,full.ValidationLoss);
                        }
                    }
                    if(!index[local.Symbol].TryGetValue(target,out var terminal)||terminal.OpenAt!=target-InfoHour||terminal.Close<=0m)
                    {Cover(phase,h,"ENDPOINT_UNKNOWN");continue;}
                    decimal y=(terminal.Close-b.Close)/range;
                    var path=Enumerable.Range(1,h).Select(j=>index[local.Symbol].GetValueOrDefault(origin+j*InfoHour)).ToArray();
                    bool complete=path.Select((v,j)=>v is not null&&v.OpenAt==origin+j*InfoHour&&v.CloseAt==origin+(j+1)*InfoHour&&v.Low>0m&&v.High>=v.Low).All(x=>x);
                    decimal? favorable=complete?Math.Max(0m,(path.Max(v=>v!.High)-b.Close)/range):null;
                    decimal? adverse=complete?Math.Max(0m,(b.Close-path.Min(v=>v!.Low))/range):null;
                    Cover(phase,h,complete?"ENDPOINT_AND_PATH_KNOWN":"ENDPOINT_KNOWN_PATH_UNKNOWN");
                    if(selected is null||own is null||full is null)
                    {Cover(phase,h,"ENDPOINT_KNOWN_MODEL_UNSUPPORTED");continue;}
                    Cover(phase,h,"COMMON_MODEL_ENDPOINT_SUPPORT");
                    void Add(string name,decimal mean,decimal prob,decimal f,decimal a,string? chosen=null)
                    {
                        pairs.Add(new(phase,h,name,local.Symbol,at,target,mean,y));
                    }
                    Add("ZERO_MOVEMENT_PRIOR_FREQUENCY",0m,probability,up,down);
                    Add("PAST_DRIFT",drift,probability,up,down);
                    Add("LOCAL",own.Mean,own.PositiveFraction,own.Favorable,own.Adverse);
                    Add("FULL",full.Mean,full.PositiveFraction,full.Favorable,full.Adverse);
                    if(selected=="ZERO")Add("CAUSAL_REFERENCE_COMPETITION",0m,probability,up,down,selected);
                    else
                    {
                        var chosen=selected=="LOCAL"?own:full;
                        Add("CAUSAL_REFERENCE_COMPETITION",chosen.Mean,chosen.PositiveFraction,chosen.Favorable,chosen.Adverse,selected);
                    }
                }
            }
            if(++clocks%96==0)Console.WriteLine("INFORMATION_CLOCKS "+clocks);
        }

        if(qualification)return RunInformationQualification(p,input,series,pairs,sourcePath,planPath,output);
        var summaries=new List<object>();var daysOut=new List<object>();
        foreach(var model in pairs.GroupBy(x=>(x.Horizon,x.Model)))
        {
            var adjusted=new List<AmplitudePair>();var matched=new List<AmplitudePair>();
            foreach(var day in model.GroupBy(x=>x.At/InfoDay).OrderBy(g=>g.Key))
            {
                long cut=day.Key*InfoDay;
                var train=model.Where(x=>x.AvailableAt<cut&&x.At<cut).ToArray();
                if(train.Length==0)continue;
                var t=AmplitudeAverage(train);
                if(t.P2==0m)
                {daysOut.Add(new{model.Key.Horizon,model.Key.Model,Day=day.Key,Training=train.Length,Status="ZERO_DENOMINATOR"});continue;}
                decimal alpha=t.PY/t.P2;
                var blocks=train.GroupBy(x=>x.At/InfoDay).Select(g=>AmplitudeAverage(g)).ToArray();
                decimal? se=blocks.Length<2?null:(decimal)Math.Sqrt((double)(blocks.Sum(x=>(x.PY-alpha*x.P2)*(x.PY-alpha*x.P2))/(blocks.Length*(blocks.Length-1m))))/t.P2;
                daysOut.Add(new{model.Key.Horizon,model.Key.Model,Day=day.Key,Training=train.Length,TrainingDays=blocks.Length,
                    LatestMaturity=train.Max(x=>x.AvailableAt),Alpha=alpha,DayBlockDeltaMethodSe=se,Status="PRIOR_MATURED_ONLY"});
                foreach(var row in day){matched.Add(row);adjusted.Add(row with {Prediction=alpha*row.Prediction});}
            }
            foreach(var phase in model.GroupBy(x=>x.Phase))
            {
                var a=AmplitudeAverage(phase);decimal delta=a.Mse-a.Y2,rhs=a.P2-2m*a.PY;
                if(Math.Abs(delta-rhs)>.000000000000000000000001m)throw new InvalidDataException("AMPLITUDE_EXACT_IDENTITY");
                var before=matched.Where(x=>x.Phase==phase.Key).ToArray();var after=adjusted.Where(x=>x.Phase==phase.Key).ToArray();
                summaries.Add(new{Phase=phase.Key,model.Key.Horizon,model.Key.Model,Observations=phase.Count(),Mse=a.Mse,ZeroMse=a.Y2,
                    MeanPrediction=a.P,MeanOutcome=a.Y,PredictionSecondMoment=a.P2,CrossMoment=a.PY,PredictionVariance=a.P2-a.P*a.P,
                    OutcomeVariance=a.Y2-a.Y*a.Y,Covariance=a.PY-a.P*a.Y,Bias=a.P-a.Y,DeltaMse=delta,
                    IdentityResidual=delta-rhs,RetrospectiveDiagnosticAlpha=a.P2>0m?a.PY/a.P2:(decimal?)null,
                    SignedPrice=a.Signed,ProspectiveMatched=before.Length,
                    ProspectiveOriginalMse=before.Length>0?AmplitudeAverage(before).Mse:(decimal?)null,
                    ProspectiveAdjustedMse=after.Length>0?AmplitudeAverage(after).Mse:(decimal?)null,
                    ProspectiveZeroMse=before.Length>0?AmplitudeAverage(before).Y2:(decimal?)null});
            }
        }
        // Parameter diagnosis of existing #826 model, not a new estimator.
        // Fixed sensitivity probes: original raw72, raw36, 72 elapsed hours,
        // and last 72 eligible labels. Separate own and common-support results.
        var panel=new NativePartialPricePanel(series);
        var parameterRows=new List<(string Phase,int H,string Target,int Mask,string Mode,long At,string Symbol,decimal? Error,int Samples,long? Oldest)>();
        foreach(var local in series)
        {
            var states=local.Bars.OrderBy(b=>b.CloseAt).Select(b=>panel.State(local.Symbol,b.CloseAt,b.CloseAt+EurOffset)).OfType<NativePartialPriceState>().ToArray();
            foreach(int h in new[]{1,2})
            {
                var history=states.Where(s=>s.Origin+h*InfoHour<input.End).Select(s=>new NativePartialPriceRow(s,panel.Label(s,h,s.Origin+h*InfoHour))).ToArray();
                for(int i=0;i<states.Length;i++)
                {
                    var state=states[i];long at=state.Origin+EurOffset,end=state.Origin+h*InfoHour;
                    if(at<p.SelectionFrom||at>=p.End||end>=p.End||at<p.EvaluationFrom&&end>=p.EvaluationFrom)continue;
                    string phase=at<p.EvaluationFrom?"EARLIER_EXPOSED":"LATER_EXPOSED";
                    var matured=history.Take(i).Where(x=>x.Label.AvailableAt<at).ToArray();
                    var orig=history.Skip(Math.Max(0,i-74)).Take(Math.Min(i,74)).Where(x=>x.Label.AvailableAt<at).TakeLast(72).ToArray();
                    foreach(var target in new[]{NativePriceComponent.Endpoint,NativePriceComponent.Favorable,NativePriceComponent.Adverse})
                    {
                        var outcome=panel.Label(state,h,end).Value(target);if(outcome is null)continue;
                        foreach(int mask in new[]{0,7})
                        {
                            var eligible=matured.Where(x=>NativePartialPriceModel.Supports(x.State,mask)&&x.Label.Value(target).HasValue).TakeLast(72).ToArray();
                            foreach(var (mode,rows) in new[]{("RAW72",orig),("RAW36",orig.TakeLast(36).ToArray()),
                                ("ELAPSED72H",matured.Where(x=>x.State.Origin>=state.Origin-72*InfoHour).ToArray()),("VALID72",eligible)})
                            {
                                var f=NativePartialPriceModel.Estimate(rows,state,at,target,mask,mask,NativePartialHistorySelection.HistoricalRaw72);
                                decimal? err=f is null?null:target==NativePriceComponent.Endpoint?
                                    (f.Mean-outcome.Value)*(f.Mean-outcome.Value):Math.Abs(f.Mean-outcome.Value);
                                parameterRows.Add((phase,h,target.ToString(),mask,mode,at,local.Symbol,err,f?.Samples??0,
                                    f is null?null:rows.Where(x=>NativePartialPriceModel.Supports(x.State,mask)&&x.Label.Value(target).HasValue).Select(x=>(long?)x.State.Origin).Min()));
                            }
                        }
                    }
                }
            }
        }
        var par=new List<object>();
        foreach(var cohort in parameterRows.GroupBy(x=>(x.Phase,x.H,x.Target,x.Mask)))
        {
            var paired=cohort.GroupBy(x=>(x.At,x.Symbol)).Where(g=>g.Count()==4&&g.All(x=>x.Error.HasValue)).SelectMany(g=>g).ToArray();
            decimal? Loss(IEnumerable<(string Phase,int H,string Target,int Mask,string Mode,long At,string Symbol,decimal? Error,int Samples,long? Oldest)> values)
            {
                var rows=values.Where(x=>x.Error.HasValue).ToArray();if(rows.Length==0)return null;
                return rows.GroupBy(x=>x.At/InfoDay).Average(d=>d.GroupBy(x=>x.Symbol).Average(s=>s.Average(x=>x.Error!.Value)));
            }
            foreach(var mode in cohort.GroupBy(x=>x.Mode))
            {
                var common=paired.Where(x=>x.Mode==mode.Key).ToArray();
                par.Add(new{cohort.Key.Phase,cohort.Key.H,cohort.Key.Target,cohort.Key.Mask,Mode=mode.Key,EligibleOutcomes=mode.Count(),
                    Supported=mode.Count(x=>x.Error.HasValue),MeanTrainingSamples=mode.Where(x=>x.Error.HasValue).Select(x=>(decimal?)x.Samples).DefaultIfEmpty(null).Average(),
                    OwnLoss=Loss(mode),PairedObservations=common.Length,PairedLoss=Loss(common),
                    MeanOldestAgeHours=mode.Where(x=>x.Oldest.HasValue).Select(x=>(decimal?)(x.At-x.Oldest!.Value)/InfoHour).DefaultIfEmpty(null).Average()});
            }
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study="OWNER_INFORMATION_AMPLITUDE_DIAGNOSTIC_1",
            OriginalStudy=InformationStudy,SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(planPath),
            Summaries=summaries,DailyPriorCalibration=daysOut,ParameterSensitivity=par,NoOriginalEconomicReplay=true,
            OriginalFundingCoverageNotReplayed=true,ParameterSelectedOnEvaluation=false,IndependentConfirmation=false,Orders=0,CloudActivated=false},Json));
        return 0;
    }
}
