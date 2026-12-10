using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    const string ExecutionUtilityStudy="OWNER_NATIVE_EXECUTION_UTILITY_1";
    sealed record QManifest(SSource[] Sources,string FrozenDirectory,string Study,string? PriorPartialDirectory=null);
    sealed record QSavedUtility(string Model,string Symbol,int H,long At,string TargetKey,NativeActionUtilityEstimate? Estimate);
    sealed record QShard(string File,int Rows,string Sha256);
    sealed record QTarget(string Model,string Symbol,int H,long At,string Role,NativeEconomicAction Action,
        NativeEconomicActionOutcome? Outcome,string Status);
    static T[] QRead<T>(string directory,string prefix)
    {
        var index=JsonSerializer.Deserialize<QShard[]>(File.ReadAllBytes(Path.Combine(directory,prefix+"-index.json")),Json)!;
        var rows=new List<T>();
        foreach(var shard in index)
        {
            if(Path.GetFileName(shard.File)!=shard.File)throw new InvalidDataException("CONTROL_SHARD_NAME");
            string file=Path.Combine(directory,shard.File);
            if(FactorialFileSha(file)!=shard.Sha256)throw new InvalidDataException("CONTROL_FROZEN_SHARD_HASH");
            var part=JsonSerializer.Deserialize<T[]>(File.ReadAllBytes(file),Json)!;
            if(part.Length!=shard.Rows)throw new InvalidDataException("CONTROL_FROZEN_SHARD_ROWS");
            rows.AddRange(part);
        }
        return rows.ToArray();
    }
    static long? QSupportedRefusal(QTarget t,EerInput input,EerEvidence evidence,EerMarket market,long[] clocks)
    {
        if(t.Status!="CONDITIONAL_FILL_GEOMETRY_DECLINED_NO_EXECUTION_LABEL")return null;
        var a=t.Action;var decision=NCurrent(evidence,market,a.DecisionAt,2,a.Side);
        if(decision is null)return null;
        int i=Array.BinarySearch(clocks,a.DecisionAt);i=i>=0?i+1:~i;
        for(;i<clocks.Length&&clocks[i]<a.DiagnosticHorizonAt;i++)
            if(NCurrent(evidence,market,clocks[i],2,a.Side) is { } q)
            {
                var bracket=NativeExecutableEconomics.Bracket(q,a.Side,a.Units,a.Stop,a.Target,
                    decision.LiquidationSlippagePerSide??0m,q.LiquidationSlippagePerSide??0m);
                if(a.Side*(bracket.Entry-a.Stop)>0m&&a.Side*(a.Target-bracket.Entry)>0m&&bracket.RiskEur>0m)
                    throw new InvalidDataException("CONTROL_FROZEN_REFUSAL_NOT_REPRODUCED");
                return clocks[i];
            }
        return null;
    }
    static object QBookComparison(string frozenDirectory,string directory,string model,string policy,int cost)
    {
        using var a=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(frozenDirectory,"book-"+model+"-S"+cost+".json")));
        using var b=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,"book-"+policy+"-S"+cost+".json")));
        var old=a.RootElement.GetProperty("Closed").EnumerateArray().ToDictionary(x=>NPositionOrigin(x.GetProperty("PositionId").GetString()!));
        var now=b.RootElement.GetProperty("Closed").EnumerateArray().ToDictionary(x=>NPositionOrigin(x.GetProperty("PositionId").GetString()!));
        var common=old.Keys.Intersect(now.Keys).ToArray();var removed=old.Keys.Except(now.Keys).ToArray();var added=now.Keys.Except(old.Keys).ToArray();
        decimal Net(JsonElement x)=>x.GetProperty("NetEur").GetDecimal();
        decimal Gross(JsonElement x)=>x.GetProperty("GrossEur").GetDecimal();
        return new{Model=model,Policy=policy,Cost=cost,CommonOrigins=common.Length,OriginalOnlyOrigins=removed.Length,NewOnlyOrigins=added.Length,
            CommonNetDelta=common.Sum(k=>Net(now[k])-Net(old[k])),OriginalOnlyNet=removed.Sum(k=>Net(old[k])),
            NewOnlyNet=added.Sum(k=>Net(now[k])),CommonGrossDelta=common.Sum(k=>Gross(now[k])-Gross(old[k])),
            OriginalOnlyPositive=removed.Count(k=>Net(old[k])>0m),OriginalOnlyNegative=removed.Count(k=>Net(old[k])<0m),
            OriginalOnlyPositiveNet=removed.Where(k=>Net(old[k])>0m).Sum(k=>Net(old[k])),
            OriginalOnlyNegativeNet=removed.Where(k=>Net(old[k])<0m).Sum(k=>Net(old[k])),
            ComparisonIsNotPureInformationAttribution=true,OriginalPolicyReplayed=false};
    }
    static object QRecoverFrozenEquity(EerInput input,EerEvidence evidence,EerProtectionTape tape,string frozen,string outputDirectory,string? partial=null)
    {
        var reports=new List<object>();
        var grid=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).ToHashSet();
        foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
        foreach(int cost in new[]{0,2})
        {
            using var book=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(frozen,"book-"+model+"-S"+cost+".json")));
            string? prior=partial is null?null:Path.Combine(partial,"frozen-equity-"+model+"-S"+cost+".json");
            if(prior is not null&&File.Exists(prior))
            {
                using var saved=JsonDocument.Parse(File.ReadAllBytes(prior));
                var recoveredRows=saved.RootElement.EnumerateArray().ToDictionary(x=>x.GetProperty("At").GetInt64());
                int oldUnknown=0,recoveredCount=0;decimal savedPeak=300m,savedDd=0m;
                foreach(var point in book.RootElement.GetProperty("Curve").EnumerateArray())
                {
                    decimal? equity=point.GetProperty("ConditionalEquityEur").ValueKind==JsonValueKind.Number?
                        point.GetProperty("ConditionalEquityEur").GetDecimal():null;
                    if(!equity.HasValue)
                    {
                        oldUnknown++;
                        if(!recoveredRows.TryGetValue(point.GetProperty("At").GetInt64(),out var row))
                            throw new InvalidDataException("CONTROL_REUSED_EQUITY_CLOCK_MISSING");
                        if(row.GetProperty("RecoveredEquity").ValueKind==JsonValueKind.Number)
                        {equity=row.GetProperty("RecoveredEquity").GetDecimal();recoveredCount++;}
                    }
                    if(equity is decimal current){savedPeak=Math.Max(savedPeak,current);savedDd=Math.Max(savedDd,(savedPeak-current)/savedPeak);}
                }
                if(recoveredRows.Count!=oldUnknown)throw new InvalidDataException("CONTROL_REUSED_EQUITY_POPULATION");
                File.Copy(prior,Path.Combine(outputDirectory,Path.GetFileName(prior)));
                reports.Add(new{Model=model,Cost=cost,OriginalUnknownClocks=oldUnknown,
                    RecoveredConditionalEquityClocks=recoveredCount,RemainingUnknownClocks=oldUnknown-recoveredCount,
                    OriginalKnownFramesCompared=(int?)null,MaximumKnownFrameDelta=(decimal?)null,
                    OriginalKnownFrameValidationPassedBeforePriorFailure=true,
                    PriorKnownFrameCountersNotConserved=true,ReusedConservedRows=true,
                    MaximumReconstructedSampledDrawdown=savedDd,ReconstructedSampledPeak=savedPeak,
                    ContinuousPeakUpperBoundKnown=false,ContinuousDrawdownCertified=false,
                    OriginalCashFillsFundingAndPoliciesUnchanged=true,OriginalPolicyReplayed=false});
                continue;
            }
            var fills=book.RootElement.GetProperty("Fills").EnumerateArray().ToArray();
            var opens=fills.Where(x=>x.GetProperty("Kind").GetString()=="OPEN_FILL").ToArray();
            var closes=fills.Where(x=>x.GetProperty("Kind").GetString()=="CLOSE_FILL").ToDictionary(x=>x.GetProperty("Id").GetString()!,x=>x.GetProperty("At").GetInt64());
            var rows=new List<object>();int unknown=0,recovered=0,knownCompared=0;decimal peak=300m,drawdown=0m,maxKnownDelta=0m;
            foreach(var point in book.RootElement.GetProperty("Curve").EnumerateArray())
            {
                long at=point.GetProperty("At").GetInt64();
                decimal? original=point.GetProperty("ConditionalEquityEur").ValueKind==JsonValueKind.Number?
                    point.GetProperty("ConditionalEquityEur").GetDecimal():null;
                bool funding=point.GetProperty("FundingKnown").GetBoolean();
                var held=opens.Where(x=>x.GetProperty("At").GetInt64()<=at&&
                    (!closes.TryGetValue(x.GetProperty("Id").GetString()!,out long close)||close>at)).ToArray();
                var marks=new List<object>();decimal floating=0m;bool complete=true;
                foreach(var p in held)
                {
                    string id=p.GetProperty("Id").GetString()!;var origin=NPositionOrigin(id);
                    var market=input.Markets.Single(m=>m.Market.Name==origin.Symbol);
                    string status="ORIGINAL_GRID_MONETARY_FRAME";
                    var q=grid.Contains(at)?NCurrent(evidence,market,at,cost):SCurrent(evidence,tape,market,at,cost,0,out status);
                    if(q is null)q=SCurrent(evidence,tape,market,at,cost,0,out status,valuationOnly:true);
                    decimal? value=q is null?null:NativeExecutableEconomics.LiquidationIncremental(q,p.GetProperty("Side").GetInt32(),
                        p.GetProperty("Units").GetDecimal(),p.GetProperty("Price").GetDecimal());
                    if(value is decimal v)floating+=v;else complete=false;
                    marks.Add(new{Id=id,Symbol=origin.Symbol,Value=value,Status=status,CurrentExecutabilityCertified=false});
                }
                decimal? reconstructed=funding&&complete?point.GetProperty("CashEur").GetDecimal()+floating:null;
                if(original is decimal before&&reconstructed is decimal after)
                {
                    knownCompared++;decimal delta=Math.Abs(after-before);maxKnownDelta=Math.Max(maxKnownDelta,delta);
                    if(delta>1e-14m)throw new InvalidDataException("CONTROL_ORIGINAL_KNOWN_EQUITY_READBACK/"+model+"/"+cost+"/"+at+"/"+delta);
                }
                decimal? equity=original??reconstructed;
                if(original is null)
                {
                    unknown++;if(reconstructed.HasValue)recovered++;
                    rows.Add(new{At=at,Held=held.Length,FundingKnown=funding,AllMarksSupported=complete,RecoveredEquity=reconstructed,Marks=marks});
                }
                if(equity is decimal current)
                {
                    peak=Math.Max(peak,current);
                    drawdown=Math.Max(drawdown,(peak-current)/peak);
                }
            }
            File.WriteAllBytes(Path.Combine(outputDirectory,"frozen-equity-"+model+"-S"+cost+".json"),JsonSerializer.SerializeToUtf8Bytes(rows,Json));
            reports.Add(new{Model=model,Cost=cost,OriginalUnknownClocks=unknown,RecoveredConditionalEquityClocks=recovered,
                RemainingUnknownClocks=unknown-recovered,OriginalKnownFramesCompared=knownCompared,MaximumKnownFrameDelta=maxKnownDelta,
                MaximumReconstructedSampledDrawdown=drawdown,ReconstructedSampledPeak=peak,ContinuousPeakUpperBoundKnown=false,
                ContinuousDrawdownCertified=false,OriginalCashFillsFundingAndPoliciesUnchanged=true,OriginalPolicyReplayed=false});
        }
        return reports;
    }

    public static int RunExecutionUtilityStudy(string manifestPath,string output)
    {
        var watch=Stopwatch.StartNew();
        var manifest=JsonSerializer.Deserialize<QManifest>(File.ReadAllBytes(manifestPath),Json)!;
        if(manifest.Study!=ExecutionUtilityStudy)throw new InvalidDataException("CONTROL_REGISTERED_MANIFEST");
        string dir=Path.GetDirectoryName(Path.GetFullPath(output))!;Directory.CreateDirectory(dir);
        var results=new List<object>();
        foreach(var spec in manifest.Sources)
        {
            if(FactorialFileSha(spec.Source)!=spec.SourceSha256)throw new InvalidDataException("CONTROL_SOURCE_HASH");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            var evidence=new EerEvidence(input);using var tape=new EerProtectionTape(spec.TickDirectory);
            var funding=new EerEvidence(input){ValuationTape=tape,MarketTimeFx=true};
            var panel=new NativePartialPricePanel(input.Markets.Select(m=>new NativeSourceSeries(m.Market.Name,m.Market.OfficialAssetClass,m.Market.H1)));
            var markets=input.Markets.ToDictionary(x=>x.Market.Name,StringComparer.Ordinal);
            var clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(x=>x).ToArray();
            string frozen=Path.Combine(manifest.FrozenDirectory,spec.Label);
            var forecasts=QRead<XScored>(frozen,"forecasts").OrderBy(x=>x.At).ThenBy(x=>x.Symbol,StringComparer.Ordinal).ThenBy(x=>x.H).ThenBy(x=>x.Model,StringComparer.Ordinal).ToArray();
            var targets=QRead<QTarget>(frozen,"targets").ToDictionary(x=>(x.Model,x.Symbol,x.H,x.At));
            if(forecasts.Length!=targets.Count)throw new InvalidDataException("CONTROL_FORECAST_TARGET_CARDINALITY");
            string? partial=manifest.PriorPartialDirectory is null?null:Path.Combine(manifest.PriorPartialDirectory,spec.Label);
            var savedUtility=partial is not null&&File.Exists(Path.Combine(partial,"utility-index.json"))?
                QRead<QSavedUtility>(partial,"utility").ToDictionary(x=>(x.Model,x.Symbol,x.H,x.At)):null;
            if(savedUtility is not null&&savedUtility.Count!=forecasts.Length)throw new InvalidDataException("CONTROL_REUSED_UTILITY_POPULATION");
            var feedback=new Dictionary<(string Model,string Key),List<NativeActionUtilityFeedback>>();
            var refusals=new List<object>();var sourceRows=new List<NRow>();var calibration=new List<object>();
            var labelByModel=new Dictionary<(string,int),JPath[]>();
            foreach(var market in input.Markets)
            {
                var bars=market.Market.H1.ToDictionary(b=>b.CloseAt);
                var states=market.Market.H1.Select(b=>panel.State(market.Market.Name,b.CloseAt,b.CloseAt+EurOffset))
                    .OfType<NativePartialPriceState>().OrderBy(x=>x.Origin).ToArray();
                foreach(int h in new[]{1,2})labelByModel[(market.Market.Name,h)]=states.Where(x=>x.Origin+h*InfoHour<input.End)
                    .Select(x=>JReadPath(panel,bars,x,h)).OfType<JPath>().ToArray();
            }
            // Preload conserved outcomes; the Core fit enforces AvailableAt < decision.
            // No old model is refitted and no old portfolio policy is rerun.
            if(savedUtility is not null)refusals.AddRange(QRead<JsonElement>(partial!,"supported-refusals").Cast<object>());
            foreach(var f in forecasts.Where(_=>savedUtility is null))
            {
                var t=targets[(f.Model,f.Symbol,f.H,f.At)];
                if(t.Action.SourceIdentity!=spec.SourceSha256||t.Action.ComparableTargetKey!=f.Forecast.TargetKey||
                    t.Action.Identity!=t.Outcome?.Action.Identity&&t.Outcome is not null)
                    throw new InvalidDataException("CONTROL_FROZEN_ECONOMIC_IDENTITY");
                NativeActionUtilityFeedback? row=null;
                if(t.Outcome is {Net:{ } net,ProtectionPathComplete:true,FundingComplete:true} y)
                    row=new(t.Action.Identity,t.Action.ComparableTargetKey,t.Action.DecisionAt,y.AvailableAt,f.Forecast.Net,net,true,false,true,true) {
                        OccupiedMarginEurHours=y.MarginEurHours+(NCurrent(evidence,markets[f.Symbol],f.At,2)!.MarginPerUnit*t.Action.Units)*
                            (y.OpenedAt-t.Action.DecisionAt)/3600000m};
                else if(QSupportedRefusal(t,input,evidence,markets[f.Symbol],clocks) is long refused)
                {
                    row=new(t.Action.Identity,t.Action.ComparableTargetKey,t.Action.DecisionAt,refused,f.Forecast.Net,0m,false,true,true,true) {
                        OccupiedMarginEurHours=(NCurrent(evidence,markets[f.Symbol],f.At,2)!.MarginPerUnit*t.Action.Units)*
                            (refused-t.Action.DecisionAt)/3600000m};
                    refusals.Add(new{f.Model,f.Symbol,f.H,f.At,AvailableAt=refused,ActionIdentity=t.Action.Identity,
                        Reason=t.Status,ExecutionCashNet=0m,PendingCapitalOpportunityCostUnpriced=true});
                }
                if(row is null)continue;
                if(!feedback.TryGetValue((f.Model,row.TargetKey),out var list))feedback.Add((f.Model,row.TargetKey),list=new());
                list.Add(row);
            }
            var utilityCounts=new Dictionary<string,int>();
            foreach(var f in forecasts)
            {
                var market=markets[f.Symbol];var t=targets[(f.Model,f.Symbol,f.H,f.At)];
                var state=panel.State(f.Symbol,t.Action.Origin,f.At)??throw new InvalidDataException("CONTROL_CAUSAL_STATE");
                var paths=labelByModel[(f.Symbol,f.H)].Where(p=>p.AvailableAt+EurOffset<f.At&&p.State.Origin<state.Origin).TakeLast(168).ToArray();
                var g=JEstimate(JWeights(paths,state,false),f.Side,f.Target,f.Risk);
                if(t.Action.Stop!=state.Anchor-f.Side*f.Risk*state.Scale||
                    t.Action.Target!=state.Anchor+f.Side*f.Target*state.Scale)
                    throw new InvalidDataException("CONTROL_LITERAL_FROZEN_GEOMETRY_IDENTITY");
                if(g.Target!=f.Target||g.Risk!=f.Risk||f.Forecast.LatestAvailableAt>=f.At)throw new InvalidDataException("CONTROL_FROZEN_GEOMETRY_OR_CUTOFF");
                var n=f.Forecast;
                var forecast=new NForecast(g with {ExpectedBars=n.MeanHeldHours},n.Gross,n.Spread,n.Slippage,n.Conversion,n.Commission,n.Funding,
                    n.Net,n.MeanUncertainty,n.MeanLoss,n.ObservedWorstLoss,n.Rows,n.Days,n.LatestAvailableAt);
                string riskPolicy=f.Model+"_RISK",utilityPolicy=f.Model+"_UTILITY_RISK";
                var risk=TRow(evidence,market,state,f.H,f.Phase,riskPolicy,forecast,0m,null,null);
                if(risk.Selected!=f.Selected)throw new InvalidDataException("CONTROL_ORIGINAL_SELECTION_READBACK");
                sourceRows.Add(risk);
                NativeActionUtilityEstimate? estimate;
                if(savedUtility is not null)
                {
                    var saved=savedUtility[(f.Model,f.Symbol,f.H,f.At)];
                    if(saved.TargetKey!=n.TargetKey||saved.Estimate is { } e&&
                        (e.TargetKey!=n.TargetKey||e.At!=f.At||e.LatestAvailableAt>=f.At))
                        throw new InvalidDataException("CONTROL_REUSED_UTILITY_IDENTITY_OR_MATURITY");
                    estimate=saved.Estimate;
                }
                else estimate=NativeActionDecisionUtility.Estimate(feedback.GetValueOrDefault((f.Model,n.TargetKey))??new(),n.TargetKey,f.At,n.Net);
                decimal? intention=estimate?.IntentionExpectedNet;
                var uf=forecast with {ExpectedIntentValue=estimate?.ExpectedOccupiedMarginEurHours is >0m?intention:decimal.MinValue,
                    ExpectedCapitalHours=estimate?.ExpectedOccupiedMarginEurHours,
                    LatestEvidenceAt=Math.Max(forecast.LatestEvidenceAt,estimate?.LatestAvailableAt??0L),
                    ObservedWorstLoss=Math.Max(forecast.ObservedWorstLoss,estimate?.WorstObservedLoss??0m)};
                var utility=TRow(evidence,market,state,f.H,f.Phase,utilityPolicy,uf,0m,null,null);
                sourceRows.Add(utility);
                if(estimate is not null)
                {
                    utilityCounts[f.Model]=utilityCounts.GetValueOrDefault(f.Model)+1;
                    if(savedUtility is null&&f.At/InfoHour%24==0&&NativeActionDecisionUtility.Estimate((feedback.GetValueOrDefault((f.Model,n.TargetKey))??new()).AsEnumerable().Reverse(),n.TargetKey,f.At,n.Net)!=estimate)
                        throw new InvalidDataException("CONTROL_UTILITY_STATELESS_PARITY");
                }
                calibration.Add(new{f.Model,f.Symbol,f.H,f.At,f.Phase,f.Role,n.TargetKey,RawConditionalNet=n.Net,
                    OriginalHeuristicScore=n.Lower,ExpectedIntentValue=intention,Estimate=estimate,
                    RawSelected=f.Selected,UtilitySelected=utility.Selected,
                    ActualConditionalNet=f.ActualNet,ActualAvailableAt=f.ActualAvailableAt,
                    ConditionalTargetSupport=t.Outcome?.MatureAt(input.End)==true,SupportedRefusal=t.Status=="CONDITIONAL_FILL_GEOMETRY_DECLINED_NO_EXECUTION_LABEL"});
            }

            var pairedMetrics=calibration.Select(x=>JsonSerializer.SerializeToElement(x,Json))
                .GroupBy(x=>(Model:x.GetProperty("Model").GetString(),Phase:x.GetProperty("Phase").GetString(),H:x.GetProperty("H").GetInt32()))
                .Select(g=>{
                    var a=g.Where(x=>x.GetProperty("Estimate").ValueKind==JsonValueKind.Object&&
                        x.GetProperty("ActualConditionalNet").ValueKind==JsonValueKind.Number).ToArray();
                    decimal Y(JsonElement x)=>x.GetProperty("ActualConditionalNet").GetDecimal();
                    return new {g.Key.Model,g.Key.Phase,g.Key.H,ComparableExecutedActions=a.Length,
                        DistinctOrigins=a.Select(x=>(x.GetProperty("Symbol").GetString(),x.GetProperty("At").GetInt64())).Distinct().Count(),
                        RawConditionalMse=a.Length==0?(decimal?)null:a.Average(x=>JSq(x.GetProperty("RawConditionalNet").GetDecimal()-Y(x))),
                        CalibratedConditionalMse=a.Length==0?(decimal?)null:a.Average(x=>JSq(x.GetProperty("Estimate").GetProperty("ConditionalExpectedNet").GetDecimal()-Y(x))),
                        DecisionChanges=a.Count(x=>x.GetProperty("RawSelected").GetBoolean()!=x.GetProperty("UtilitySelected").GetBoolean()),
                        IsolatedSignedDecisionValue=a.Sum(x=>((x.GetProperty("UtilitySelected").GetBoolean()?1m:0m)-
                            (x.GetProperty("RawSelected").GetBoolean()?1m:0m))*Y(x)),
                        SameCurrentActionAndOutcome=true,OwnLegitimateCausalCalibrationSupport=true,
                        OriginalTrainingOriginsNotRefitted=true,IsolatedValueIsNotPortfolioProfit=true,NoIndependentOriginsAcrossH=true};
                }).ToArray();
            string local=Path.Combine(dir,spec.Label);Directory.CreateDirectory(local);
            XWriteShards(local,"utility",calibration);XWriteShards(local,"supported-refusals",refusals);
            var calendarInventory=input.Markets.Select(m=>new {Symbol=m.Market.Name,m.TermsAcquiredAt,m.CalendarStatus,
                ModeledContractClock=m.Market.DatedDevelopment?.Contract.ObservedAtUtcMs,
                CalendarObservationPrecedesPeriod=m.TermsAcquiredAt<input.Start,
                OfficialHistoricalValidityCertified=false,UsedForNewHistoricalDecision=false}).ToArray();
            File.WriteAllBytes(Path.Combine(local,"calendar-observation-inventory.json"),JsonSerializer.SerializeToUtf8Bytes(calendarInventory,Json));
            var modes=new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"}.SelectMany(x=>new[]{x+"_RISK",x+"_UTILITY_RISK"}).ToArray();
            var equityRecovery=QRecoverFrozenEquity(input,evidence,tape,frozen,local,partial);
            File.WriteAllBytes(Path.Combine(local,"phase-preflight.json"),JsonSerializer.SerializeToUtf8Bytes(new{
                Source=spec.Label,SourceSha256=spec.SourceSha256,ConservedForecastsRead=forecasts.Length,
                SupportedRefusals=refusals.Count,UtilityFits=utilityCounts,ReusedConservedUtilityFits=savedUtility is not null,
                PredictiveAndDecisionMetrics=pairedMetrics,FrozenEquityRecovery=equityRecovery,NoPortfolioResultClaimed=true},Json));
            var books=NRunBooks(input,evidence,sourceRows.ToArray(),local,modes,tape,funding,FactorialFileSha(manifestPath),executionControl:true);
            var comparisons=new List<object>();
            foreach(string model in new[]{"ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"})
                foreach(string policy in new[]{model+"_RISK",model+"_UTILITY_RISK"})
                    foreach(int cost in new[]{0,2})comparisons.Add(QBookComparison(frozen,local,model,policy,cost));
            File.WriteAllBytes(Path.Combine(local,"original-common-origin-attribution.json"),JsonSerializer.SerializeToUtf8Bytes(comparisons,Json));
            results.Add(new{Source=spec.Label,SourceSha256=spec.SourceSha256,ConservedForecastsRead=forecasts.Length,
                SupportedRefusals=refusals.Count,UtilityFits=utilityCounts,ReusedConservedUtilityFits=savedUtility is not null,PredictiveAndDecisionMetrics=pairedMetrics,FrozenEquityRecovery=equityRecovery,Book=books,Comparisons=comparisons});
            Console.WriteLine("NATIVE_EXECUTION_UTILITY_SOURCE_COMPLETE "+spec.Label);
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=manifest.Study,ManifestSha256=FactorialFileSha(manifestPath),
            Sources=results,OriginalFrozenCommit="57dd8ca7f1be35a3801573f6fbb0428b465e495d",
            OriginalPoliciesReplayed=0,OriginalMonetaryPredictorsRefitted=0,FrozenPriceGeometryRecipeReconstructedFromPast=true,NewPoliciesPreviouslyExposedSources=true,
            ExecutabilityForecastUsesOnlyPastRawQuoteSupport=true,OfficialHistoricalCalendarCertified=false,
            ManagementProtectiveExposureControlImplemented=true,CompleteEconomicManagementCounterfactualsCertified=false,
            UtilityLearnsConditionalResidualAndSupportedFillProbability=true,UncertaintyIsCertifiedStatisticalBound=false,
            CapitalTimeOpportunityCostFullyPriced=false,FullStatelessProductCertified=false,ContinuousDrawdownCertified=false,
            IndependentConfirmation=false,OperationalQualification=false,HistoricalTariffCertified=false,ActualFillCertified=false,
            FullTypedFundingParityCertified=false,Orders=0,SourceBrokerRequests=0,CloudActivated=false,
            NativeSeconds=watch.Elapsed.TotalSeconds,PeakWorkingSetBytes=Process.GetCurrentProcess().PeakWorkingSet64},Json));
        return 0;
    }
}
